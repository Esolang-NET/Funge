namespace Esolang.Funge.Fingerprints.Arry;

/// <summary>
/// Provides the standard Funge-98 <c>ARRY</c> fingerprint (handprint <c>0x41525259</c>).
/// </summary>
public sealed partial class ArrayFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"ARRY"</c>.
    /// </summary>
    public const string NAME = "ARRY";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    // The adapter pops the declared operands before the handler runs, so
    // when the space capability is missing the handler pushes the operands
    // back (in reverse pop order) before reflecting, preserving the stack
    // state of the pre-migration handler, which checked capabilities
    // before popping anything.
    static bool TryGetSpace(IFungeExecutionContext ctx, out IFungeSpaceContext space)
    {
        if (ctx is IFungeSpaceContext found)
        {
            space = found;
            return true;
        }

        space = null!;
        return false;
    }

    static void PushVector(IFungeExecutionContext ctx, VectorOperand vector)
    {
        ctx.Push(vector.X);
        ctx.Push(vector.Y);
        ctx.Push(vector.Z);
    }

    [FingerprintInstruction('A', Effects = FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect, Description = "Store one value at Va + x.")]
    static void Store1D(int indexX, int value, VectorOperand vector, IFungeExecutionContext ctx)
    {
        if (!TryGetSpace(ctx, out var space))
        {
            PushVector(ctx, vector);
            ctx.Push(value);
            ctx.Push(indexX);
            ctx.Reflect();
            return;
        }

        space.SetCell(vector.X + indexX, vector.Y, vector.Z, value);
        PushVector(ctx, vector);
    }

    [FingerprintInstruction('B', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect, Description = "Read one value from Va + x.")]
    static void Retrieve1D(int indexX, VectorOperand vector, IFungeExecutionContext ctx)
    {
        if (!TryGetSpace(ctx, out var space))
        {
            PushVector(ctx, vector);
            ctx.Push(indexX);
            ctx.Reflect();
            return;
        }

        PushVector(ctx, vector);
        ctx.Push(space.GetCell(vector.X + indexX, vector.Y, vector.Z));
    }

    [FingerprintInstruction('C', Effects = FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect, Description = "Store one value at Va + (x, y).")]
    static void Store2D(int indexY, int indexX, int value, VectorOperand vector, IFungeExecutionContext ctx)
    {
        if (!TryGetSpace(ctx, out var space))
        {
            PushVector(ctx, vector);
            ctx.Push(value);
            ctx.Push(indexX);
            ctx.Push(indexY);
            ctx.Reflect();
            return;
        }

        space.SetCell(vector.X + indexX, vector.Y + indexY, vector.Z, value);
        PushVector(ctx, vector);
    }

    [FingerprintInstruction('D', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect, Description = "Read one value from Va + (x, y).")]
    static void Retrieve2D(int indexY, int indexX, VectorOperand vector, IFungeExecutionContext ctx)
    {
        if (!TryGetSpace(ctx, out var space))
        {
            PushVector(ctx, vector);
            ctx.Push(indexX);
            ctx.Push(indexY);
            ctx.Reflect();
            return;
        }

        PushVector(ctx, vector);
        ctx.Push(space.GetCell(vector.X + indexX, vector.Y + indexY, vector.Z));
    }

    [FingerprintInstruction('E', Effects = FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect, Description = "Store one value at Va + (x, y, z).")]
    static void Store3D(int indexZ, int indexY, int indexX, int value, VectorOperand vector, IFungeExecutionContext ctx)
    {
        if (!TryGetSpace(ctx, out var space))
        {
            PushVector(ctx, vector);
            ctx.Push(value);
            ctx.Push(indexX);
            ctx.Push(indexY);
            ctx.Push(indexZ);
            ctx.Reflect();
            return;
        }

        space.SetCell(vector.X + indexX, vector.Y + indexY, vector.Z + indexZ, value);
        PushVector(ctx, vector);
    }

    [FingerprintInstruction('F', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect, Description = "Read one value from Va + (x, y, z).")]
    static void Retrieve3D(int indexZ, int indexY, int indexX, VectorOperand vector, IFungeExecutionContext ctx)
    {
        if (!TryGetSpace(ctx, out var space))
        {
            PushVector(ctx, vector);
            ctx.Push(indexX);
            ctx.Push(indexY);
            ctx.Push(indexZ);
            ctx.Reflect();
            return;
        }

        PushVector(ctx, vector);
        ctx.Push(space.GetCell(vector.X + indexX, vector.Y + indexY, vector.Z + indexZ));
    }

    [FingerprintInstruction('G', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect,
        Description = "Push the runtime funge-space dimensionality.")]
    static void GetMaximumDimensions(IFungeExecutionContext ctx)
    {
        if (!TryGetSpace(ctx, out var space))
        {
            ctx.Reflect();
            return;
        }

        ctx.Push(space.Dimensions);
    }
}
