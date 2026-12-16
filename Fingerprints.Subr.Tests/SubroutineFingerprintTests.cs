using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Fingerprints.Subr;

sealed class TestContext :
    IFungeExecutionContext,
    IFungeInstructionPointerContext,
    IFungePositionContext,
    IFungeVectorContext,
    IFungeStorageOffsetContext
{
    readonly Stack<int> _stack = new();

    public bool Reflected { get; set; }
    public int InstructionPointerId { get; set; } = 1;
    public (int X, int Y, int Z) Position { get; set; } = (2, 3, 0);
    public (int X, int Y, int Z) Delta { get; set; } = (1, 0, 0);
    public (int X, int Y, int Z) StorageOffset { get; set; } = (10, 20, 30);
    public bool AdvanceSuppressed { get; private set; }

    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
    public void SuppressAdvance() => AdvanceSuppressed = true;
    public void ResetSuppressAdvance() => AdvanceSuppressed = false;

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
}

sealed class CoreOnlyContext : IFungeExecutionContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
}

sealed class NoOffsetContext :
    IFungeExecutionContext,
    IFungeInstructionPointerContext,
    IFungePositionContext,
    IFungeVectorContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public int InstructionPointerId { get; set; } = 1;
    public (int X, int Y, int Z) Position { get; set; } = (2, 3, 0);
    public (int X, int Y, int Z) Delta { get; set; } = (1, 0, 0);
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
    public void SuppressAdvance() { }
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
}

public class SubroutineFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(SubroutineFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        Assert.NotNull(instr);
        return instr;
    }

    [Test]
    public async Task Handprint_IsSubrMagic()
        => await Assert.That(new SubroutineFingerprint().Handprint).IsEqualTo(0x53554252);

    [Test]
    public async Task CallAndReturn_PreservesArgsAndRestoresPositionAndDelta()
    {
        var fp = new SubroutineFingerprint();
        var ctx = new TestContext { Position = (4, 1, 0), Delta = (0, 1, 0) };
        var call = await Instruction(fp, 'C');
        var ret = await Instruction(fp, 'R');

        ctx.Push(10);
        ctx.Push(20);
        ctx.PushVector(7, 8, 1);
        ctx.Push(2);

        await call(ctx);

        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Position).IsEqualTo((7, 8, 1));
        await Assert.That(ctx.Delta).IsEqualTo((1, 0, 0));
        await Assert.That(ctx.AdvanceSuppressed).IsTrue();

        var b = ctx.Pop();
        var a = ctx.Pop();
        await Assert.That(a).IsEqualTo(10);
        await Assert.That(b).IsEqualTo(20);

        ctx.Push(a + b);
        ctx.Push(1);
        ctx.ResetSuppressAdvance();

        await ret(ctx);

        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Position).IsEqualTo((4, 1, 0));
        await Assert.That(ctx.Delta).IsEqualTo((0, 1, 0));
        await Assert.That(ctx.AdvanceSuppressed).IsFalse();
        await Assert.That(ctx.Pop()).IsEqualTo(30);
    }

    [Test]
    public async Task RelativeAndAbsoluteMode_ApplyStorageOffsetPerIp()
    {
        var fp = new SubroutineFingerprint();
        var ctx = new TestContext { InstructionPointerId = 1, StorageOffset = (10, 20, 30) };
        var setRelative = await Instruction(fp, 'O');
        var setAbsolute = await Instruction(fp, 'A');
        var jump = await Instruction(fp, 'J');

        await setRelative(ctx);
        ctx.PushVector(1, 2, 3);
        await jump(ctx);
        await Assert.That(ctx.Position).IsEqualTo((11, 22, 33));
        await Assert.That(ctx.Delta).IsEqualTo((1, 0, 0));
        await Assert.That(ctx.AdvanceSuppressed).IsTrue();

        fp.OnInstructionPointerCloned(1, 2);

        await setAbsolute(ctx);
        ctx.PushVector(1, 2, 3);
        await jump(ctx);
        await Assert.That(ctx.Position).IsEqualTo((1, 2, 3));

        ctx.InstructionPointerId = 2;
        ctx.PushVector(1, 2, 3);
        await jump(ctx);
        await Assert.That(ctx.Position).IsEqualTo((11, 22, 33));

        fp.OnInstructionPointerTerminated(2);
        ctx.PushVector(1, 2, 3);
        await jump(ctx);
        await Assert.That(ctx.Position).IsEqualTo((1, 2, 3));
    }

    [Test]
    public async Task NegativeArgCount_Reflects()
    {
        var fp = new SubroutineFingerprint();
        var call = await Instruction(fp, 'C');
        var ret = await Instruction(fp, 'R');

        var ctx1 = new TestContext();
        ctx1.Push(-1);
        await call(ctx1);
        await Assert.That(ctx1.Reflected).IsTrue();

        var ctx2 = new TestContext();
        ctx2.Push(-1);
        await ret(ctx2);
        await Assert.That(ctx2.Reflected).IsTrue();
    }

    [Test]
    public async Task MissingCapabilities_Reflects()
    {
        var fp = new SubroutineFingerprint();
        foreach (var ch in new[] { 'A', 'C', 'J', 'O', 'R' })
        {
            var instr = await Instruction(fp, ch);
            var ctx = new CoreOnlyContext();
            await instr(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
        }
    }

    [Test]
    public async Task RelativeCall_AppliesStorageOffsetToTarget()
    {
        var fp = new SubroutineFingerprint();
        var ctx = new TestContext { InstructionPointerId = 1, StorageOffset = (10, 20, 30) };

        await (await Instruction(fp, 'O'))(ctx);
        ctx.PushVector(1, 2, 3);
        ctx.Push(0); // arg count
        await (await Instruction(fp, 'C'))(ctx);

        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Position).IsEqualTo((11, 22, 33));
    }

    [Test]
    [Arguments('C')]
    [Arguments('J')]
    public async Task RelativeModeWithoutOffsetCapability_Reflects(char instruction)
    {
        var fp = new SubroutineFingerprint();
        var ctx = new NoOffsetContext();

        await (await Instruction(fp, 'O'))(ctx);
        ctx.PushVector(1, 2, 3);
        if (instruction == 'C')
            ctx.Push(0);
        await (await Instruction(fp, instruction))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

}
