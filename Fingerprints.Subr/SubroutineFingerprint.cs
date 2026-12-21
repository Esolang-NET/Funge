
namespace Esolang.Funge.Fingerprints.Subr;

/// <summary>
/// Provides the standard Funge-98 <c>SUBR</c> fingerprint (handprint <c>0x53554252</c>).
/// </summary>
public sealed partial class SubroutineFingerprint(string? name = null) : IFingerprint, IFungeInstructionPointerLifecycle, IFingerprintStateCapture
{
    readonly Dictionary<int, bool> _isRelativeByInstructionPointer = [];

    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"SUBR"</c>.
    /// </summary>
    public const string NAME = "SUBR";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    // Bulk operations size their allocations from stack-controlled counts;
    // cap them so one instruction cannot allocate unbounded memory before
    // any host limit applies. Oversized requests reflect.
    const int MaxBulkCells = 1_000_000;

    [FingerprintInstruction('A', Effects = FingerprintEffects.Mode | FingerprintEffects.MayReflect,
        Description = "Switch to absolute addressing mode (default). Target vectors are absolute funge-space coordinates.")]
    void SetAbsoluteMode(IFungeExecutionContext ctx)
    {
        if (!TryGetInstructionPointerId(ctx, out var id))
            return;

        _isRelativeByInstructionPointer[id] = false;
    }

    [FingerprintInstruction('O', Effects = FingerprintEffects.Mode | FingerprintEffects.MayReflect,
        Description = "Switch to relative addressing mode. Target vectors are added to the IP's storage offset.")]
    void SetRelativeMode(IFungeExecutionContext ctx)
    {
        if (!TryGetInstructionPointerId(ctx, out var id))
            return;

        _isRelativeByInstructionPointer[id] = true;
    }

    // The operand shape (count, target vector, then that many argument
    // cells) cannot be declared as a parameter sequence, so the whole
    // stack is declared and the cells below the arguments are restored.
    // Reflecting restores exactly the cells the original handler had
    // not yet popped at that point.
    [FingerprintInstruction('C', Effects = FingerprintEffects.IpControl,
        Description = "a1 ... an pos_v n — origpos_v origdelta_v a1 ... an — Call subroutine at pos_v (plus storage offset in relative mode), moving n arguments above saved return position/delta, setting delta to (1, 0, 0) and executing pos_v on the next tick. Reflects if n < 0.")]
    void Call(WholeStack whole, IFungeExecutionContext ctx)
    {
        var cells = whole.Cells;
        if (ctx is not IFungePositionContext pos
            || ctx is not IFungeVectorContext vector
            || ctx is not IFungeInstructionPointerContext instructionPointer)
        {
            RestoreCells(ctx, cells, skipTop: 0);
            ctx.Reflect();
            return;
        }

        var id = instructionPointer.InstructionPointerId;
        var n = ValueAtOrZero(cells, 0);
        if (n is < 0 or > MaxBulkCells)
        {
            RestoreCells(ctx, cells, skipTop: 1);
            ctx.Reflect();
            return;
        }

        var isRelative = _isRelativeByInstructionPointer.TryGetValue(id, out var rel) && rel;
        IFungeStorageOffsetContext? offsetContext = null;
        if (isRelative)
        {
            if (ctx is not IFungeStorageOffsetContext offset)
            {
                RestoreCells(ctx, cells, skipTop: 1);
                ctx.Reflect();
                return;
            }
            offsetContext = offset;
        }

        // Cells are in pop order: count, target z/y/x, then arguments
        // top-first. Missing cells read as 0, as popping an empty
        // stack does.
        var target = (X: ValueAtOrZero(cells, 3), Y: ValueAtOrZero(cells, 2), Z: ValueAtOrZero(cells, 1));
        if (offsetContext is not null)
        {
            var (ox, oy, oz) = offsetContext.StorageOffset;
            target = (target.X + ox, target.Y + oy, target.Z + oz);
        }

        var args = n > 0 ? new int[n] : [];
        for (var i = 0; i < n; i++)
            args[i] = ValueAtOrZero(cells, 4 + i);

        RestoreCells(ctx, cells, skipTop: 4 + n);

        var (origPosX, origPosY, origPosZ) = pos.Position;
        var (origDeltaX, origDeltaY, origDeltaZ) = pos.Delta;
        vector.PushVector(origPosX, origPosY, origPosZ);
        vector.PushVector(origDeltaX, origDeltaY, origDeltaZ);

        for (var i = n - 1; i >= 0; i--)
            ctx.Push(args[i]);

        pos.Position = target;
        pos.Delta = (1, 0, 0);
        pos.SuppressAdvance();
    }

