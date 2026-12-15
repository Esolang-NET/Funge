using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Fingerprints.Subr;

/// <summary>
/// Provides the standard Funge-98 <c>SUBR</c> fingerprint (handprint <c>0x53554252</c>).
/// </summary>
public sealed class SubroutineFingerprint(string? name = null) : IFingerprint, IFungeInstructionPointerLifecycle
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


    IReadOnlyDictionary<char, FingerprintInstruction>? _instructions;

    /// <inheritdoc/>
    public IReadOnlyDictionary<char, FingerprintInstruction> Instructions
        => _instructions ??= new FingerprintBuilder()
            .Add('A', SetAbsoluteMode)
            .Add('C', Call)
            .Add('J', Jump)
            .Add('O', SetRelativeMode)
            .Add('R', Return)
            .BuildInstructions();

    void SetAbsoluteMode(IFungeExecutionContext ctx)
    {
        if (!TryGetInstructionPointerId(ctx, out var id))
            return;

        _isRelativeByInstructionPointer[id] = false;
    }

    void SetRelativeMode(IFungeExecutionContext ctx)
    {
        if (!TryGetInstructionPointerId(ctx, out var id))
            return;

        _isRelativeByInstructionPointer[id] = true;
    }

    void Call(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungePositionContext pos
            || ctx is not IFungeVectorContext vector
            || !TryGetInstructionPointerId(ctx, out var id))
        {
            ctx.Reflect();
            return;
        }

        var n = ctx.Pop();
        if (n is < 0 or > MaxBulkCells)
        {
            ctx.Reflect();
            return;
        }

        var isRelative = _isRelativeByInstructionPointer.TryGetValue(id, out var rel) && rel;
        IFungeStorageOffsetContext? offsetContext = null;
        if (isRelative)
        {
            if (ctx is not IFungeStorageOffsetContext offset)
            {
                ctx.Reflect();
                return;
            }
            offsetContext = offset;
        }

        var target = vector.PopVector();
        if (offsetContext is not null)
        {
            var (ox, oy, oz) = offsetContext.StorageOffset;
            target = (target.X + ox, target.Y + oy, target.Z + oz);
        }

        var args = n > 0 ? new int[n] : [];
        for (var i = 0; i < n; i++)
            args[i] = ctx.Pop();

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

    void Jump(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungePositionContext pos
            || ctx is not IFungeVectorContext vector
            || !TryGetInstructionPointerId(ctx, out var id))
        {
            ctx.Reflect();
            return;
        }

        var isRelative = _isRelativeByInstructionPointer.TryGetValue(id, out var rel) && rel;
        IFungeStorageOffsetContext? offsetContext = null;
        if (isRelative)
        {
            if (ctx is not IFungeStorageOffsetContext offset)
            {
                ctx.Reflect();
                return;
            }
            offsetContext = offset;
        }

        var target = vector.PopVector();
        if (offsetContext is not null)
        {
            var (ox, oy, oz) = offsetContext.StorageOffset;
            target = (target.X + ox, target.Y + oy, target.Z + oz);
        }

        pos.Position = target;
        pos.Delta = (1, 0, 0);
        pos.SuppressAdvance();
    }

    static void Return(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungePositionContext pos || ctx is not IFungeVectorContext vector)
        {
            ctx.Reflect();
            return;
        }

        var n = ctx.Pop();
        if (n is < 0 or > MaxBulkCells)
        {
            ctx.Reflect();
            return;
        }

        var values = n > 0 ? new int[n] : [];
        for (var i = 0; i < n; i++)
            values[i] = ctx.Pop();

        var origDelta = vector.PopVector();
        var origPos = vector.PopVector();

        for (var i = n - 1; i >= 0; i--)
            ctx.Push(values[i]);

        pos.Position = origPos;
        pos.Delta = origDelta;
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
}
