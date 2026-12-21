namespace Esolang.Funge.Fingerprints.Indv;

/// <summary>
/// Provides the standard Funge-98 <c>INDV</c> fingerprint (handprint <c>0x494E4456</c>).
/// </summary>
public sealed partial class IndirectVectorFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"INDV"</c>.
    /// </summary>
    public const string NAME = "INDV";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    // The generated adapter has already verified the vector capability
    // (reflecting without popping when it is missing) and popped the
    // declared operands. The space/offset checks preceded every pop
    // before migration, so callers restore the operands when this
    // returns false, leaving the stack unchanged while reflecting.
    static bool TryGetRequiredContexts(
        IFungeExecutionContext ctx,
        out IFungeSpaceContext space,
        out IFungeStorageOffsetContext offset)
    {
        if (ctx is not IFungeSpaceContext foundSpace
            || ctx is not IFungeStorageOffsetContext foundOffset)
        {
            space = null!;
            offset = null!;
            return false;
        }

        space = foundSpace;
        offset = foundOffset;
        return true;
    }

    static int NormalizeDimensions(IFungeSpaceContext space)
        => space.Dimensions <= 1 ? 1 : space.Dimensions == 2 ? 2 : 3;

    static (int X, int Y, int Z) Add((int X, int Y, int Z) left, (int X, int Y, int Z) right)
        => (left.X + right.X, left.Y + right.Y, left.Z + right.Z);

    static (int X, int Y, int Z) ReadStoredVector(IFungeSpaceContext space, (int X, int Y, int Z) origin)
        => NormalizeDimensions(space) switch
        {
            1 => (space.GetCell(origin.X, origin.Y, origin.Z), 0, 0),
            2 => (
                space.GetCell(origin.X + 1, origin.Y, origin.Z),
                space.GetCell(origin.X, origin.Y, origin.Z),
                0),
            _ => (
                space.GetCell(origin.X + 2, origin.Y, origin.Z),
                space.GetCell(origin.X + 1, origin.Y, origin.Z),
                space.GetCell(origin.X, origin.Y, origin.Z)),
        };

    static void WriteStoredVector(IFungeSpaceContext space, (int X, int Y, int Z) origin, (int X, int Y, int Z) value)
    {
        switch (NormalizeDimensions(space))
        {
            case 1:
                space.SetCell(origin.X, origin.Y, origin.Z, value.X);
                break;
            case 2:
                space.SetCell(origin.X, origin.Y, origin.Z, value.Y);
                space.SetCell(origin.X + 1, origin.Y, origin.Z, value.X);
                break;
            default:
                space.SetCell(origin.X, origin.Y, origin.Z, value.Z);
                space.SetCell(origin.X + 1, origin.Y, origin.Z, value.Y);
                space.SetCell(origin.X + 2, origin.Y, origin.Z, value.X);
                break;
        }
    }

    static (int X, int Y, int Z) ResolveIndirectTarget(
        VectorOperand pointer,
        IFungeSpaceContext space,
        IFungeStorageOffsetContext offset)
    {
        var pointerOrigin = Add((pointer.X, pointer.Y, pointer.Z), offset.StorageOffset);
        var target = ReadStoredVector(space, pointerOrigin);
        return Add(target, offset.StorageOffset);
    }

    static void RestorePointer(IFungeExecutionContext ctx, VectorOperand pointer)
    {
        ((IFungeVectorContext)ctx).PushVector(pointer.X, pointer.Y, pointer.Z);
        ctx.Reflect();
    }

    [FingerprintInstruction('G', Effects = FingerprintEffects.SpaceRead,
        Description = "Indirectly read a cell through a pointer vector stored in funge-space.")]
    static void GetNumber(VectorOperand pointer, IFungeExecutionContext ctx)
    {
        if (!TryGetRequiredContexts(ctx, out var space, out var offset))
        {
            RestorePointer(ctx, pointer);
            return;
        }

        var (targetX, targetY, targetZ) = ResolveIndirectTarget(pointer, space, offset);
        ctx.Push(space.GetCell(targetX, targetY, targetZ));
    }

    [FingerprintInstruction('P', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite,
        Description = "Indirectly write a cell through a pointer vector stored in funge-space.")]
    static void PutNumber(VectorOperand pointer, int value, IFungeExecutionContext ctx)
    {
        if (!TryGetRequiredContexts(ctx, out var space, out var offset))
        {
            ctx.Push(value);
            ((IFungeVectorContext)ctx).PushVector(pointer.X, pointer.Y, pointer.Z);
            ctx.Reflect();
            return;
        }

        var (targetX, targetY, targetZ) = ResolveIndirectTarget(pointer, space, offset);
        space.SetCell(targetX, targetY, targetZ, value);
    }

    [FingerprintInstruction('V', Effects = FingerprintEffects.SpaceRead, Description = "Indirectly read a vector stored in funge-space.")]
    static void GetVector(VectorOperand pointer, IFungeExecutionContext ctx)
    {
        if (!TryGetRequiredContexts(ctx, out var space, out var offset))
        {
            RestorePointer(ctx, pointer);
            return;
        }

        var (x, y, z) = ReadStoredVector(space, ResolveIndirectTarget(pointer, space, offset));
        ((IFungeVectorContext)ctx).PushVector(x, y, z);
    }

    [FingerprintInstruction('W', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite,
        Description = "Indirectly write a vector into funge-space.")]
    static void PutVector(VectorOperand pointer, VectorOperand value, IFungeExecutionContext ctx)
    {
        if (!TryGetRequiredContexts(ctx, out var space, out var offset))
        {
            var vector = (IFungeVectorContext)ctx;
            vector.PushVector(value.X, value.Y, value.Z);
            vector.PushVector(pointer.X, pointer.Y, pointer.Z);
            ctx.Reflect();
            return;
        }

        var target = ResolveIndirectTarget(pointer, space, offset);
        WriteStoredVector(space, target, (value.X, value.Y, value.Z));
    }
}
