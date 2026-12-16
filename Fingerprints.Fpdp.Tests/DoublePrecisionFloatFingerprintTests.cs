using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;
namespace Esolang.Funge.Fingerprints.Fpdp;

sealed class TestContext : IFungeExecutionContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
}

sealed class OutputContext : IFungeExecutionContext, IFungeOutputContext
{
    readonly Stack<int> _stack = new();
    readonly System.Text.StringBuilder _output = new();
    public bool Reflected { get; set; }
    public string Output => _output.ToString();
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
}

public class DoublePrecisionFloatFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(DoublePrecisionFloatFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        Assert.NotNull(instr);
        return instr;
    }

    static void PushDouble(TestContext ctx, double value)
    {
        var bits = BitConverter.DoubleToInt64Bits(value);
        ctx.Push(unchecked((int)(bits & 0xFFFFFFFFL)));
        ctx.Push(unchecked((int)(bits >> 32)));
    }

    static double PopDouble(TestContext ctx)
    {
        var upper = ctx.Pop();
        var lower = ctx.Pop();
        var bits = ((long)upper << 32) | unchecked((uint)lower);
        return BitConverter.Int64BitsToDouble(bits);
    }

    [Test]
    public async Task Handprint_IsCorrect()
        => await Assert.That(new DoublePrecisionFloatFingerprint().Handprint).IsEqualTo(0x46504450);

    [Test]
    public async Task Instruction_A_Add()
    {
        var fp = new DoublePrecisionFloatFingerprint();
        var ctx = new TestContext();
        PushDouble(ctx, 1.5); PushDouble(ctx, 2.5);
        await (await Instruction(fp, 'A'))(ctx);
        await Assert.That(PopDouble(ctx)).IsEqualTo(4.0).Within(1e-10);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_M_Multiply()
    {
        var fp = new DoublePrecisionFloatFingerprint();
        var ctx = new TestContext();
        PushDouble(ctx, 3.0); PushDouble(ctx, 4.0);
        await (await Instruction(fp, 'M'))(ctx);
        await Assert.That(PopDouble(ctx)).IsEqualTo(12.0).Within(1e-10);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_F_FromInt()
    {
        var fp = new DoublePrecisionFloatFingerprint();
        var ctx = new TestContext();
        ctx.Push(100);
        await (await Instruction(fp, 'F'))(ctx);
        await Assert.That(PopDouble(ctx)).IsEqualTo(100.0).Within(1e-10);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_Q_Sqrt()
    {
        var fp = new DoublePrecisionFloatFingerprint();
        var ctx = new TestContext();
        PushDouble(ctx, 16.0);
        await (await Instruction(fp, 'Q'))(ctx);
        await Assert.That(PopDouble(ctx)).IsEqualTo(4.0).Within(1e-10);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_Y_Pow()
    {
        var fp = new DoublePrecisionFloatFingerprint();
        var ctx = new TestContext();
        PushDouble(ctx, 2.0); // y (base)
        PushDouble(ctx, 10.0); // x (exponent, on top)
        await (await Instruction(fp, 'Y'))(ctx);
        await Assert.That(PopDouble(ctx)).IsEqualTo(1024.0).Within(1e-6);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    [Arguments('B', 0.0, 0.0)]
    [Arguments('C', 0.0, 1.0)]
    [Arguments('E', 0.0, 0.0)]
    [Arguments('G', 0.0, 0.0)]
    [Arguments('H', 1.0, 0.0)]
    [Arguments('K', 1.0, 0.0)]
    [Arguments('L', 100.0, 2.0)]
    [Arguments('N', 1.5, -1.5)]
    [Arguments('T', 0.0, 0.0)]
    [Arguments('V', -3.0, 3.0)]
    [Arguments('X', 0.0, 1.0)]
    public async Task UnaryInstructions_ProduceExpectedResult(char instruction, double input, double expected)
    {
        var fp = new DoublePrecisionFloatFingerprint();
        var ctx = new TestContext();
        PushDouble(ctx, input);

        await (await Instruction(fp, instruction))(ctx);

        await Assert.That(PopDouble(ctx)).IsEqualTo(expected).Within(1e-10);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    [Arguments('D', 7.0, 2.0, 3.5)]
    [Arguments('S', 7.0, 2.0, 5.0)]
    public async Task BinaryInstructions_ProduceExpectedResult(char instruction, double x, double y, double expected)
    {
        var fp = new DoublePrecisionFloatFingerprint();
        var ctx = new TestContext();
        PushDouble(ctx, x);
        PushDouble(ctx, y);

        await (await Instruction(fp, instruction))(ctx);

        await Assert.That(PopDouble(ctx)).IsEqualTo(expected).Within(1e-10);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_I_Truncate()
    {
        var fp = new DoublePrecisionFloatFingerprint();
        var ctx = new TestContext();
        PushDouble(ctx, -3.9);

        await (await Instruction(fp, 'I'))(ctx);

        await Assert.That(ctx.Pop()).IsEqualTo(-3);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_P_PrintsValue()
    {
        var fp = new DoublePrecisionFloatFingerprint();
        var ctx = new OutputContext();
        var bits = BitConverter.DoubleToInt64Bits(1.5);
        ctx.Push(unchecked((int)(bits & 0xFFFFFFFFL)));
        ctx.Push(unchecked((int)(bits >> 32)));

        await (await Instruction(fp, 'P'))(ctx);

        await Assert.That(ctx.Output).IsEqualTo("1.5");
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_P_NoOutput_Reflects()
    {
        var fp = new DoublePrecisionFloatFingerprint();
        var ctx = new TestContext();
        PushDouble(ctx, 1.5);

        await (await Instruction(fp, 'P'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

}
