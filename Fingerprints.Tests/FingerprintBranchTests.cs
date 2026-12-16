namespace Esolang.Funge.Fingerprints;

/// <summary>
/// Branch-completeness tests for migrated fingerprint handlers: edge inputs
/// (minimum values, invalid dates/letters, 1D space, atoi shapes) that the
/// per-fingerprint suites do not reach.
/// </summary>
public class FingerprintBranchTests
{
    sealed class Ctx :
        IFungeExecutionContext,
        IFungeVectorContext,
        IFungeStackContext,
        IFungeSpaceContext,
        IFungePositionContext,
        IFungeSemanticsContext
    {
        public List<int> Stack { get; } = [];
        public bool Reflected { get; private set; }
        public int StackDepth => Stack.Count;
        public int Dimensions => 1;
        public (int X, int Y, int Z) Position { get; set; }
        public (int X, int Y, int Z) Delta { get; set; } = (1, 0, 0);
        readonly Dictionary<char, Stack<FingerprintInstructionDefinition>> _semantics = [];

        public void Push(int value) => Stack.Add(value);
        public int Pop()
        {
            if (Stack.Count == 0)
                return 0;
            var value = Stack[^1];
            Stack.RemoveAt(Stack.Count - 1);
            return value;
        }
        public int Peek() => Stack.Count == 0 ? 0 : Stack[^1];
        public void Reflect() => Reflected = true;
        public (int X, int Y, int Z) PopVector()
        {
            var z = Pop();
            var y = Pop();
            var x = Pop();
            return (x, y, z);
        }
        public void PushVector(int x, int y, int z)
        {
            Push(x);
            Push(y);
            Push(z);
        }
        public int GetCell(int x, int y, int z) => ' ';
        public void SetCell(int x, int y, int z, int value) { }
        public void SuppressAdvance() { }
        public void PushSemantic(char letter, FingerprintInstructionDefinition instruction)
        {
            if (!_semantics.TryGetValue(letter, out var stack))
                _semantics[letter] = stack = new Stack<FingerprintInstructionDefinition>();
            stack.Push(instruction);
        }
        public FingerprintInstructionDefinition? PopSemantic(char letter)
        {
            if (_semantics.TryGetValue(letter, out var stack) && stack.Count > 0)
                return stack.Pop();
            return null;
        }
        public FingerprintInstructionDefinition? PeekSemantic(char letter)
        {
            if (_semantics.TryGetValue(letter, out var stack) && stack.Count > 0)
                return stack.Peek();
            return null;
        }
    }

    static async Task<Ctx> Run(IFingerprint fingerprint, char letter, params int[] cells)
    {
        var ctx = new Ctx();
        ctx.Stack.AddRange(cells);
        await fingerprint.Instructions[letter].Handler(ctx);
        return ctx;
    }

    static int[] StringCells(string value)
    {
        // 0gnirts on the stack: 0 at the bottom, last char on top.
        var cells = new List<int> { 0 };
        cells.AddRange(value.Select(static c => (int)c));
        return [.. cells];
    }

    [Test]
    public async Task AbsoluteValue_MinimumValueStays()
    {
        var fixp = await Run(new Fixp.FixedPointFingerprint(), 'V', int.MinValue);
        await Assert.That(fixp.Stack).IsEquivalentTo([int.MinValue]);
        var imth = await Run(new Imth.IntegerMathFingerprint(), 'B', int.MinValue);
        await Assert.That(imth.Stack).IsEquivalentTo([int.MinValue]);
        var lng = await Run(new Long.LongIntegerFingerprint(), 'B', 0, int.MinValue);
        await Assert.That(lng.Stack).IsEquivalentTo([0, int.MinValue]);
    }

    [Test]
    public async Task VectorAndDefinitionEquality_Mismatches()
    {
        await Assert.That(new VectorOperand(1, 2, 3) == new VectorOperand(1, 9, 3)).IsFalse();
        await Assert.That(new VectorOperand(1, 2, 3) == new VectorOperand(1, 2, 9)).IsFalse();
        static ValueTask One(IFungeExecutionContext ctx) => default;
        static ValueTask Two(IFungeExecutionContext ctx) => default;
        await Assert.That(
            new FingerprintInstructionDefinition(One)
            == new FingerprintInstructionDefinition(Two)).IsFalse();
    }

    [Test]
    public async Task Date_InvalidDatesReflect()
    {
        var date = new Date.DateFingerprint();
        // Stack order is year, month, day (day popped first).
        foreach (var cells in new int[][]
        {
            [0, 1, 1],
            [10000, 1, 1],
            [2026, 0, 1],
            [2026, 13, 1],
            [2026, 1, 0],
            [2026, 1, 32],
        })
        {
            var ctx = await Run(date, 'J', cells);
            await Assert.That(ctx.Reflected).IsTrue();
        }
        // Year + day-of-year (day-of-year popped first).
        foreach (var cells in new int[][] { [2026, -1], [2026, 365], [0, 0] })
        {
            var ctx = await Run(date, 'T', cells);
            await Assert.That(ctx.Reflected).IsTrue();
        }
    }

