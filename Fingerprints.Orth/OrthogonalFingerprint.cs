namespace Esolang.Funge.Fingerprints.Orth;

/// <summary>
/// Provides the standard Funge-98 <c>ORTH</c> fingerprint (handprint <c>0x4F525448</c>).
/// </summary>
public sealed partial class OrthogonalFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"ORTH"</c>.
    /// </summary>
    public const string NAME = "ORTH";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    // Capability checks below run after the adapter popped the declared
    // operands; when a check fails, the operands are pushed back before
    // reflecting so the stack is left exactly as it was.

    [FingerprintInstruction('A', Description = "Bitwise AND: pop b, pop a → push (a & b)")]
    static int BitwiseAnd(int b, int a) => a & b;

    [FingerprintInstruction('E', Description = "Bitwise XOR: pop b, pop a → push (a ^ b)")]
    static int BitwiseXor(int b, int a) => a ^ b;

    [FingerprintInstruction('G', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect,
        Description = "Get cell: pop x, pop y → push cell at (x,y,0); reflect if no IFungeSpaceContext")]
    static void GetCell(int x, int y, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeSpaceContext space)
        {
            ctx.Push(y);
            ctx.Push(x);
            ctx.Reflect();
            return;
        }

        ctx.Push(space.GetCell(x, y, 0));
    }

    [FingerprintInstruction('O', Description = "Bitwise OR: pop b, pop a → push (a | b)")]
    static int BitwiseOr(int b, int a) => a | b;

    [FingerprintInstruction('P', Effects = FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "Put cell: pop value, pop x, pop y → set cell at (x,y,0); reflect if no IFungeSpaceContext")]
    static void PutCell(int value, int x, int y, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeSpaceContext space)
        {
            ctx.Push(y);
            ctx.Push(x);
            ctx.Push(value);
            ctx.Reflect();
            return;
        }

        space.SetCell(x, y, 0, value);
    }

    [FingerprintInstruction('S', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect,
        Description = "Write string (0gnirts); reflect if no IFungeOutputContext")]
    static async ValueTask WriteString(string value, IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeOutputContext output)
        {
            Push0gnirts(ctx, value);
            ctx.Reflect();
            return;
        }

        await output.WriteStringAsync(value, cancellationToken);
    }

    [FingerprintInstruction('V', Effects = FingerprintEffects.IpControl | FingerprintEffects.MayReflect,
        Description = "Set Delta.X to popped value; reflect if no IFungePositionContext")]
    static void SetDeltaX(int dx, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungePositionContext pos)
        {
            ctx.Push(dx);
            ctx.Reflect();
            return;
        }

        var (_, dy, dz) = pos.Delta;
        pos.Delta = (dx, dy, dz);
    }

    [FingerprintInstruction('W', Effects = FingerprintEffects.IpControl | FingerprintEffects.MayReflect,
        Description = "Set Delta.Y to popped value; reflect if no IFungePositionContext or Dimensions<2")]
    static void SetDeltaY(int dy, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungePositionContext pos)
        {
            ctx.Push(dy);
            ctx.Reflect();
            return;
        }

        if (ctx is IFungeSpaceContext space && space.Dimensions < 2)
        {
            ctx.Push(dy);
            ctx.Reflect();
            return;
        }

        var (dx, _, dz) = pos.Delta;
        pos.Delta = (dx, dy, dz);
    }

    [FingerprintInstruction('X', Effects = FingerprintEffects.IpControl | FingerprintEffects.MayReflect,
        Description = "Set Position.X to popped value; reflect if no IFungePositionContext")]
    static void SetPositionX(int x, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungePositionContext pos)
        {
            ctx.Push(x);
            ctx.Reflect();
            return;
        }

        var (_, py, pz) = pos.Position;
        pos.Position = (x, py, pz);
    }

    [FingerprintInstruction('Y', Effects = FingerprintEffects.IpControl | FingerprintEffects.MayReflect,
        Description = "Set Position.Y to popped value; reflect if no IFungePositionContext or Dimensions<2")]
    static void SetPositionY(int y, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungePositionContext pos)
        {
            ctx.Push(y);
            ctx.Reflect();
            return;
        }

        if (ctx is IFungeSpaceContext space && space.Dimensions < 2)
        {
            ctx.Push(y);
            ctx.Reflect();
            return;
        }

        var (px, _, pz) = pos.Position;
        pos.Position = (px, y, pz);
    }

    [FingerprintInstruction('Z', Effects = FingerprintEffects.IpControl | FingerprintEffects.MayReflect,
        Description = "Skip next (advance by delta) if popped value==0; reflect if no IFungePositionContext")]
    static void SkipIfZero(int a, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungePositionContext pos)
        {
            ctx.Push(a);
            ctx.Reflect();
            return;
        }

        if (a == 0)
        {
            var (px, py, pz) = pos.Position;
            var (dx, dy, dz) = pos.Delta;
            pos.Position = (px + dx, py + dy, pz + dz);
        }
    }

    static void Push0gnirts(IFungeExecutionContext ctx, string value)
    {
        ctx.Push(0);
        for (var i = 0; i < value.Length; i++)
            ctx.Push(value[i]);
    }
}
