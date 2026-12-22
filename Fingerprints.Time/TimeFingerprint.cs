namespace Esolang.Funge.Fingerprints.Time;

/// <summary>
/// Provides the standard Funge-98 <c>TIME</c> fingerprint (handprint <c>0x54494D45</c>).
/// </summary>
public sealed partial class TimeFingerprint(string? name = null) : IFingerprint, IFungeInstructionPointerLifecycle, IFingerprintStateCapture
{
    readonly Dictionary<int, bool> _useGmtByInstructionPointer = [];
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"TIME"</c>.
    /// </summary>
    public const string NAME = "TIME";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    // The GMT/local mode is per instruction pointer. Without an
    // instruction-pointer context the getter cannot know which
    // clock to read, so it reflects and pushes nothing, exactly
    // like the G/L mode switches.
    void PushField(IFungeExecutionContext ctx, Func<DateTime, int> field)
    {
        if (!TryGetInstructionPointerId(ctx, out var instructionPointerId))
            return;

        var useGmt = _useGmtByInstructionPointer.TryGetValue(instructionPointerId, out var flag)
            && flag;
        ctx.Push(field(useGmt ? DateTime.UtcNow : DateTime.Now));
    }

    [FingerprintInstruction('D', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect, Description = "Push the current day of month.")]
    void GetDayOfMonth(IFungeExecutionContext ctx) => PushField(ctx, static now => now.Day);

    [FingerprintInstruction('F', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect, Description = "Push the current day of year, zero-based.")]
    void GetDayOfYear(IFungeExecutionContext ctx) => PushField(ctx, static now => now.DayOfYear - 1);

    [FingerprintInstruction('G', Effects = FingerprintEffects.Mode | FingerprintEffects.MayReflect, Description = "Switch subsequent reads to GMT/UTC.")]
    void UseGmt(IFungeExecutionContext ctx)
    {
        if (!TryGetInstructionPointerId(ctx, out var instructionPointerId))
            return;

        _useGmtByInstructionPointer[instructionPointerId] = true;
    }

    [FingerprintInstruction('H', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect, Description = "Push the current hour.")]
    void GetHour(IFungeExecutionContext ctx) => PushField(ctx, static now => now.Hour);

    [FingerprintInstruction('L', Effects = FingerprintEffects.Mode | FingerprintEffects.MayReflect, Description = "Switch subsequent reads to local time.")]
    void UseLocalTime(IFungeExecutionContext ctx)
    {
        if (!TryGetInstructionPointerId(ctx, out var instructionPointerId))
            return;

        _useGmtByInstructionPointer[instructionPointerId] = false;
    }

    [FingerprintInstruction('M', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect, Description = "Push the current minute.")]
    void GetMinute(IFungeExecutionContext ctx) => PushField(ctx, static now => now.Minute);

    [FingerprintInstruction('O', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect, Description = "Push the current month.")]
    void GetMonth(IFungeExecutionContext ctx) => PushField(ctx, static now => now.Month);

    [FingerprintInstruction('S', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect, Description = "Push the current second.")]
    void GetSecond(IFungeExecutionContext ctx) => PushField(ctx, static now => now.Second);

    [FingerprintInstruction('W', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect,
        Description = "Push the current day of week (1 = Sunday).")]
    void GetDayOfWeek(IFungeExecutionContext ctx) => PushField(ctx, static now => (int)now.DayOfWeek + 1);

    [FingerprintInstruction('Y', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect, Description = "Push the current year.")]
    void GetYear(IFungeExecutionContext ctx) => PushField(ctx, static now => now.Year);

    static bool TryGetInstructionPointerId(IFungeExecutionContext ctx, out int instructionPointerId)
    {
        if (ctx is not IFungeInstructionPointerContext instructionPointer)
        {
            instructionPointerId = 0;
            ctx.Reflect();
            return false;
        }

        instructionPointerId = instructionPointer.InstructionPointerId;
        return true;
    }

    /// <inheritdoc/>
    public void OnInstructionPointerCloned(int parentInstructionPointerId, int childInstructionPointerId)
    {
        if (_useGmtByInstructionPointer.TryGetValue(parentInstructionPointerId, out var useGmt))
            _useGmtByInstructionPointer[childInstructionPointerId] = useGmt;
    }

    /// <inheritdoc/>
    public void OnInstructionPointerTerminated(int instructionPointerId)
        => _useGmtByInstructionPointer.Remove(instructionPointerId);

    // One entry per instruction pointer: key is the IP ID, the single
    // value is 1 when the flag is set and 0 otherwise.
    /// <inheritdoc/>
    public bool TryCaptureState(out IReadOnlyList<FingerprintStateEntry> entries)
    {
        entries = [.. _useGmtByInstructionPointer
            .OrderBy(static pair => pair.Key)
            .Select(static pair => new FingerprintStateEntry(pair.Key, [pair.Value ? 1L : 0L]))];
        return true;
    }

    /// <inheritdoc/>
    public void RestoreState(IReadOnlyList<FingerprintStateEntry> entries)
    {
        if (entries is null)
            throw new ArgumentNullException(nameof(entries));
        var flags = new Dictionary<int, bool>();
        foreach (var entry in entries)
        {
            if (entry.Key is < 0 or > int.MaxValue
                || entry.Values.Count != 1
                || entry.Values[0] is not (0 or 1)
                || flags.ContainsKey((int)entry.Key))
                throw new ArgumentException("Invalid TIME state entry.", nameof(entries));
            flags[(int)entry.Key] = entry.Values[0] == 1;
        }
        _useGmtByInstructionPointer.Clear();
        foreach (var pair in flags)
            _useGmtByInstructionPointer[pair.Key] = pair.Value;
    }
}
