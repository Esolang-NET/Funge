using System.Globalization;
using System.Text;

namespace Esolang.Funge.Fingerprints.Sets;

/// <summary>
/// Provides the standard Funge-98 <c>SETS</c> fingerprint (handprint <c>0x53455453</c>).
/// </summary>
public sealed partial class SetOperationsFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"SETS"</c>.
    /// </summary>
    public const string NAME = "SETS";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    // Bulk operations size their allocations from stack-controlled counts;
    // cap them so one instruction cannot allocate unbounded memory before
    // any host limit applies. Oversized requests reflect. (The counted-cells
    // adapter applies the same cap to stack sets before the handler runs.)
    const int MaxBulkCells = 1_000_000;

    // Sets on stack: elements (any order) followed by count on top, which is
    // exactly the counted-cells operand shape. A negative or oversized count
    // reflects in the adapter after popping only the count, matching the
    // original pop order. Duplicate elements reflect here; the adapter has
    // already popped the whole set by then, so the elements below the first
    // duplicate (which the original code had not popped yet) are pushed back
    // to leave the stack in the same state.
    static bool TryToSet(CountedCells counted, out HashSet<int> set, out int duplicateIndex)
    {
        set = [];
        for (var i = 0; i < counted.Cells.Count; i++)
        {
            if (!set.Add(counted.Cells[i]))
            {
                duplicateIndex = i;
                return false;
            }
        }

        duplicateIndex = -1;
        return true;
    }

    // Pushes back the elements after the first duplicate, restoring the part
    // of the set that had not been popped when the duplicate was found.
    static void PushBackTail(IFungeExecutionContext ctx, CountedCells counted, int duplicateIndex)
    {
        for (var i = counted.Cells.Count - 1; i > duplicateIndex; i--)
            ctx.Push(counted.Cells[i]);
    }

    // Pushes a whole counted set back onto the stack in its original order.
    static void PushBackCounted(IFungeExecutionContext ctx, CountedCells counted)
    {
        for (var i = counted.Cells.Count - 1; i >= 0; i--)
            ctx.Push(counted.Cells[i]);
        ctx.Push(counted.Cells.Count);
    }

    static void PushVector(IFungeExecutionContext ctx, VectorOperand vector)
    {
        ctx.Push(vector.X);
        ctx.Push(vector.Y);
        ctx.Push(vector.Z);
    }

    static void PushSet(IFungeExecutionContext ctx, HashSet<int> set)
    {
        foreach (var elem in set)
            ctx.Push(elem);
        ctx.Push(set.Count);
    }

    // Shared shape of the two-set instructions: b is popped first, then a.
    // When b has a duplicate, a was not popped yet originally, so all of a
    // (and b's unpopped tail) goes back; when only a has a duplicate, just
    // a's unpopped tail goes back.
    static bool TryToSets(
        IFungeExecutionContext ctx,
        CountedCells bCounted,
        CountedCells aCounted,
        out HashSet<int> b,
        out HashSet<int> a)
    {
        if (!TryToSet(bCounted, out b, out var bDuplicate))
        {
            a = null!;
            PushBackCounted(ctx, aCounted);
            PushBackTail(ctx, bCounted, bDuplicate);
            ctx.Reflect();
            return false;
        }

        if (!TryToSet(aCounted, out a, out var aDuplicate))
        {
            PushBackTail(ctx, aCounted, aDuplicate);
            ctx.Reflect();
            return false;
        }

        return true;
    }

    [FingerprintInstruction('A', Effects = FingerprintEffects.MayReflect, Description = "Pop value, pop set → push (set ∪ {value})")]
    static void AddElement(int value, CountedCells counted, IFungeExecutionContext ctx)
    {
        if (!TryToSet(counted, out var set, out var duplicate))
        {
            PushBackTail(ctx, counted, duplicate);
            ctx.Reflect();
            return;
        }

        set.Add(value);
        PushSet(ctx, set);
    }

    [FingerprintInstruction('C', Effects = FingerprintEffects.MayReflect, Description = "Peek set → push set, push count")]
    static void Count(CountedCells counted, IFungeExecutionContext ctx)
    {
        // Peek at the count without consuming the set: push the set back in
        // its original order, then push the count again. Duplicates are not
        // checked here.
        PushBackCounted(ctx, counted);
        ctx.Push(counted.Cells.Count);
    }

    [FingerprintInstruction('D', Effects = FingerprintEffects.MayReflect, Description = "Pop set → push set, push set (duplicate)")]
    static void Duplicate(CountedCells counted, IFungeExecutionContext ctx)
    {
        if (!TryToSet(counted, out var set, out var duplicate))
        {
            PushBackTail(ctx, counted, duplicate);
            ctx.Reflect();
            return;
        }

        PushSet(ctx, set);
        PushSet(ctx, [.. set]);
    }

    [FingerprintInstruction('G', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect,
        Description = "Pop delta_v, source_v → read set from space; reflect if invalid or no IFungeSpaceContext/VectorContext")]
    static void GetFromSpace(VectorOperand source, VectorOperand delta, IFungeExecutionContext ctx)
    {
        // The adapter has already reflected (stack untouched) when no vector
        // context is available; a missing space context is only visible here,
        // after the vectors were popped, so push them back before reflecting.
        if (ctx is not IFungeSpaceContext space)
        {
            PushVector(ctx, delta);
            PushVector(ctx, source);
            ctx.Reflect();
            return;
        }

        var count = space.GetCell(source.X, source.Y, source.Z);
        if (count is < 0 or > MaxBulkCells)
        {
            ctx.Reflect();
            return;
        }

        HashSet<int> set = [];
        var (x, y, z) = (source.X, source.Y, source.Z);
        var (dx, dy, dz) = (delta.X, delta.Y, delta.Z);
        x += dx; y += dy; z += dz;
        for (var i = 0; i < count; i++)
        {
            var elem = space.GetCell(x, y, z);
            if (!set.Add(elem))
            {
                ctx.Reflect();
                return;
            }

            x += dx; y += dy; z += dz;
        }

        PushSet(ctx, set);
    }

    [FingerprintInstruction('I', Effects = FingerprintEffects.MayReflect, Description = "Pop b, pop a → push (a ∩ b)")]
    static void Intersect(CountedCells bCounted, CountedCells aCounted, IFungeExecutionContext ctx)
    {
        if (!TryToSets(ctx, bCounted, aCounted, out var b, out var a))
            return;
        a.IntersectWith(b);
        PushSet(ctx, a);
    }

    [FingerprintInstruction('M', Effects = FingerprintEffects.MayReflect, Description = "Pop set, pop value → push 1 if value in set else 0")]
    static void Member(CountedCells counted, int value, IFungeExecutionContext ctx)
    {
        if (!TryToSet(counted, out var set, out var duplicate))
        {
            // The value below the set was not popped yet originally.
            ctx.Push(value);
            PushBackTail(ctx, counted, duplicate);
            ctx.Reflect();
            return;
        }

        ctx.Push(set.Contains(value) ? 1 : 0);
    }

    [FingerprintInstruction('P', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect,
        Description = "Pop set → print; reflect if no IFungeOutputContext")]
    static async ValueTask Print(CountedCells counted, IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeOutputContext output)
        {
            PushBackCounted(ctx, counted);
            ctx.Reflect();
            return;
        }

        if (!TryToSet(counted, out var set, out var duplicate))
        {
            PushBackTail(ctx, counted, duplicate);
            ctx.Reflect();
            return;
        }

        var sb = new StringBuilder("{");
        var first = true;
        foreach (var elem in set)
        {
            if (!first) sb.Append(", ");
            sb.Append(elem.ToString(CultureInfo.InvariantCulture));
            first = false;
        }

        sb.Append('}');
        await output.WriteStringAsync(sb.ToString(), cancellationToken);
    }

    [FingerprintInstruction('R', Effects = FingerprintEffects.MayReflect, Description = "Pop set, pop value → push (set - {value})")]
    static void RemoveElement(int value, CountedCells counted, IFungeExecutionContext ctx)
    {
        if (!TryToSet(counted, out var set, out var duplicate))
        {
            PushBackTail(ctx, counted, duplicate);
            ctx.Reflect();
            return;
        }

        set.Remove(value);
        PushSet(ctx, set);
    }

    [FingerprintInstruction('S', Effects = FingerprintEffects.MayReflect, Description = "Pop b, pop a → push (a - b)")]
    static void Subtract(CountedCells bCounted, CountedCells aCounted, IFungeExecutionContext ctx)
    {
        if (!TryToSets(ctx, bCounted, aCounted, out var b, out var a))
            return;
        a.ExceptWith(b);
        PushSet(ctx, a);
    }

    [FingerprintInstruction('U', Effects = FingerprintEffects.MayReflect, Description = "Pop b, pop a → push (a ∪ b)")]
    static void Union(CountedCells bCounted, CountedCells aCounted, IFungeExecutionContext ctx)
    {
        if (!TryToSets(ctx, bCounted, aCounted, out var b, out var a))
            return;
        a.UnionWith(b);
        PushSet(ctx, a);
    }

    [FingerprintInstruction('W', Effects = FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "Pop dest_v, pop delta_v, pop set → write to space; push set back")]
    static void WriteToSpace(VectorOperand dest, VectorOperand delta, CountedCells counted, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeSpaceContext space)
        {
            PushBackCounted(ctx, counted);
            PushVector(ctx, delta);
            PushVector(ctx, dest);
            ctx.Reflect();
            return;
        }

        if (!TryToSet(counted, out var set, out var duplicate))
        {
            PushBackTail(ctx, counted, duplicate);
            ctx.Reflect();
            return;
        }

        var (x, y, z) = (dest.X, dest.Y, dest.Z);
        var (dx, dy, dz) = (delta.X, delta.Y, delta.Z);
        space.SetCell(x, y, z, set.Count);
        x += dx; y += dy; z += dz;
        foreach (var elem in set)
        {
            space.SetCell(x, y, z, elem);
            x += dx; y += dy; z += dz;
        }

        PushSet(ctx, set);
    }

    [FingerprintInstruction('X', Effects = FingerprintEffects.MayReflect, Description = "Pop b, pop a → push b, push a (exchange)")]
    static void Exchange(CountedCells bCounted, CountedCells aCounted, IFungeExecutionContext ctx)
    {
        if (!TryToSets(ctx, bCounted, aCounted, out var b, out var a))
            return;
        PushSet(ctx, b);
        PushSet(ctx, a);
    }

    [FingerprintInstruction('Z', Effects = FingerprintEffects.MayReflect, Description = "Pop set → discard")]
    static void Discard(CountedCells counted, IFungeExecutionContext ctx)
    {
        if (!TryToSet(counted, out _, out var duplicate))
        {
            PushBackTail(ctx, counted, duplicate);
            ctx.Reflect();
        }
    }
}
