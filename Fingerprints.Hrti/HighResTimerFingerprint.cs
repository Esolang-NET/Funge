using System.Diagnostics;

namespace Esolang.Funge.Fingerprints.Hrti;

/// <summary>
/// Provides the standard Funge-98 <c>HRTI</c> fingerprint (handprint <c>0x48525449</c>).
/// </summary>
public sealed partial class HighResTimerFingerprint(string? name = null) : IFingerprint, IFungeInstructionPointerLifecycle, IFingerprintStateCapture
{
    readonly Dictionary<int, long> _marks = [];
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"HRTI"</c>.
    /// </summary>
    public const string NAME = "HRTI";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    static bool TryGetId(IFungeExecutionContext ctx, out int id)
    {
        if (ctx is not IFungeInstructionPointerContext ip)
        {
            id = 0;
            ctx.Reflect();
            return false;
        }

        id = ip.InstructionPointerId;
        return true;
    }

    [FingerprintInstruction('E', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect, Description = "Erase mark for current IP")]
    void EraseMark(IFungeExecutionContext ctx)
    {
        if (!TryGetId(ctx, out var id))
            return;
        _marks.Remove(id);
    }

    [FingerprintInstruction('G', Effects = FingerprintEffects.Clock, Description = "Push granularity in microseconds (1_000_000 / Stopwatch.Frequency)")]
    static int Granularity()
        // granularity in microseconds: 1_000_000 / Stopwatch.Frequency
        => Stopwatch.Frequency > 0
            ? (int)(1_000_000L / Stopwatch.Frequency)
            : 1;

    [FingerprintInstruction('M', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect, Description = "Record current timestamp for current IP")]
    void Mark(IFungeExecutionContext ctx)
    {
        if (!TryGetId(ctx, out var id))
            return;
        _marks[id] = Stopwatch.GetTimestamp();
    }

    [FingerprintInstruction('S', Effects = FingerprintEffects.Clock, Description = "Push microseconds since last whole second")]
    static int SecondMicroseconds()
        => (int)(DateTimeOffset.UtcNow.TimeOfDay.TotalSeconds * 1_000_000 % 1_000_000);

    [FingerprintInstruction('T', Effects = FingerprintEffects.Clock | FingerprintEffects.MayReflect,
        Description = "Push microseconds since last mark; reflect if no mark")]
    void TimeSinceMark(IFungeExecutionContext ctx)
    {
        if (!TryGetId(ctx, out var id))
            return;

        if (!_marks.TryGetValue(id, out var markTimestamp))
        {
            ctx.Reflect();
            return;
        }

        var elapsed = Stopwatch.GetTimestamp() - markTimestamp;
        var us = (int)(elapsed * 1_000_000L / Stopwatch.Frequency);
        ctx.Push(us);
    }

    /// <inheritdoc/>
    public void OnInstructionPointerCloned(int parentInstructionPointerId, int childInstructionPointerId)
    {
        if (_marks.TryGetValue(parentInstructionPointerId, out var mark))
            _marks[childInstructionPointerId] = mark;
    }

    /// <inheritdoc/>
    public void OnInstructionPointerTerminated(int instructionPointerId)
        => _marks.Remove(instructionPointerId);

    // Marks are captured as elapsed microseconds since the mark, not as
    // raw timestamps: the monotonic clock does not survive a process
    // boundary, so restoring re-anchors each mark that far in the past.
    // Time spent suspended (between capture and restore) therefore does
    // not count toward the elapsed time reported by T.
    /// <inheritdoc/>
    public bool TryCaptureState(out IReadOnlyList<FingerprintStateEntry> entries)
    {
        var now = Stopwatch.GetTimestamp();
        entries = [.. _marks
            .OrderBy(static mark => mark.Key)
            .Select(mark => new FingerprintStateEntry(
                mark.Key,
                [ElapsedMicroseconds(now - mark.Value)]))];
        return true;
    }

    /// <inheritdoc/>
    public void RestoreState(IReadOnlyList<FingerprintStateEntry> entries)
    {
        if (entries is null)
            throw new ArgumentNullException(nameof(entries));
        var now = Stopwatch.GetTimestamp();
        var marks = new Dictionary<int, long>();
        foreach (var entry in entries)
        {
            if (entry.Key is < 0 or > int.MaxValue
                || entry.Values.Count != 1
                || entry.Values[0] is < 0 or > MaxElapsedMicroseconds
                || marks.ContainsKey((int)entry.Key))
                throw new ArgumentException("Invalid HRTI state entry.", nameof(entries));
            marks[(int)entry.Key] = now - Ticks(entry.Values[0]);
        }
        _marks.Clear();
        foreach (var pair in marks)
            _marks[pair.Key] = pair.Value;
    }

    // Ten years of microseconds: past any real mark age, and small
    // enough that the split conversions below cannot overflow.
    const long MaxElapsedMicroseconds = 315_576_000_000_000L;

    // Overflow-safe conversions between Stopwatch ticks and
    // microseconds (Stopwatch.Frequency can be 1e9, so a direct
    // multiplication overflows for elapsed times of a few hours).
    static long ElapsedMicroseconds(long ticks)
    {
        var seconds = ticks / Stopwatch.Frequency;
        var remainder = ticks % Stopwatch.Frequency;
        var microseconds =
            seconds * 1_000_000L + remainder * 1_000_000L / Stopwatch.Frequency;
        return Math.Min(Math.Max(microseconds, 0), MaxElapsedMicroseconds);
    }

    static long Ticks(long microseconds)
        => microseconds / 1_000_000L * Stopwatch.Frequency
            + microseconds % 1_000_000L * Stopwatch.Frequency / 1_000_000L;
}
