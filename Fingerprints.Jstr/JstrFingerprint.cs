namespace Esolang.Funge.Fingerprints.Jstr;

/// <summary>
/// Provides the standard Funge-98 <c>JSTR</c> fingerprint (handprint <c>0x4A535452</c>).
/// </summary>
public sealed partial class JstrFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"JSTR"</c>.
    /// </summary>
    public const string NAME = "JSTR";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    // Bulk operations size their allocations from stack-controlled counts;
    // cap them so one instruction cannot allocate unbounded memory before
    // any host limit applies. Oversized requests reflect.
    const int MaxBulkCells = 1_000_000;

    [FingerprintInstruction('G', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect,
        Description = "delta_v pos_v n — str_s — Pop n, pop pos_v, pop delta_v → read n chars from space; reflect if n<0")]
    static void GetString(int n, VectorOperand pos, VectorOperand delta, IFungeExecutionContext ctx)
    {
        // The adapter has already reflected (stack untouched) when no vector
        // context is available; a missing space context is only visible here,
        // after the operands were popped, so push them back before reflecting
        // to leave the stack exactly as it was.
        if (ctx is not IFungeSpaceContext space)
        {
            PushVector(ctx, delta);
            PushVector(ctx, pos);
            ctx.Push(n);
            ctx.Reflect();
            return;
        }

        if (n is < 0 or > MaxBulkCells)
        {
            // Only n is consumed on this path; the vectors stay on the stack.
            PushVector(ctx, delta);
            PushVector(ctx, pos);
            ctx.Reflect();
            return;
        }

        var chars = new char[n];
        var (x, y, z) = (pos.X, pos.Y, pos.Z);
        var (dx, dy, dz) = (delta.X, delta.Y, delta.Z);
        for (var i = 0; i < n; i++)
        {
            chars[i] = (char)space.GetCell(x, y, z);
            x += dx;
            y += dy;
            z += dz;
        }

        Push0gnirts(ctx, new string(chars));
    }

    [FingerprintInstruction('P', Effects = FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "str_s delta_v pos_v n — Pop n, pop pos_v, pop delta_v, pop str → write min(n, str.Len) chars; reflect if n<0")]
    static void PutString(int n, VectorOperand pos, VectorOperand delta, string str, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeSpaceContext space)
        {
            Push0gnirts(ctx, str);
            PushVector(ctx, delta);
            PushVector(ctx, pos);
            ctx.Push(n);
            ctx.Reflect();
            return;
        }

        if (n < 0)
        {
            // Only n is consumed on this path; the rest stays on the stack.
            Push0gnirts(ctx, str);
            PushVector(ctx, delta);
            PushVector(ctx, pos);
            ctx.Reflect();
            return;
        }

        var count = Math.Min(n, str.Length);
        var (x, y, z) = (pos.X, pos.Y, pos.Z);
        var (dx, dy, dz) = (delta.X, delta.Y, delta.Z);
        for (var i = 0; i < count; i++)
        {
            space.SetCell(x, y, z, str[i]);
            x += dx;
            y += dy;
            z += dz;
        }
    }

    static void PushVector(IFungeExecutionContext ctx, VectorOperand vector)
    {
        ctx.Push(vector.X);
        ctx.Push(vector.Y);
        ctx.Push(vector.Z);
    }

    static void Push0gnirts(IFungeExecutionContext ctx, string value)
    {
        ctx.Push(0);
        for (var i = 0; i < value.Length; i++)
            ctx.Push(value[i]);
    }
}
