using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;
namespace Esolang.Funge.Fingerprints.Refc;

sealed class TestContext : IFungeExecutionContext, IFungeVectorContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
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

sealed class NoVectorContext : IFungeExecutionContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
}

public class ReferencedCellsFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(ReferencedCellsFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        return instr.Handler;
    }

    [Test]
    public async Task Handprint_IsCorrect()
        => await Assert.That(new ReferencedCellsFingerprint().Handprint).IsEqualTo(0x52454643);

    [Test]
    public async Task Instruction_R_D_RoundTrip()
    {
        var fp = new ReferencedCellsFingerprint();
        var ctx = new TestContext();

        // Push vector (x=1, y=2, z=3)
        ctx.Push(1); ctx.Push(2); ctx.Push(3);
        await (await Instruction(fp, 'R'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        var refId = ctx.Pop();

        // Dereference
        ctx.Push(refId);
        await (await Instruction(fp, 'D'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();

        var z = ctx.Pop();
        var y = ctx.Pop();
        var x = ctx.Pop();
        await Assert.That(x).IsEqualTo(1);
        await Assert.That(y).IsEqualTo(2);
        await Assert.That(z).IsEqualTo(3);
    }

    [Test]
    public async Task Instruction_D_InvalidRef_Reflects()
    {
        var fp = new ReferencedCellsFingerprint();
        var ctx = new TestContext();
        ctx.Push(999);
        await (await Instruction(fp, 'D'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_R_NoVector_Reflects()
    {
        var fp = new ReferencedCellsFingerprint();
        var ctx = new NoVectorContext();
        await (await Instruction(fp, 'R'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_R_AutoIncrementsRef()
    {
        var fp = new ReferencedCellsFingerprint();
        var ctx = new TestContext();

        ctx.Push(1); ctx.Push(0); ctx.Push(0);
        await (await Instruction(fp, 'R'))(ctx);
        var ref1 = ctx.Pop();

        ctx.Push(2); ctx.Push(0); ctx.Push(0);
        await (await Instruction(fp, 'R'))(ctx);
        var ref2 = ctx.Pop();

        await Assert.That(ref2).IsNotEqualTo(ref1);
    }

    [Test]
    public async Task Instruction_D_NoVector_Reflects()
    {
        var fp = new ReferencedCellsFingerprint();
        var ctx = new NoVectorContext();
        ctx.Push(0);

        await (await Instruction(fp, 'D'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }


    static async Task AssertDescriptor(
        IFingerprint fingerprint,
        char letter,
        FingerprintEffects effects,
        params FingerprintOperandKind[] operands)
    {
        var descriptor = fingerprint.Instructions[letter].Descriptor;
        await Assert.That(descriptor.IsUnknown).IsFalse();
        await Assert.That(descriptor.Effects).IsEqualTo(effects);
        await Assert.That(string.Join(",", descriptor.Operands.Select(static o => o.Kind)))
            .IsEqualTo(string.Join(",", operands));
    }

    [Test]
    public async Task Descriptors_DeclareOperandsAndEffects()
    {
        var fp = new ReferencedCellsFingerprint();
        await Assert.That(fp.Instructions.Count).IsEqualTo(2);
        await AssertDescriptor(fp, 'R', FingerprintEffects.MayReflect, FingerprintOperandKind.Vector);
        await AssertDescriptor(fp, 'D', FingerprintEffects.MayReflect, FingerprintOperandKind.Cell);
    }

    [Test]
    public async Task Instruction_D_NoVector_LeavesStackUntouched()
    {
        var fp = new ReferencedCellsFingerprint();
        var ctx = new NoVectorContext();
        ctx.Push(7);
        ctx.Push(42);
        await (await Instruction(fp, 'D'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.Pop()).IsEqualTo(42);
        await Assert.That(ctx.Pop()).IsEqualTo(7);
    }

    [Test]
    public async Task Instruction_R_NoVector_LeavesStackUntouched()
    {
        var fp = new ReferencedCellsFingerprint();
        var ctx = new NoVectorContext();
        ctx.Push(1); ctx.Push(2); ctx.Push(3);
        await (await Instruction(fp, 'R'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.Pop()).IsEqualTo(3);
        await Assert.That(ctx.Pop()).IsEqualTo(2);
        await Assert.That(ctx.Pop()).IsEqualTo(1);
    }

    [Test]
    public async Task StateCapture_RoundTripsTableAndNextRef()
    {
        var fp = new ReferencedCellsFingerprint();
        fp.RestoreState(
        [
            new FingerprintStateEntry(-1, [2]),
            new FingerprintStateEntry(0, [1, 2, 3]),
            new FingerprintStateEntry(1, [4, 5, 6]),
        ]);
        await Assert.That(fp.TryCaptureState(out var entries)).IsTrue();
        await Assert.That(entries.Count).IsEqualTo(3);
        await Assert.That(entries[0].Key).IsEqualTo(-1);
        await Assert.That(entries[0].Values).IsEquivalentTo([2L]);
        await Assert.That(entries[2].Values).IsEquivalentTo([4L, 5, 6]);

        // The next remembered reference does not collide.
        var ctx = new TestContext();
        ctx.PushVector(7, 8, 9);
        await (await Instruction(fp, 'R'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(2);
    }

    [Test]
    public async Task StateCapture_InvalidEntries_Throw()
    {
        var fp = new ReferencedCellsFingerprint();
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => Task.Run(() => fp.RestoreState(null!)));
        // Missing next-ref entry.
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(0, [1, 2, 3])])));
        // Duplicate next-ref entry.
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [new FingerprintStateEntry(-1, [0]), new FingerprintStateEntry(-1, [0])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(-1, [-1])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [new FingerprintStateEntry(-1, [1]), new FingerprintStateEntry(0, [1, 2])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [new FingerprintStateEntry(-1, [2]),
                 new FingerprintStateEntry(0, [1, 2, 3]),
                 new FingerprintStateEntry(0, [1, 2, 3])])));
        // Reference ID at or past the next-ref counter.
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [new FingerprintStateEntry(-1, [1]),
                 new FingerprintStateEntry(1, [1, 2, 3])])));
    }

}
