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
        Assert.NotNull(instr);
        return instr;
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
}