    [FingerprintInstruction('J', Effects = FingerprintEffects.IpControl,
        Description = "pos_v — Jump to pos_v (plus storage offset in relative mode) without pushing return info, setting delta to (1, 0, 0) and executing pos_v on the next tick.")]
    void Jump(VectorOperand target, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungePositionContext pos
            || ctx is not IFungeInstructionPointerContext instructionPointer)
        {
            PushVectorCells(ctx, target);
            ctx.Reflect();
            return;
        }

        var id = instructionPointer.InstructionPointerId;
        var isRelative = _isRelativeByInstructionPointer.TryGetValue(id, out var rel) && rel;
        var destination = (target.X, target.Y, target.Z);
        if (isRelative)
        {
            if (ctx is not IFungeStorageOffsetContext offset)
            {
                PushVectorCells(ctx, target);
                ctx.Reflect();
                return;
            }

            var (ox, oy, oz) = offset.StorageOffset;
            destination = (destination.X + ox, destination.Y + oy, destination.Z + oz);
        }

        pos.Position = destination;
        pos.Delta = (1, 0, 0);
        pos.SuppressAdvance();
    }

    [FingerprintInstruction('R', Effects = FingerprintEffects.IpControl,
        Description = "origpos_v origdelta_v a1 ... an n — a1 ... an — Return from subroutine by restoring saved origpos_v and origdelta_v and keeping n return values on top of the stack. Execution resumes at the cell after the caller C. Reflects if n < 0.")]
    static void Return(
        CountedCells counted,
        VectorOperand delta,
        VectorOperand position,
        IFungeExecutionContext ctx)
    {
        if (ctx is not IFungePositionContext pos)
        {
            // Restore the popped operands so reflecting leaves the
            // stack unchanged.
            PushVectorCells(ctx, position);
            PushVectorCells(ctx, delta);
            for (var i = counted.Cells.Count - 1; i >= 0; i--)
                ctx.Push(counted.Cells[i]);
            ctx.Push(counted.Cells.Count);
            ctx.Reflect();
            return;
        }

        for (var i = counted.Cells.Count - 1; i >= 0; i--)
            ctx.Push(counted.Cells[i]);

        pos.Position = (position.X, position.Y, position.Z);
        pos.Delta = (delta.X, delta.Y, delta.Z);
    }

    static int ValueAtOrZero(IReadOnlyList<int> cells, int index)
        => index < cells.Count ? cells[index] : 0;

    static void RestoreCells(IFungeExecutionContext ctx, IReadOnlyList<int> cells, int skipTop)
    {
        for (var i = cells.Count - 1; i >= skipTop; i--)
            ctx.Push(cells[i]);
    }

    static void PushVectorCells(IFungeExecutionContext ctx, VectorOperand vector)
    {
        ctx.Push(vector.X);
        ctx.Push(vector.Y);
        ctx.Push(vector.Z);
    }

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
        if (_isRelativeByInstructionPointer.TryGetValue(parentInstructionPointerId, out var isRelative))
            _isRelativeByInstructionPointer[childInstructionPointerId] = isRelative;
    }

    /// <inheritdoc/>
    public void OnInstructionPointerTerminated(int instructionPointerId)
        => _isRelativeByInstructionPointer.Remove(instructionPointerId);

    // One entry per instruction pointer: key is the IP ID, the single
    // value is 1 when the flag is set and 0 otherwise.
    /// <inheritdoc/>
    public bool TryCaptureState(out IReadOnlyList<FingerprintStateEntry> entries)
    {
        entries = [.. _isRelativeByInstructionPointer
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
                throw new ArgumentException("Invalid SUBR state entry.", nameof(entries));
            flags[(int)entry.Key] = entry.Values[0] == 1;
        }
        _isRelativeByInstructionPointer.Clear();
        foreach (var pair in flags)
            _isRelativeByInstructionPointer[pair.Key] = pair.Value;
    }
}
