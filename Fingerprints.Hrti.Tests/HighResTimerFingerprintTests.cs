using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;
namespace Esolang.Funge.Fingerprints.Hrti;

sealed class TestContext : IFungeExecutionContext, IFungeInstructionPointerContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public int InstructionPointerId { get; set; } = 1;
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
}

sealed class NoIpContext : IFungeExecutionContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
}

public class HighResTimerFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(HighResTimerFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        return instr.Handler;
    }

    [Test]
    public async Task Handprint_IsCorrect()
        => await Assert.That(new HighResTimerFingerprint().Handprint).IsEqualTo(0x48525449);

    [Test]
    public async Task Instruction_G_PushesGranularity()
    {
        var fp = new HighResTimerFingerprint();
        var ctx = new TestContext();
        await (await Instruction(fp, 'G'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Pop()).IsGreaterThanOrEqualTo(0);
    }

    [Test]
    public async Task Instruction_M_T_MeasuresElapsed()
    {
        var fp = new HighResTimerFingerprint();
        var ctx = new TestContext();
        await (await Instruction(fp, 'M'))(ctx);

        Thread.Sleep(5);
        await (await Instruction(fp, 'T'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Pop()).IsGreaterThanOrEqualTo(0);
    }

    [Test]
    public async Task Instruction_T_NoMark_Reflects()
    {
        var fp = new HighResTimerFingerprint();
        var ctx = new TestContext();
        await (await Instruction(fp, 'T'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_E_ErasesMarkSoT_Reflects()
    {
        var fp = new HighResTimerFingerprint();
        var ctx = new TestContext();
        await (await Instruction(fp, 'M'))(ctx);
        await (await Instruction(fp, 'E'))(ctx);
        var ctx2 = new TestContext();
        await (await Instruction(fp, 'T'))(ctx2);
        await Assert.That(ctx2.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_S_PushesSecondMicroseconds()
    {
        var fp = new HighResTimerFingerprint();
        var ctx = new TestContext();
        await (await Instruction(fp, 'S'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        var val = ctx.Pop();
        await Assert.That(val).IsGreaterThanOrEqualTo(0);
        await Assert.That(val).IsLessThan(1_000_000);
    }

    [Test]
    public async Task Instruction_M_NoIpContext_Reflects()
    {
        var fp = new HighResTimerFingerprint();
        var ctx = new NoIpContext();
        await (await Instruction(fp, 'M'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task OnCloned_CopiesMarkToChild()
    {
        var fp = new HighResTimerFingerprint();
        var parentCtx = new TestContext { InstructionPointerId = 1 };
        await (await Instruction(fp, 'M'))(parentCtx);

        fp.OnInstructionPointerCloned(1, 2);

        var childCtx = new TestContext { InstructionPointerId = 2 };

        Thread.Sleep(1);
        await (await Instruction(fp, 'T'))(childCtx);
        await Assert.That(childCtx.Reflected).IsFalse();
        await Assert.That(childCtx.Pop()).IsGreaterThanOrEqualTo(0);
    }

    [Test]
    public async Task OnTerminated_RemovesMark()
    {
        var fp = new HighResTimerFingerprint();
        var ctx = new TestContext { InstructionPointerId = 5 };
        await (await Instruction(fp, 'M'))(ctx);
        fp.OnInstructionPointerTerminated(5);

        var ctx2 = new TestContext { InstructionPointerId = 5 };
        await (await Instruction(fp, 'T'))(ctx2);
        await Assert.That(ctx2.Reflected).IsTrue();
    }

    [Test]
    [Arguments('E')]
    [Arguments('T')]
    public async Task NoIpContext_Reflects(char instruction)
    {
        var fp = new HighResTimerFingerprint();
        var ctx = new NoIpContext();

        await (await Instruction(fp, instruction))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }


    [Test]
    public async Task Descriptors_DeclareClockEffects()
    {
        var fp = new HighResTimerFingerprint();
        await Assert.That(fp.Instructions.Count).IsEqualTo(5);
        foreach (var definition in fp.Instructions.Values)
            await Assert.That(definition.Descriptor.Operands).IsEmpty();
        await Assert.That(fp.Instructions['G'].Descriptor.Effects).IsEqualTo(FingerprintEffects.Clock);
        await Assert.That(fp.Instructions['S'].Descriptor.Effects).IsEqualTo(FingerprintEffects.Clock);
        await Assert.That(fp.Instructions['M'].Descriptor.Effects)
            .IsEqualTo(FingerprintEffects.Clock | FingerprintEffects.MayReflect);
        await Assert.That(fp.Instructions['T'].Descriptor.Effects)
            .IsEqualTo(FingerprintEffects.Clock | FingerprintEffects.MayReflect);
    }


    [Test]
    public async Task StateCapture_Restore_ReanchorsMarkAsElapsed()
    {
        var fp = new HighResTimerFingerprint();
        fp.RestoreState([new FingerprintStateEntry(1, [5000])]);
        await Assert.That(fp.TryCaptureState(out var entries)).IsTrue();
        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That(entries[0].Key).IsEqualTo(1);
        // Elapsed microseconds since the mark, at least the restored 5ms.
        await Assert.That(entries[0].Values[0]).IsGreaterThanOrEqualTo(5000);

        var ctx = new TestContext();
        await (await Instruction(fp, 'T'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Pop()).IsGreaterThanOrEqualTo(5000);
    }

    [Test]
    public async Task StateCapture_InvalidEntries_Throw()
    {
        var fp = new HighResTimerFingerprint();
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => Task.Run(() => fp.RestoreState(null!)));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(-1, [0])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(1, [])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(1, [-1])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [new FingerprintStateEntry(1, [0]), new FingerprintStateEntry(1, [0])])));
        // Elapsed past the accepted cap (overflow guard).
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [new FingerprintStateEntry(1, [long.MaxValue])])));
        // Hours of elapsed time round-trip without overflow.
        fp.RestoreState([new FingerprintStateEntry(2, [9_300_000_000L])]);
        await Assert.That(fp.TryCaptureState(out var entries)).IsTrue();
        await Assert.That(entries[0].Values[0])
            .IsGreaterThanOrEqualTo(9_300_000_000L);
    }

}
