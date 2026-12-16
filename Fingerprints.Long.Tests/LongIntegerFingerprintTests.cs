using System.Globalization;
using System.Text;
using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Fingerprints.Long;

sealed class TestContext : IFungeExecutionContext, IFungeOutputContext
{
    readonly Stack<int> _stack = new();
    readonly StringBuilder _output = new();

    public bool Reflected { get; private set; }

    public void Push(int value) => _stack.Push(value);

    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;

    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;

    public void Reflect() => Reflected = true;

    public async Task WriteStringAsync(string value)
    {
        await Task.Yield();
        _output.Append(value);
    }
    public Task WriteLineAsync(string value) => throw new NotImplementedException();
    public Task WriteCharAsync(char value) => throw new NotImplementedException();
    public Task WriteIntAsync(int value) => throw new NotImplementedException();

    public string Output => _output.ToString();
}

sealed class BasicContext : IFungeExecutionContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; private set; }
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
}

public class LongIntegerFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(LongIntegerFingerprint fingerprint, char instruction)
    {
        await Assert.That(fingerprint.Instructions.TryGetValue(instruction, out var handler)).IsTrue();
        return handler.Handler;
    }

    static void PushLong(TestContext context, long value)
    {
        context.Push(unchecked((int)(value >> 32)));
        context.Push(unchecked((int)value));
    }

    static long PopLong(TestContext context)
    {
        var low = unchecked((uint)context.Pop());
        var high = context.Pop();
        return ((long)high << 32) | low;
    }

    static void Push0gnirts(TestContext context, string value)
    {
        context.Push(0);
        foreach (var ch in value)
            context.Push(ch);
    }

    [Test]
    public async Task Handprint_IsCorrect()
        => await Assert.That(new LongIntegerFingerprint().Handprint).IsEqualTo(0x4C4F4E47);

    [Test]
    public async Task A_AddsLongIntegers()
    {
        var fingerprint = new LongIntegerFingerprint();
        var context = new TestContext();
        PushLong(context, 3_000_000_000L);
        PushLong(context, 2_000_000_000L);

        await (await Instruction(fingerprint, 'A'))(context);

        await Assert.That(PopLong(context)).IsEqualTo(5_000_000_000L);
        await Assert.That(context.Reflected).IsFalse();
    }

    [Test]
    public async Task B_ReturnsAbsoluteValue()
    {
        var fingerprint = new LongIntegerFingerprint();
        var context = new TestContext();
        PushLong(context, -5_000_000_000L);

        await (await Instruction(fingerprint, 'B'))(context);

        await Assert.That(PopLong(context)).IsEqualTo(5_000_000_000L);
    }

    [Test]
    public async Task D_DividesLongIntegers()
    {
        var fingerprint = new LongIntegerFingerprint();
        var context = new TestContext();
        PushLong(context, 8_000_000_000L);
        PushLong(context, 2_000_000_000L);

        await (await Instruction(fingerprint, 'D'))(context);

        await Assert.That(PopLong(context)).IsEqualTo(4L);
    }

    [Test]
    public async Task D_ReturnsZeroOnDivisionByZero()
    {
        var fingerprint = new LongIntegerFingerprint();
        var context = new TestContext();
        PushLong(context, 8_000_000_000L);
        PushLong(context, 0);

        await (await Instruction(fingerprint, 'D'))(context);

        await Assert.That(PopLong(context)).IsEqualTo(0L);
    }

    [Test]
    public async Task E_SignExtendsSingleCell()
    {
        var fingerprint = new LongIntegerFingerprint();
        var context = new TestContext();
        context.Push(-42);

        await (await Instruction(fingerprint, 'E'))(context);

        await Assert.That(PopLong(context)).IsEqualTo(-42L);
    }

    [Test]
    [Arguments('L', 1L, 2, 4L)]
    [Arguments('L', 8L, -1, 4L)]
    [Arguments('R', 8L, 1, 4L)]
    [Arguments('R', 1L, -2, 4L)]
    public async Task ShiftInstructions_HandlePositiveAndNegativeCounts(char instruction, long value, int count, long expected)
    {
        var fingerprint = new LongIntegerFingerprint();
        var context = new TestContext();
        PushLong(context, value);
        context.Push(count);

        await (await Instruction(fingerprint, instruction))(context);

        await Assert.That(PopLong(context)).IsEqualTo(expected);
    }

    [Test]
    public async Task M_MultipliesLongIntegers()
    {
        var fingerprint = new LongIntegerFingerprint();
        var context = new TestContext();
        PushLong(context, 3_000_000L);
        PushLong(context, 2_000_000L);

        await (await Instruction(fingerprint, 'M'))(context);

        await Assert.That(PopLong(context)).IsEqualTo(6_000_000_000_000L);
    }

    [Test]
    public async Task N_NegatesLongInteger()
    {
        var fingerprint = new LongIntegerFingerprint();
        var context = new TestContext();
        PushLong(context, 5_000_000_000L);

        await (await Instruction(fingerprint, 'N'))(context);

        await Assert.That(PopLong(context)).IsEqualTo(-5_000_000_000L);
    }

    [Test]
    public async Task O_ComputesModulo()
    {
        var fingerprint = new LongIntegerFingerprint();
        var context = new TestContext();
        PushLong(context, 9L);
        PushLong(context, 4L);

        await (await Instruction(fingerprint, 'O'))(context);

        await Assert.That(PopLong(context)).IsEqualTo(1L);
    }

    [Test]
    public async Task O_ReturnsZeroOnDivisionByZero()
    {
        var fingerprint = new LongIntegerFingerprint();
        var context = new TestContext();
        PushLong(context, 9L);
        PushLong(context, 0L);

        await (await Instruction(fingerprint, 'O'))(context);

        await Assert.That(PopLong(context)).IsEqualTo(0L);
    }

    [Test]
    public async Task P_PrintsLongInteger()
    {
        var fingerprint = new LongIntegerFingerprint();
        var context = new TestContext();
        PushLong(context, -5_000_000_000L);

        await (await Instruction(fingerprint, 'P'))(context);

        await Assert.That(context.Output).IsEqualTo((-5_000_000_000L).ToString(CultureInfo.InvariantCulture) + " ");
    }

    [Test]
    public async Task S_SubtractsLongIntegers()
    {
        var fingerprint = new LongIntegerFingerprint();
        var context = new TestContext();
        PushLong(context, 9L);
        PushLong(context, 4L);

        await (await Instruction(fingerprint, 'S'))(context);

        await Assert.That(PopLong(context)).IsEqualTo(5L);
    }

    [Test]
    public async Task Z_ParsesLongInteger()
    {
        var fingerprint = new LongIntegerFingerprint();
        var context = new TestContext();
        Push0gnirts(context, "-5000000000");

        await (await Instruction(fingerprint, 'Z'))(context);

        await Assert.That(PopLong(context)).IsEqualTo(-5_000_000_000L);
        await Assert.That(context.Reflected).IsFalse();
    }

    [Test]
    public async Task Z_ReflectsOnInvalidInput()
    {
        var fingerprint = new LongIntegerFingerprint();
        var context = new TestContext();
        Push0gnirts(context, "12x");

        await (await Instruction(fingerprint, 'Z'))(context);

        await Assert.That(context.Reflected).IsTrue();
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
        var fp = new LongIntegerFingerprint();
        await Assert.That(fp.Instructions.Count).IsEqualTo(12);
        foreach (var letter in "ADMSO")
            await AssertDescriptor(fp, letter, FingerprintEffects.None,
                FingerprintOperandKind.Cell, FingerprintOperandKind.Cell,
                FingerprintOperandKind.Cell, FingerprintOperandKind.Cell);
        foreach (var letter in "BN")
            await AssertDescriptor(fp, letter, FingerprintEffects.None,
                FingerprintOperandKind.Cell, FingerprintOperandKind.Cell);
        await AssertDescriptor(fp, 'E', FingerprintEffects.None, FingerprintOperandKind.Cell);
        foreach (var letter in "LR")
            await AssertDescriptor(fp, letter, FingerprintEffects.None,
                FingerprintOperandKind.Cell, FingerprintOperandKind.Cell, FingerprintOperandKind.Cell);
        await AssertDescriptor(fp, 'P',
            FingerprintEffects.Output | FingerprintEffects.MayReflect,
            FingerprintOperandKind.Cell, FingerprintOperandKind.Cell);
        await AssertDescriptor(fp, 'Z', FingerprintEffects.MayReflect, FingerprintOperandKind.String0);
    }

    [Test]
    public async Task P_ReflectsAndLeavesStackUntouchedWithoutOutput()
    {
        var fp = new LongIntegerFingerprint();
        var ctx = new BasicContext();
        ctx.Push(7);
        ctx.Push(11); // high
        ctx.Push(13); // low
        await (await Instruction(fp, 'P'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.Pop()).IsEqualTo(13);
        await Assert.That(ctx.Pop()).IsEqualTo(11);
        await Assert.That(ctx.Pop()).IsEqualTo(7);
    }
}
