using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Fingerprints.Turt;

sealed class TestContext : IFungeExecutionContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
}

public class TurtleFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(TurtleFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        return instr.Handler;
    }

    [Test]
    public async Task Handprint_IsTurtMagic()
        => await Assert.That(new TurtleFingerprint().Handprint).IsEqualTo(0x54555254);

    [Test]
    public async Task MovementHeadingPenAndSvgExport_WorkEndToEnd()
    {
        string? capturedSvg = null;
        var fp = new TurtleFingerprint(name: null, outputPath: null, onPrintSvg: svg => capturedSvg = svg);
        var ctx = new TestContext();

        var queryHeading = await Instruction(fp, 'A');
        var back = await Instruction(fp, 'B');
        var color = await Instruction(fp, 'C');
        var display = await Instruction(fp, 'D');
        var queryPen = await Instruction(fp, 'E');
        var forward = await Instruction(fp, 'F');
        var setHeading = await Instruction(fp, 'H');
        var print = await Instruction(fp, 'I');
        var turnLeft = await Instruction(fp, 'L');
        var clearPaper = await Instruction(fp, 'N');
        var penPos = await Instruction(fp, 'P');
        var queryPos = await Instruction(fp, 'Q');
        var turnRight = await Instruction(fp, 'R');
        var teleport = await Instruction(fp, 'T');
        var queryBounds = await Instruction(fp, 'U');

        // Clear with white background
        ctx.Push(0xFFFFFF);
        await clearPaper(ctx);
        await Assert.That(fp.BackgroundColor).IsEqualTo(0xFFFFFFu);

        // Set pen color red, pen down, verify E=1
        ctx.Push(0xFF0000);
        await color(ctx);
        ctx.Push(1);
        await penPos(ctx);
        await queryPen(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(1);

        // Move forward 10 along East (0 deg) -> (10, 0)
        ctx.Push(10);
        await forward(ctx);
        await queryPos(ctx);
        var y1 = ctx.Pop();
        var x1 = ctx.Pop();
        await Assert.That((x1, y1)).IsEqualTo((10, 0));

        // Turn right 90 -> South (90 deg), forward 5 -> (10, 5)
        ctx.Push(90);
        await turnRight(ctx);
        await queryHeading(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(90);

        ctx.Push(5);
        await forward(ctx);
        await Assert.That((fp.X, fp.Y)).IsEqualTo((10, 5));

        // Turn left 90 -> East (0 deg), back 4 -> (6, 5)
        ctx.Push(90);
        await turnLeft(ctx);
        ctx.Push(4);
        await back(ctx);
        await Assert.That((fp.X, fp.Y)).IsEqualTo((6, 5));

        // Set heading explicitly to 270
        ctx.Push(270);
        await setHeading(ctx);
        await Assert.That(fp.HeadingDegrees).IsEqualTo(270);

        // Teleport to (0, 0) without drawing, drop dot via display=1
        ctx.Push(0);
        ctx.Push(0);
        await teleport(ctx);
        await Assert.That((fp.X, fp.Y)).IsEqualTo((0, 0));
        ctx.Push(1);
        await display(ctx);

        // Export SVG
        await print(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(capturedSvg).IsNotNull();
        await Assert.That(capturedSvg!).Contains("<svg");
        await Assert.That(capturedSvg!).Contains("#ffffff");
        await Assert.That(capturedSvg!).Contains("#ff0000");
        await Assert.That(capturedSvg!).Contains("M0,0 L10,0 L10,5 L6,5");
        await Assert.That(capturedSvg!).Contains("<circle");

        // Query bounds
        await queryBounds(ctx);
        var maxY = ctx.Pop();
        var maxX = ctx.Pop();
        var minY = ctx.Pop();
        var minX = ctx.Pop();
        await Assert.That((minX, minY, maxX, maxY)).IsEqualTo(
            (TurtleFingerprint.MinCoordinate, TurtleFingerprint.MinCoordinate, TurtleFingerprint.MaxCoordinate, TurtleFingerprint.MaxCoordinate));
    }

    [Test]
    public async Task PrintDrawing_WritesFileWhenOutputPathSpecified()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"funge_turt_{Guid.NewGuid():N}.svg");
        try
        {
            var fp = new TurtleFingerprint(name: null, outputPath: tempFile, onPrintSvg: null);
            var ctx = new TestContext();
            var penPos = await Instruction(fp, 'P');
            var forward = await Instruction(fp, 'F');
            var print = await Instruction(fp, 'I');

            ctx.Push(1);
            await penPos(ctx);
            ctx.Push(20);
            await forward(ctx);
            await print(ctx);

            await Assert.That(ctx.Reflected).IsFalse();
            await Assert.That(File.Exists(tempFile)).IsTrue();
            var content = File.ReadAllText(tempFile);
            await Assert.That(content).Contains("M0,0 L20,0");
        }
        finally
        {
            if (File.Exists(tempFile))
                File.Delete(tempFile);
        }
    }

    [Test]
    public async Task InvalidPenOrDisplayValues_Reflect()
    {
        var fp = new TurtleFingerprint();
        var penPos = await Instruction(fp, 'P');
        var display = await Instruction(fp, 'D');

        var ctx1 = new TestContext();
        ctx1.Push(2);
        await penPos(ctx1);
        await Assert.That(ctx1.Reflected).IsTrue();

        var ctx2 = new TestContext();
        ctx2.Push(-1);
        await display(ctx2);
        await Assert.That(ctx2.Reflected).IsTrue();
    }

    [Test]
    public async Task PenStateAndColorProperties_ReflectState()
    {
        var fp = new TurtleFingerprint();
        var ctx = new TestContext();
        await Assert.That(fp.IsPenDown).IsFalse();
        await Assert.That(fp.PenColor).IsEqualTo(0u);

        ctx.Push(0x00FF00);
        await (await Instruction(fp, 'C'))(ctx);
        ctx.Push(1);
        await (await Instruction(fp, 'P'))(ctx);
        await Assert.That(fp.IsPenDown).IsTrue();
        await Assert.That(fp.PenColor).IsEqualTo(0x00FF00u);

        // Pen up again (P with 0).
        ctx.Push(0);
        await (await Instruction(fp, 'P'))(ctx);
        await Assert.That(fp.IsPenDown).IsFalse();
        await (await Instruction(fp, 'E'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(0);
    }

    [Test]
    public async Task MoveWithPenUp_DoesNotDraw_AndDisplayZeroIsNoOp()
    {
        string? capturedSvg = null;
        var fp = new TurtleFingerprint(name: null, outputPath: null, onPrintSvg: svg => capturedSvg = svg);
        var ctx = new TestContext();

        ctx.Push(7);
        await (await Instruction(fp, 'F'))(ctx);
        await Assert.That((fp.X, fp.Y)).IsEqualTo((7, 0));

        ctx.Push(0);
        await (await Instruction(fp, 'D'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();

        await (await Instruction(fp, 'I'))(ctx);
        await Assert.That(capturedSvg).IsNotNull();
        await Assert.That(capturedSvg!).DoesNotContain("<path");
        await Assert.That(capturedSvg!).DoesNotContain("<circle");
    }

    [Test]
    public async Task NegativeHeading_Normalizes_AndCoordinatesClamp()
    {
        var fp = new TurtleFingerprint();
        var ctx = new TestContext();

        ctx.Push(-90);
        await (await Instruction(fp, 'H'))(ctx);
        await Assert.That(fp.HeadingDegrees).IsEqualTo(270);

        // Teleport beyond the valid range clamps to the bounds (y on top, x below).
        ctx.Push(2_000_000_000);
        ctx.Push(-2_000_000_000);
        await (await Instruction(fp, 'T'))(ctx);
        await Assert.That(fp.X).IsEqualTo(TurtleFingerprint.MaxCoordinate);
        await Assert.That(fp.Y).IsEqualTo(TurtleFingerprint.MinCoordinate);
    }

    [Test]
    public async Task DotAtSamePosition_IsRecoloredNotDuplicated()
    {
        string? capturedSvg = null;
        var fp = new TurtleFingerprint(name: null, outputPath: null, onPrintSvg: svg => capturedSvg = svg);
        var ctx = new TestContext();

        ctx.Push(0xFF0000);
        await (await Instruction(fp, 'C'))(ctx);
        ctx.Push(1);
        await (await Instruction(fp, 'P'))(ctx);
        // Drop a dot at the origin, then change colour without moving:
        // the existing dot is recoloured in place.
        ctx.Push(1);
        await (await Instruction(fp, 'D'))(ctx);
        ctx.Push(0x0000FF);
        await (await Instruction(fp, 'C'))(ctx);

        // A second dot elsewhere is appended, not merged with the first.
        ctx.Push(5);
        ctx.Push(5);
        await (await Instruction(fp, 'T'))(ctx);
        ctx.Push(1);
        await (await Instruction(fp, 'D'))(ctx);

        await (await Instruction(fp, 'I'))(ctx);
        await Assert.That(capturedSvg).IsNotNull();
        await Assert.That(capturedSvg!).Contains("#0000ff");
        await Assert.That(capturedSvg!).DoesNotContain("#ff0000");
    }

    [Test]
    public async Task PrintDrawing_ToUnwritablePath_Reflects()
    {
        var badPath = Path.Combine(Path.GetTempPath(), $"funge_turt_missing_{Guid.NewGuid():N}", "out.svg");
        var fp = new TurtleFingerprint(name: null, outputPath: badPath, onPrintSvg: null);
        var ctx = new TestContext();

        await (await Instruction(fp, 'I'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task StateCapture_RoundTripsDrawing()
    {
        var fp = new TurtleFingerprint();
        fp.RestoreState(
        [
            new FingerprintStateEntry(-1,
                [BitConverter.DoubleToInt64Bits(90.0),
                 3, 4, -1, 5, -2, 6, 0xFF0000, 0x00FF00, 1, 0]),
            new FingerprintStateEntry(-2, [0, 0, 3, 4, 0xFF0000]),
            new FingerprintStateEntry(-3, [1, 1, 0x0000FF]),
        ]);
        await Assert.That(fp.X).IsEqualTo(3);
        await Assert.That(fp.Y).IsEqualTo(4);
        await Assert.That(fp.HeadingDegrees).IsEqualTo(90);
        await Assert.That(fp.IsPenDown).IsTrue();
        await Assert.That(fp.PenColor).IsEqualTo(0xFF0000u);
        await Assert.That(fp.BackgroundColor).IsEqualTo(0x00FF00u);

        await Assert.That(fp.TryCaptureState(out var entries)).IsTrue();
        await Assert.That(entries.Count).IsEqualTo(3);
        await Assert.That(entries[1].Key).IsEqualTo(-2);
        await Assert.That(entries[2].Key).IsEqualTo(-3);

        var restored = new TurtleFingerprint();
        restored.RestoreState(entries);
        await Assert.That(restored.ToSvg()).IsEqualTo(fp.ToSvg());
    }

    [Test]
    public async Task StateCapture_InvalidEntries_Throw()
    {
        var fp = new TurtleFingerprint();
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => Task.Run(() => fp.RestoreState(null!)));
        // Missing header.
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([])));
        // Unknown key.
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(0, [])])));
        // Duplicate header.
        var header = new FingerprintStateEntry(-1,
            [0, 0, 0, 0, 0, 0, 0, 0, -1, 0, 1]);
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([header, header])));
        // Bad segment shape.
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [header, new FingerprintStateEntry(-2, [1, 2])])));
        // Bad dot shape.
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [header, new FingerprintStateEntry(-3, [1])])));
        // Non-finite heading.
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [new FingerprintStateEntry(-1,
                    [BitConverter.DoubleToInt64Bits(double.NaN),
                     0, 0, 0, 0, 0, 0, 0, -1, 0, 1])])));
        // Out-of-range flag.
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [new FingerprintStateEntry(-1,
                    [0, 0, 0, 0, 0, 0, 0, 0, -1, 2, 1])])));
        // Inverted bounds.
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [new FingerprintStateEntry(-1,
                    [0, 0, 0, 5, 0, 0, 0, 0, -1, 0, 1])])));
        // Segment coordinate past int / negative color.
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [header, new FingerprintStateEntry(-2,
                    [(long)int.MaxValue + 1, 0, 0, 0, 0])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [header, new FingerprintStateEntry(-3, [0, 0, -1])])));
    }

}
