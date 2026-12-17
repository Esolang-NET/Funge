using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Fingerprints.Subr;

sealed class TestContext :
    IFungeExecutionContext,
    IFungeInstructionPointerContext,
    IFungePositionContext,
    IFungeVectorContext,
    IFungeStorageOffsetContext,
    IFungeStackContext
{
    public int StackDepth => _stack.Count;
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
    IFungeVectorContext,
    IFungeStackContext
{
    readonly Stack<int> _stack = new();
    public int StackDepth => _stack.Count;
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

sealed class VectorOnlyContext : IFungeExecutionContext, IFungeVectorContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public int StackDepth => _stack.Count;
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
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
}

sealed class StackOnlyContext : IFungeExecutionContext, IFungeStackContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public int StackDepth => _stack.Count;
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
}

public class SubroutineFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(SubroutineFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        return instr.Handler;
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
        ctx1.Push(7);
        ctx1.Push(-1);
        await call(ctx1);
        await Assert.That(ctx1.Reflected).IsTrue();
        await Assert.That(ctx1.Pop()).IsEqualTo(7);
        await Assert.That(ctx1.StackDepth).IsEqualTo(0);

        var ctx2 = new TestContext();
        ctx2.Push(7);
        ctx2.Push(-1);
        await ret(ctx2);
        await Assert.That(ctx2.Reflected).IsTrue();
        await Assert.That(ctx2.Pop()).IsEqualTo(7);
        await Assert.That(ctx2.StackDepth).IsEqualTo(0);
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
        await Assert.That(ctx.PopVector()).IsEqualTo((1, 2, 3));
        await Assert.That(ctx.StackDepth).IsEqualTo(0);
    }

    [Test]
    public async Task Call_OnEmptyStack_UsesZeroCountAndTarget()
    {
        var fp = new SubroutineFingerprint();
        var ctx = new TestContext { Position = (4, 1, 0), Delta = (0, 1, 0) };

        await (await Instruction(fp, 'C'))(ctx);

        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Position).IsEqualTo((0, 0, 0));
        await Assert.That(ctx.Delta).IsEqualTo((1, 0, 0));
        await Assert.That(ctx.PopVector()).IsEqualTo((0, 1, 0));
        await Assert.That(ctx.PopVector()).IsEqualTo((4, 1, 0));
        await Assert.That(ctx.StackDepth).IsEqualTo(0);
    }

    [Test]
    public async Task Call_WithMissingArgumentCells_PadsWithZeroes()
    {
        var fp = new SubroutineFingerprint();
        var ctx = new TestContext { Position = (4, 1, 0), Delta = (0, 1, 0) };
        ctx.PushVector(7, 8, 1);
        ctx.Push(2);

        await (await Instruction(fp, 'C'))(ctx);

        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Position).IsEqualTo((7, 8, 1));
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.PopVector()).IsEqualTo((0, 1, 0));
        await Assert.That(ctx.PopVector()).IsEqualTo((4, 1, 0));
        await Assert.That(ctx.StackDepth).IsEqualTo(0);
    }

    [Test]
    public async Task Call_WithoutPositionCapability_RestoresWholeStackAndReflects()
    {
        var fp = new SubroutineFingerprint();
        var ctx = new StackOnlyContext();
        ctx.Push(10);
        ctx.Push(1);
        ctx.Push(2);
        ctx.Push(3);
        ctx.Push(0);

        await (await Instruction(fp, 'C'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Pop()).IsEqualTo(3);
        await Assert.That(ctx.Pop()).IsEqualTo(2);
        await Assert.That(ctx.Pop()).IsEqualTo(1);
        await Assert.That(ctx.Pop()).IsEqualTo(10);
        await Assert.That(ctx.StackDepth).IsEqualTo(0);
    }

    [Test]
    public async Task Jump_WithoutPositionCapability_RestoresVectorAndReflects()
    {
        var fp = new SubroutineFingerprint();
        var ctx = new VectorOnlyContext();
        ctx.Push(9);
        ctx.PushVector(1, 2, 3);

        await (await Instruction(fp, 'J'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.PopVector()).IsEqualTo((1, 2, 3));
        await Assert.That(ctx.Pop()).IsEqualTo(9);
        await Assert.That(ctx.StackDepth).IsEqualTo(0);
    }

    [Test]
    public async Task Return_WithoutPositionCapability_RestoresOperandsAndReflects()
    {
        var fp = new SubroutineFingerprint();
        var ctx = new VectorOnlyContext();
        ctx.Push(9);
        ctx.PushVector(4, 1, 0);
        ctx.PushVector(0, 1, 0);
        ctx.Push(10);
        ctx.Push(20);
        ctx.Push(2);

        await (await Instruction(fp, 'R'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.Pop()).IsEqualTo(2);
        await Assert.That(ctx.Pop()).IsEqualTo(20);
        await Assert.That(ctx.Pop()).IsEqualTo(10);
        await Assert.That(ctx.PopVector()).IsEqualTo((0, 1, 0));
        await Assert.That(ctx.PopVector()).IsEqualTo((4, 1, 0));
        await Assert.That(ctx.Pop()).IsEqualTo(9);
        await Assert.That(ctx.StackDepth).IsEqualTo(0);
    }

    [Test]
    public async Task Descriptors_DeclareOperandsAndEffects()
    {
        var fp = new SubroutineFingerprint();
        (char Letter, string Operands, FingerprintEffects Effects)[] expected =
        [
            ('A', "", FingerprintEffects.Mode | FingerprintEffects.MayReflect),
            ('C', "WholeStack", FingerprintEffects.IpControl | FingerprintEffects.MayReflect),
            ('J', "Vector", FingerprintEffects.IpControl | FingerprintEffects.MayReflect),
            ('O', "", FingerprintEffects.Mode | FingerprintEffects.MayReflect),
            ('R', "CountedCells,Vector,Vector", FingerprintEffects.IpControl | FingerprintEffects.MayReflect),
        ];

        await Assert.That(fp.Instructions.Count).IsEqualTo(expected.Length);
        foreach (var (letter, operands, effects) in expected)
        {
            var descriptor = fp.Instructions[letter].Descriptor;
            await Assert.That(descriptor.IsUnknown).IsFalse();
            await Assert.That(string.Join(",", descriptor.Operands.Select(static o => o.Kind)))
                .IsEqualTo(operands);
            await Assert.That(descriptor.Effects).IsEqualTo(effects);
        }
    }


    [Test]
    public async Task StateCapture_RoundTripsFlags()
    {
        var fp = new SubroutineFingerprint();
        fp.RestoreState(
            [new FingerprintStateEntry(1, [1]), new FingerprintStateEntry(2, [0])]);
        await Assert.That(fp.TryCaptureState(out var entries)).IsTrue();
        await Assert.That(entries.Count).IsEqualTo(2);
        await Assert.That(entries[0].Values).IsEquivalentTo([1L]);
        await Assert.That(entries[1].Values).IsEquivalentTo([0L]);
    }

    [Test]
    public async Task StateCapture_InvalidEntries_Throw()
    {
        var fp = new SubroutineFingerprint();
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => Task.Run(() => fp.RestoreState(null!)));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(-1, [1])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(1, [])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(1, [2])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [new FingerprintStateEntry(1, [1]), new FingerprintStateEntry(1, [0])])));
    }

}
