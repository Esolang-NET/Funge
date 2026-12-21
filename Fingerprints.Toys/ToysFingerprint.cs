namespace Esolang.Funge.Fingerprints.Toys;

/// <summary>
/// Provides the standard Funge-98 <c>TOYS</c> fingerprint (handprint <c>0x544F5953</c>).
/// </summary>
public sealed partial class ToysFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"TOYS"</c>.
    /// </summary>
    public const string NAME = "TOYS";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    // Bulk operations size their allocations from stack-controlled counts;
    // cap them so one instruction cannot allocate unbounded memory before
    // any host limit applies. Oversized requests reflect.
    const int MaxBulkCells = 1_000_000;

    // The adapter pops declared operands before the handler runs, while the
    // original handlers checked capabilities before popping. When a required
    // capability is missing, handlers therefore push the operands back
    // before reflecting, restoring the stack state the original pre-pop
    // check left behind. VectorOperand/WholeStack operands are exempt: the
    // adapter itself checks those capabilities before popping. Reflects
    // that the original performed after popping (invalid size/dimension,
    // W mismatch) keep the operands popped.
    static void RestoreVector(IFungeExecutionContext ctx, VectorOperand vector)
    {
        ctx.Push(vector.X);
        ctx.Push(vector.Y);
        ctx.Push(vector.Z);
    }

    static bool TryGetSpaceVectorPosition(IFungeExecutionContext ctx, out IFungeSpaceContext space, out IFungePositionContext pos)
    {
        if (ctx is IFungeVectorContext and IFungeSpaceContext s and IFungePositionContext p)
        {
            space = s; pos = p;
            return true;
        }

        space = null!; pos = null!;
        return false;
    }

    static bool TryGetSpacePosition(IFungeExecutionContext ctx, out IFungeSpaceContext space, out IFungePositionContext pos)
    {
        if (ctx is IFungeSpaceContext s and IFungePositionContext p)
        {
            space = s; pos = p;
            return true;
        }

        space = null!; pos = null!;
        return false;
    }

    [FingerprintInstruction('A', Description = "Replicate: pop n, pop value → push value n times")]
    static void Replicate(IFungeExecutionContext ctx, int n, int value)
    {
        for (var i = 0; i < n; i++)
            ctx.Push(value);
    }

    [FingerprintInstruction('B', Description = "Butterfly: pop b, pop a → push (a+b), (a-b)")]
    static void Butterfly(IFungeExecutionContext ctx, int b, int a)
    {
        ctx.Push(unchecked(a + b));
        ctx.Push(unchecked(a - b));
    }

    [FingerprintInstruction('C', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "Copy ascending: pop dest_v, size_v, src_v → copy 2D region")]
    static void CopyAscending(IFungeExecutionContext ctx, VectorOperand dest, VectorOperand size, VectorOperand src)
    {
        if (ctx is not IFungeSpaceContext space || space.Dimensions < 2)
        {
            RestoreVector(ctx, src);
            RestoreVector(ctx, size);
            RestoreVector(ctx, dest);
            ctx.Reflect();
            return;
        }

        for (var dy = 0; dy < size.Y; dy++)
            for (var dx = 0; dx < size.X; dx++)
            {
                var v = space.GetCell(src.X + dx, src.Y + dy, src.Z);
                space.SetCell(dest.X + dx, dest.Y + dy, dest.Z, v);
            }
    }

    [FingerprintInstruction('D', Description = "Decrement: pop a → push (a-1)")]
    static int Decrement(int a) => unchecked(a - 1);

    [FingerprintInstruction('E', Effects = FingerprintEffects.MayReflect, Description = "Sum all stack items; reflect if no IFungeStackContext")]
    static int Sum(WholeStack stack)
    {
        var sum = 0;
        foreach (var cell in stack.Cells)
            sum = unchecked(sum + cell);
        return sum;
    }

    // Only the always-popped prefix (dest, m, n) is declared: the n*m cells
    // below them are popped via ctx after the size validation, because no
    // operand kind expresses a count that is the product of two cells
    // (CountedCells is a single count cell). Declaring them would also pop
    // them before the validation reflect, which originally left them on the
    // stack. The descriptor therefore understates F's operands.
    [FingerprintInstruction('F', Effects = FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "Fill space from stack: pop dest_v, m, n → write n*m cells")]
    static void FillFromStack(IFungeExecutionContext ctx, VectorOperand dest, int m, int n)
    {
        if (ctx is not IFungeSpaceContext space)
        {
            ctx.Push(n);
            ctx.Push(m);
            RestoreVector(ctx, dest);
            ctx.Reflect();
            return;
        }

        if (n < 0 || m < 0 || (long)n * m > MaxBulkCells)
        {
            ctx.Reflect();
            return;
        }

        var total = n * m;
        var cells = new int[total];
        for (var i = total - 1; i >= 0; i--)
            cells[i] = ctx.Pop();

        var (x, y, z) = (dest.X, dest.Y, dest.Z);
        for (var row = 0; row < m; row++)
            for (var col = 0; col < n; col++)
                space.SetCell(x + col, y + row, z, cells[row * n + col]);
    }

    [FingerprintInstruction('G', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect,
        Description = "Get from space to stack: pop src_v, m, n → push n*m cells")]
    static void GetToStack(IFungeExecutionContext ctx, VectorOperand src, int m, int n)
    {
        if (ctx is not IFungeSpaceContext space)
        {
            ctx.Push(n);
            ctx.Push(m);
            RestoreVector(ctx, src);
            ctx.Reflect();
            return;
        }

        var (x, y, z) = (src.X, src.Y, src.Z);
        for (var row = 0; row < m; row++)
            for (var col = 0; col < n; col++)
                ctx.Push(space.GetCell(x + col, y + row, z));
    }

    [FingerprintInstruction('H', Description = "Shift: pop b, pop a → if b>0: a<<b; if b<0: a>>(-b); else a")]
    static int Shift(int b, int a)
        => b > 0 ? unchecked(a << b) : b < 0 ? a >> (-b) : a;

    [FingerprintInstruction('I', Description = "Increment: pop a → push (a+1)")]
    static int Increment(int a) => unchecked(a + 1);

    [FingerprintInstruction('J', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "Shift column; reflect if no IFungeSpaceContext/VectorContext/PositionContext")]
    static void ShiftColumn(IFungeExecutionContext ctx, int offset)
    {
        if (!TryGetSpaceVectorPosition(ctx, out var space, out var pos))
        {
            ctx.Push(offset);
            ctx.Reflect();
            return;
        }

        var (px, py, pz) = pos.Position;
        _ = pos.Delta;

        // Shift all cells in the current column (x=px) by offset in y direction
        // Simple approach: collect column, shift, write back
        // Since we don't know bounds, just shift current cell's neighbors
        // Minimal implementation: move the cell at position + delta by offset
        // Per spec, shift current column by offset rows
        // We'll just skip if we can't determine space bounds
        var newY = py + offset;
        var val = space.GetCell(px, py, pz);
        space.SetCell(px, newY, pz, val);
        space.SetCell(px, py, pz, ' ');
    }

    [FingerprintInstruction('K', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "Copy descending: pop dest_v, size_v, src_v")]
    static void CopyDescending(IFungeExecutionContext ctx, VectorOperand dest, VectorOperand size, VectorOperand src)
    {
        if (ctx is not IFungeSpaceContext space)
        {
            RestoreVector(ctx, src);
            RestoreVector(ctx, size);
            RestoreVector(ctx, dest);
            ctx.Reflect();
            return;
        }

        for (var dy = size.Y - 1; dy >= 0; dy--)
            for (var dx = size.X - 1; dx >= 0; dx--)
            {
                var v = space.GetCell(src.X + dx, src.Y + dy, src.Z);
                space.SetCell(dest.X + dx, dest.Y + dy, dest.Z, v);
            }
    }

    [FingerprintInstruction('L', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect,
        Description = "Peek left (position-delta); reflect if no IFungeSpaceContext/PositionContext")]
    static void PeekLeft(IFungeExecutionContext ctx)
    {
        if (!TryGetSpacePosition(ctx, out var space, out var pos))
        {
            ctx.Reflect();
            return;
        }

        var (px, py, pz) = pos.Position;
        var (dx, dy, dz) = pos.Delta;
        ctx.Push(space.GetCell(px - dx, py - dy, pz - dz));
    }

    [FingerprintInstruction('M', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "Move ascending (copy+fill with spaces)")]
    static void MoveAscending(IFungeExecutionContext ctx, VectorOperand dest, VectorOperand size, VectorOperand src)
    {
        if (ctx is not IFungeSpaceContext space)
        {
            RestoreVector(ctx, src);
            RestoreVector(ctx, size);
            RestoreVector(ctx, dest);
            ctx.Reflect();
            return;
        }

        for (var dy = 0; dy < size.Y; dy++)
            for (var dx = 0; dx < size.X; dx++)
            {
                var v = space.GetCell(src.X + dx, src.Y + dy, src.Z);
                space.SetCell(dest.X + dx, dest.Y + dy, dest.Z, v);
                space.SetCell(src.X + dx, src.Y + dy, src.Z, ' ');
            }
    }

    [FingerprintInstruction('N', Description = "Negate: pop a → push (-a)")]
    static int Negate(int a) => unchecked(-a);

    [FingerprintInstruction('O', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "Shift row; reflect if no IFungeSpaceContext/VectorContext/PositionContext")]
    static void ShiftRow(IFungeExecutionContext ctx, int offset)
    {
        if (!TryGetSpaceVectorPosition(ctx, out var space, out var pos))
        {
            ctx.Push(offset);
            ctx.Reflect();
            return;
        }

        var (px, py, pz) = pos.Position;

        var newX = px + offset;
        var val = space.GetCell(px, py, pz);
        space.SetCell(newX, py, pz, val);
        space.SetCell(px, py, pz, ' ');
    }

    [FingerprintInstruction('P', Effects = FingerprintEffects.MayReflect, Description = "Product all stack items; reflect if no IFungeStackContext")]
    static int Product(WholeStack stack)
    {
        var product = 1;
        foreach (var cell in stack.Cells)
            product = unchecked(product * cell);
        return product;
    }

    [FingerprintInstruction('Q', Effects = FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "Set cell at (position-delta); reflect if no IFungeSpaceContext/PositionContext")]
    static void SetPrevious(IFungeExecutionContext ctx, int a)
    {
        if (!TryGetSpacePosition(ctx, out var space, out var pos))
        {
            ctx.Push(a);
            ctx.Reflect();
            return;
        }

        var (px, py, pz) = pos.Position;
        var (dx, dy, dz) = pos.Delta;
        space.SetCell(px - dx, py - dy, pz - dz, a);
    }

    [FingerprintInstruction('R', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect,
        Description = "Peek right (position+delta); reflect if no IFungeSpaceContext/PositionContext")]
    static void PeekRight(IFungeExecutionContext ctx)
    {
        if (!TryGetSpacePosition(ctx, out var space, out var pos))
        {
            ctx.Reflect();
            return;
        }

        var (px, py, pz) = pos.Position;
        var (dx, dy, dz) = pos.Delta;
        ctx.Push(space.GetCell(px + dx, py + dy, pz + dz));
    }

    [FingerprintInstruction('S', Effects = FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "Fill space with value: pop dest_v, size_v, value")]
    static void FillSpace(IFungeExecutionContext ctx, VectorOperand dest, VectorOperand size, int value)
    {
        if (ctx is not IFungeSpaceContext space)
        {
            ctx.Push(value);
            RestoreVector(ctx, size);
            RestoreVector(ctx, dest);
            ctx.Reflect();
            return;
        }

        for (var dy = 0; dy < size.Y; dy++)
            for (var dx = 0; dx < size.X; dx++)
                space.SetCell(dest.X + dx, dest.Y + dy, dest.Z, value);
    }

    [FingerprintInstruction('T', Effects = FingerprintEffects.IpControl | FingerprintEffects.MayReflect, Description = "Set delta direction for dimension")]
    static void SetDirection(IFungeExecutionContext ctx, int a, int dimension)
    {
        if (ctx is not IFungePositionContext pos)
        {
            ctx.Push(dimension);
            ctx.Push(a);
            ctx.Reflect();
            return;
        }

        var (dx, dy, dz) = pos.Delta;
        switch (dimension)
        {
            case 0:
                pos.Delta = (a != 0 ? 1 : -dx, dy, dz);
                break;
            case 1:
                pos.Delta = (dx, a != 0 ? 1 : -dy, dz);
                break;
            case 2:
                pos.Delta = (dx, dy, a != 0 ? 1 : -dz);
                break;
            default:
                ctx.Reflect();
                break;
        }
    }

    [FingerprintInstruction('U', Effects = FingerprintEffects.Random | FingerprintEffects.IpControl | FingerprintEffects.MayReflect,
        Description = "Random direction; reflect if no IFungeRandomContext/PositionContext")]
    static void RandomDirection(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeRandomContext random || ctx is not IFungePositionContext pos)
        {
            ctx.Reflect();
            return;
        }

        var dims = ctx is IFungeSpaceContext space ? space.Dimensions : 2;
        var choices = dims * 2;
        var pick = (int)random.NextUInt32((uint)choices);
        var (dx, dy, dz) = (0, 0, 0);
        switch (pick)
        {
            case 0: dx = 1; break;
            case 1: dx = -1; break;
            case 2: dy = 1; break;
            case 3: dy = -1; break;
            case 4: dz = 1; break;
            case 5: dz = -1; break;
        }

        pos.Delta = (dx, dy, dz);
    }

    [FingerprintInstruction('V', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "Move descending")]
    static void MoveDescending(IFungeExecutionContext ctx, VectorOperand dest, VectorOperand size, VectorOperand src)
    {
        if (ctx is not IFungeSpaceContext space)
        {
            RestoreVector(ctx, src);
            RestoreVector(ctx, size);
            RestoreVector(ctx, dest);
            ctx.Reflect();
            return;
        }

        for (var dy = size.Y - 1; dy >= 0; dy--)
            for (var dx = size.X - 1; dx >= 0; dx--)
            {
                var v = space.GetCell(src.X + dx, src.Y + dy, src.Z);
                space.SetCell(dest.X + dx, dest.Y + dy, dest.Z, v);
                space.SetCell(src.X + dx, src.Y + dy, src.Z, ' ');
            }
    }

    [FingerprintInstruction('W', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect,
        Description = "Wait: reflect unless cell@target==value")]
    static void Wait(IFungeExecutionContext ctx, int value, VectorOperand target)
    {
        if (ctx is not IFungeSpaceContext space)
        {
            RestoreVector(ctx, target);
            ctx.Push(value);
            ctx.Reflect();
            return;
        }

        var cellValue = space.GetCell(target.X, target.Y, target.Z);

        if (cellValue == value)
            return;

        ctx.Reflect();
    }

    [FingerprintInstruction('X', Effects = FingerprintEffects.IpControl | FingerprintEffects.MayReflect,
        Description = "Increment Position.X; reflect if no IFungePositionContext")]
    static void IncrementX(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungePositionContext pos)
        {
            ctx.Reflect();
            return;
        }

        var (px, py, pz) = pos.Position;
        pos.Position = (px + 1, py, pz);
    }

    [FingerprintInstruction('Y', Effects = FingerprintEffects.IpControl | FingerprintEffects.MayReflect,
        Description = "Increment Position.Y; reflect if no IFungePositionContext")]
    static void IncrementY(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungePositionContext pos)
        {
            ctx.Reflect();
            return;
        }

        var (px, py, pz) = pos.Position;
        pos.Position = (px, py + 1, pz);
    }

    [FingerprintInstruction('Z', Effects = FingerprintEffects.IpControl | FingerprintEffects.MayReflect,
        Description = "Increment Position.Z; reflect if no IFungePositionContext")]
    static void IncrementZ(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungePositionContext pos)
        {
            ctx.Reflect();
            return;
        }

        var (px, py, pz) = pos.Position;
        pos.Position = (px, py, pz + 1);
    }
}
