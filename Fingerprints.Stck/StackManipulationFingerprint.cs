using System.Globalization;

namespace Esolang.Funge.Fingerprints.Stck;

/// <summary>
/// Provides the standard Funge-98 <c>STCK</c> fingerprint (handprint <c>0x5354434B</c>).
/// </summary>
public sealed partial class StackManipulationFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"STCK"</c>.
    /// </summary>
    public const string NAME = "STCK";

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

    static bool TryGetSpaceOffsetContexts(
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

    static int ValueAtOrZero(IReadOnlyList<int> values, int index)
        => index < values.Count ? values[index] : 0;

    static void PushVectorCells(IFungeExecutionContext ctx, VectorOperand vector)
    {
        ctx.Push(vector.X);
        ctx.Push(vector.Y);
        ctx.Push(vector.Z);
    }

    [FingerprintInstruction('B', Effects = FingerprintEffects.MayReflect,
        Description = "Bury a value n deep in the stack. Negative n inserts zeroes above the value.")]
    static void Bury(int depth, int value, IFungeExecutionContext ctx)
    {
        if (depth < 0)
        {
            ctx.Push(value);
            for (var i = 0L; i < -(long)depth; i++)
                ctx.Push(0);
            return;
        }

        if (!TryGetStackContext(ctx, out var stack))
            return;

        if (stack.StackDepth < depth)
        {
            ctx.Reflect();
            return;
        }

        var values = SnapshotTopStack(ctx, stack.StackDepth);
        values.Insert(depth, value);
        ReplaceTopStack(ctx, stack.StackDepth, values);
    }

    [FingerprintInstruction('C', Effects = FingerprintEffects.MayReflect, Description = "Push the current top-stack depth.")]
    static void Count(IFungeExecutionContext ctx)
    {
        if (!TryGetStackContext(ctx, out var stack))
            return;

        ctx.Push(stack.StackDepth);
    }

    [FingerprintInstruction('D', Description = "Duplicate the top n stack values.")]
    static void DuplicateTopValues(CountedCells counted, IFungeExecutionContext ctx)
    {
        var values = counted.Cells;
        for (var i = values.Count - 1; i >= 0; i--)
        {
            ctx.Push(values[i]);
            ctx.Push(values[i]);
        }
    }

    [FingerprintInstruction('G', Effects = FingerprintEffects.SpaceRead,
        Description = "Read n stack entries from Funge-space using Vsrc, Vdlt, and the storage offset.")]
    static void GetFromSpace(
        VectorOperand position,
        VectorOperand delta,
        int count,
        IFungeExecutionContext ctx)
    {
        if (!TryGetSpaceOffsetContexts(ctx, out var space, out var offset))
        {
            // The operands were popped before the capability check could
            // run; restore them so reflecting leaves the stack unchanged.
            ctx.Push(count);
            PushVectorCells(ctx, delta);
            PushVectorCells(ctx, position);
            ctx.Reflect();
            return;
        }

        if (count < 0)
        {
            ctx.Reflect();
            return;
        }

        var (offsetX, offsetY, offsetZ) = offset.StorageOffset;
        var values = new int[count];
        for (var i = 0; i < count; i++)
            values[i] = space.GetCell(
                position.X + offsetX + delta.X * i,
                position.Y + offsetY + delta.Y * i,
                position.Z + offsetZ + delta.Z * i);

        for (var i = values.Length - 1; i >= 0; i--)
            ctx.Push(values[i]);
    }

    [FingerprintInstruction('K', Effects = FingerprintEffects.MayReflect, Description = "Move a stack block [en..st] to the top of the stack.")]
    static void MoveBlockToTop(int end, int start, IFungeExecutionContext ctx)
    {
        if (start < 0 || end < 0 || end > start)
        {
            ctx.Reflect();
            return;
        }

        if (!TryGetStackContext(ctx, out var stack))
            return;

        var values = SnapshotTopStack(ctx, stack.StackDepth);
        List<int> block = [];
        for (var i = end; i <= start; i++)
            block.Add(ValueAtOrZero(values, i));

        if (end < values.Count)
        {
            var removeCount = Math.Min(start, values.Count - 1) - end + 1;
            values.RemoveRange(end, removeCount);
        }

        var newValues = block.Concat(values).ToList();
        ReplaceTopStack(ctx, stack.StackDepth, newValues);
    }

    [FingerprintInstruction('N', Description = "Reverse the top n stack values.")]
    static void ReverseTopValues(CountedCells counted, IFungeExecutionContext ctx)
    {
        foreach (var value in counted.Cells)
            ctx.Push(value);
    }

    [FingerprintInstruction('P', Effects = FingerprintEffects.Output, Description = "Print the current stack contents non-destructively.")]
    static async ValueTask PrintStack(WholeStack whole, IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        var values = whole.Cells;

        // Restore the stack before printing so reflecting (no output
        // capability) and output failures leave it unchanged.
        for (var i = values.Count - 1; i >= 0; i--)
            ctx.Push(values[i]);

        if (ctx is not IFungeOutputContext output)
        {
            ctx.Reflect();
            return;
        }

        for (var i = values.Count - 1; i >= 0; i--)
            await output.WriteStringAsync($"{values[i].ToString(CultureInfo.InvariantCulture)} ", cancellationToken);
    }

    [FingerprintInstruction('R', Description = "Reverse the entire top stack.")]
    static void ReverseAll(WholeStack whole, IFungeExecutionContext ctx)
    {
        foreach (var value in whole.Cells)
            ctx.Push(value);
    }

    [FingerprintInstruction('S', Description = "Duplicate the second item on the stack.")]
    static void DuplicateSecond(int top, int second, IFungeExecutionContext ctx)
    {
        ctx.Push(second);
        ctx.Push(second);
        ctx.Push(top);
    }

    [FingerprintInstruction('T', Description = "Swap the second and third items on the stack.")]
    static void SwapSecondAndThird(int top, int second, int third, IFungeExecutionContext ctx)
    {
        ctx.Push(second);
        ctx.Push(third);
        ctx.Push(top);
    }

    [FingerprintInstruction('U', Effects = FingerprintEffects.MayReflect,
        Description = "Drop items until the requested value is found, then push the drop count.")]
    static void DropUntilFound(int target, IFungeExecutionContext ctx)
    {
        if (!TryGetStackContext(ctx, out var stack))
            return;

        var values = SnapshotTopStack(ctx, stack.StackDepth);
        var index = values.IndexOf(target);
        if (index < 0)
        {
            ctx.Reflect();
            return;
        }

        var newValues = values.Skip(index).Prepend(index).ToList();
        ReplaceTopStack(ctx, stack.StackDepth, newValues);
    }

    [FingerprintInstruction('W', Effects = FingerprintEffects.SpaceWrite,
        Description = "Write n stack entries to Funge-space using Vsrc, Vdlt, and the storage offset.")]
    static void WriteToSpace(
        VectorOperand position,
        VectorOperand delta,
        CountedCells counted,
        IFungeExecutionContext ctx)
    {
        if (!TryGetSpaceOffsetContexts(ctx, out var space, out var offset))
        {
            // Restore the popped operands so reflecting leaves the
            // stack unchanged.
            for (var i = counted.Cells.Count - 1; i >= 0; i--)
                ctx.Push(counted.Cells[i]);
            ctx.Push(counted.Cells.Count);
            PushVectorCells(ctx, delta);
            PushVectorCells(ctx, position);
            ctx.Reflect();
            return;
        }

        var (offsetX, offsetY, offsetZ) = offset.StorageOffset;
        for (var i = 0; i < counted.Cells.Count; i++)
            space.SetCell(
                position.X + offsetX + delta.X * i,
                position.Y + offsetY + delta.Y * i,
                position.Z + offsetZ + delta.Z * i,
                counted.Cells[i]);
    }

    [FingerprintInstruction('Z', Description = "Convert a 0string stack segment into standard 0gnirts order.")]
    static void ReverseZeroTerminatedString(WholeStack whole, IFungeExecutionContext ctx)
    {
        var values = whole.Cells.ToList();
        if (values.Count == 0)
        {
            ctx.Push(0);
            return;
        }

        if (values[0] != 0)
        {
            for (var i = values.Count - 1; i >= 0; i--)
                ctx.Push(values[i]);
            ctx.Reflect();
            return;
        }

        var nextTerminator = values.IndexOf(0, 1);
        var segmentEndExclusive = nextTerminator >= 0 ? nextTerminator : values.Count;
        var segment = values.Take(segmentEndExclusive).ToList();
        var converted = segment.Skip(1).Append(0).Concat(values.Skip(segmentEndExclusive)).ToList();
        for (var i = converted.Count - 1; i >= 0; i--)
            ctx.Push(converted[i]);
    }
}
