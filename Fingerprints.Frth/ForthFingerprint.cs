namespace Esolang.Funge.Fingerprints.Frth;

/// <summary>
/// Provides the standard Funge-98 <c>FRTH</c> fingerprint (handprint <c>0x46525448</c>).
/// </summary>
public sealed partial class ForthFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"FRTH"</c>.
    /// </summary>
    public const string NAME = "FRTH";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    static bool TryGetStackContext(IFungeExecutionContext ctx, out IFungeStackContext stack)
    {
        if (ctx is not IFungeStackContext foundStack)
        {
            stack = null!;
            ctx.Reflect();
            return false;
        }

        stack = foundStack;
        return true;
    }

    static List<int> SnapshotTopStack(IFungeExecutionContext ctx, int depth)
    {
        List<int> values = [];
        for (var i = 0; i < depth; i++)
            values.Add(ctx.Pop());

        for (var i = values.Count - 1; i >= 0; i--)
            ctx.Push(values[i]);

        return values;
    }

    static void ReplaceTopStack(IFungeExecutionContext ctx, int originalDepth, IReadOnlyList<int> topFirstValues)
    {
        for (var i = 0; i < originalDepth; i++)
            ctx.Pop();

        for (var i = topFirstValues.Count - 1; i >= 0; i--)
            ctx.Push(topFirstValues[i]);
    }

    [FingerprintInstruction('D', Effects = FingerprintEffects.MayReflect, Description = "Push the current top-stack depth.")]
    static void StackDepth(IFungeExecutionContext ctx)
    {
        if (!TryGetStackContext(ctx, out var stack))
            return;

        ctx.Push(stack.StackDepth);
    }

    // Only the amount is always popped; the remaining stack is peeked at /
    // rearranged through the context, so it is not a declared operand.
    [FingerprintInstruction('L', Effects = FingerprintEffects.MayReflect,
        Description = "Forth-style roll. Positive counts move the indexed item to the top; negative counts move the top deeper, padding with zeroes when needed.")]
    static void Roll(int amount, IFungeExecutionContext ctx)
    {
        if (!TryGetStackContext(ctx, out var stack))
            return;

        if (stack.StackDepth == 0)
        {
            ctx.Push(0);
            return;
        }

        var values = SnapshotTopStack(ctx, stack.StackDepth);
        if (amount >= 0)
        {
            if (amount >= values.Count)
            {
                ctx.Push(0);
                return;
            }

            var picked = values[amount];
            values.RemoveAt(amount);
            values.Insert(0, picked);
            ReplaceTopStack(ctx, stack.StackDepth, values);
            return;
        }

        var depth = -amount;
        var top = values[0];
        values.RemoveAt(0);

        while (values.Count < depth - 1)
            values.Add(0);

        values.Insert(depth - 1, top);
        ReplaceTopStack(ctx, stack.StackDepth, values);
    }

    [FingerprintInstruction('O', Description = "Forth over (a b -- a b a).")]
    static void Over(int b, int a, IFungeExecutionContext ctx)
    {
        ctx.Push(a);
        ctx.Push(b);
        ctx.Push(a);
    }

    // Only the position is always popped; the picked cell is peeked at
    // through the context, so it is not a declared operand.
    [FingerprintInstruction('P', Effects = FingerprintEffects.MayReflect, Description = "Forth pick. Negative indices reflect; out-of-range indices push 0.")]
    static void Pick(int position, IFungeExecutionContext ctx)
    {
        if (position < 0)
        {
            ctx.Reflect();
            return;
        }

        if (!TryGetStackContext(ctx, out var stack))
            return;

        if (position >= stack.StackDepth)
        {
            ctx.Push(0);
            return;
        }

        var values = SnapshotTopStack(ctx, stack.StackDepth);
        ctx.Push(values[position]);
    }

    [FingerprintInstruction('R', Description = "Forth rot (a b c -- b c a).")]
    static void Rot(int c, int b, int a, IFungeExecutionContext ctx)
    {
        ctx.Push(b);
        ctx.Push(c);
        ctx.Push(a);
    }
}
