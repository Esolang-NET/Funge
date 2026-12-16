namespace Esolang.Funge.Fingerprints.Time;

/// <summary>
/// Provides the standard Funge-98 <c>TIME</c> fingerprint (handprint <c>0x54494D45</c>).
/// </summary>
public sealed partial class TimeFingerprint(string? name = null) : IFingerprint, IFungeInstructionPointerLifecycle
{
    readonly Dictionary<int, bool> _useGmtByInstructionPointer = [];
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"TIME"</c>.
    /// </summary>
    public const string NAME = "TIME";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    DateTime CurrentTime(IFungeExecutionContext ctx)
        => GetUseGmt(ctx) ? DateTime.UtcNow : DateTime.Now;

    [FingerprintInstruction('D', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect)]
    void GetDayOfMonth(IFungeExecutionContext ctx) => ctx.Push(CurrentTime(ctx).Day);

    [FingerprintInstruction('F', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect)]
    void GetDayOfYear(IFungeExecutionContext ctx) => ctx.Push(CurrentTime(ctx).DayOfYear - 1);

    [FingerprintInstruction('G', Effects = FingerprintEffects.Mode | FingerprintEffects.MayReflect)]
    void UseGmt(IFungeExecutionContext ctx)
    {
        if (!TryGetInstructionPointerId(ctx, out var instructionPointerId))
            return;

        _useGmtByInstructionPointer[instructionPointerId] = true;
    }

    [FingerprintInstruction('H', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect)]
    void GetHour(IFungeExecutionContext ctx) => ctx.Push(CurrentTime(ctx).Hour);

    [FingerprintInstruction('L', Effects = FingerprintEffects.Mode | FingerprintEffects.MayReflect)]
    void UseLocalTime(IFungeExecutionContext ctx)
    {
        if (!TryGetInstructionPointerId(ctx, out var instructionPointerId))
            return;

        _useGmtByInstructionPointer[instructionPointerId] = false;
    }

    [FingerprintInstruction('M', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect)]
    void GetMinute(IFungeExecutionContext ctx) => ctx.Push(CurrentTime(ctx).Minute);

    [FingerprintInstruction('O', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect)]
    void GetMonth(IFungeExecutionContext ctx) => ctx.Push(CurrentTime(ctx).Month);

    [FingerprintInstruction('S', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect)]
    void GetSecond(IFungeExecutionContext ctx) => ctx.Push(CurrentTime(ctx).Second);

    [FingerprintInstruction('W', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect)]
    void GetDayOfWeek(IFungeExecutionContext ctx) => ctx.Push((int)CurrentTime(ctx).DayOfWeek + 1);

    [FingerprintInstruction('Y', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect)]
    void GetYear(IFungeExecutionContext ctx) => ctx.Push(CurrentTime(ctx).Year);

    bool GetUseGmt(IFungeExecutionContext ctx)
        => TryGetInstructionPointerId(ctx, out var instructionPointerId)
            && _useGmtByInstructionPointer.TryGetValue(instructionPointerId, out var useGmt)
            && useGmt;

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
}