    [Test]
    public async Task Fing_EmptySemanticsAndInvalidLetters()
    {
        var fing = new Fing.FingerprintSemanticsFingerprint();
        // Swap/copy with empty semantics stacks installs reflect semantics.
        var swap = await Run(fing, 'X', 1, 0);
        await Assert.That(swap.Reflected).IsFalse();
        var copy = await Run(fing, 'Z', 1, 0);
        await Assert.That(copy.Reflected).IsFalse();
        // Invalid letters in each position reflect.
        foreach (var cells in new int[][] { [0, 99], [99, 0], [-1, 0] })
        {
            var ctx = await Run(fing, 'X', cells);
            await Assert.That(ctx.Reflected).IsTrue();
            var copyCtx = await Run(fing, 'Z', cells);
            await Assert.That(copyCtx.Reflected).IsTrue();
        }
    }

    [Test]
    public async Task Orth_OneDimensionalSpaceReflects()
    {
        var orth = new Orth.OrthogonalFingerprint();
        var w = await Run(orth, 'W', 5);
        await Assert.That(w.Reflected).IsTrue();
        await Assert.That(w.Stack).IsEquivalentTo([5]);
        var y = await Run(orth, 'Y', 6);
        await Assert.That(y.Reflected).IsTrue();
        await Assert.That(y.Stack).IsEquivalentTo([6]);
    }

    [Test]
    public async Task Strn_AtoiShapesAndSliceValidation()
    {
        var strn = new Strn.StringFingerprint();
        var negative = await Run(strn, 'V', StringCells("  -12"));
        await Assert.That(negative.Stack).IsEquivalentTo([-12]);
        var positive = await Run(strn, 'V', StringCells("  +12"));
        await Assert.That(positive.Stack).IsEquivalentTo([12]);
        var blank = await Run(strn, 'V', StringCells("   "));
        await Assert.That(blank.Stack).IsEquivalentTo([0]);
        // Slice: string, start, count (count popped first).
        foreach (var (start, count) in new (int, int)[] { (-1, 1), (0, -1), (9, 1) })
        {
            var cells = StringCells("abc").Concat([start, count]).ToArray();
            var ctx = await Run(strn, 'M', cells);
            await Assert.That(ctx.Reflected).IsTrue();
        }
    }

    [Test]
    public async Task Turt_MoveWestAndNorthUpdatesBounds()
    {
        var turt = new Turt.TurtleFingerprint();
        var ctx = new Ctx();
        ctx.Stack.Add(-5);
        await turt.Instructions['F'].Handler(ctx);
        ctx.Stack.Add(90);
        await turt.Instructions['L'].Handler(ctx);
        ctx.Stack.Add(-5);
        await turt.Instructions['F'].Handler(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Fing_LetterCellsAndFprtPrecisionAndStckBlockValidation()
    {
        var fing = new Fing.FingerprintSemanticsFingerprint();
        var swap = await Run(fing, 'X', 'B', 'A');
        await Assert.That(swap.Reflected).IsFalse();
        var copy = await Run(fing, 'Z', 'B', 'A');
        await Assert.That(copy.Reflected).IsFalse();

        var fprt = new Fprt.FormattedPrintFingerprint();
        var floatCells = new[] { 0 }.Concat(StringCells("%.9999f")).ToArray();
        var floatCtx = await Run(fprt, 'F', floatCells);
        await Assert.That(floatCtx.Reflected).IsTrue();
        var doubleCells = new[] { 0, 0 }.Concat(StringCells("%.9999f")).ToArray();
        var doubleCtx = await Run(fprt, 'D', doubleCells);
        await Assert.That(doubleCtx.Reflected).IsTrue();

        var stck = new Stck.StackManipulationFingerprint();
        foreach (var (start, end) in new (int, int)[] { (-1, 0), (0, -1), (0, 1) })
        {
            var ctx = await Run(stck, 'K', 7, 8, start, end);
            await Assert.That(ctx.Reflected).IsTrue();
        }
    }

    [Test]
    public async Task StckReverseWithoutSecondTerminator_AndDisposedSock()
    {
        var stck = new Stck.StackManipulationFingerprint();
        var ctx = await Run(stck, 'Z', 65, 66, 0);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Stack).IsEquivalentTo([66, 65, 0]);

        var sock = new Sock.SocketFingerprint();
        sock.Dispose();
        var sockCtx = await Run(sock, 'K', 1);
        await Assert.That(sockCtx.Reflected).IsTrue();
    }

    [Test]
    public async Task Fixp_OutOfRangeResultsReflect()
    {
        var fixp = new Fixp.FixedPointFingerprint();
        foreach (var (letter, value) in new (char, int)[]
        {
            ('T', 899_999), ('T', -899_999),
            ('P', int.MaxValue), ('P', int.MinValue),
        })
        {
            var ctx = await Run(fixp, letter, value);
            await Assert.That(ctx.Reflected).IsTrue();
        }
    }
}
