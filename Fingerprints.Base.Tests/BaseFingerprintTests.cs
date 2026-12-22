using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;
namespace Esolang.Funge.Fingerprints.Base;

sealed class TestContext : IFungeExecutionContext, IFungeInputContext, IFungeOutputContext
{
    readonly Stack<int> _stack = new();
    readonly Queue<string?> _input = new();
    readonly System.Text.StringBuilder _output = new();

    public bool Reflected { get; set; }

    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;

    public void EnqueueInput(string? value) => _input.Enqueue(value);
    public Task<char> ReadCharAsync() => throw new NotImplementedException();
    public Task<int> ReadIntAsync() => throw new NotImplementedException();
    public async Task<string?> ReadLineAsync()
    {
        await Task.Yield();
        return _input.Count > 0 ? _input.Dequeue() : null;
    }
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

sealed class CoreOnlyContext : IFungeExecutionContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
}

public class BaseFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(BaseFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        return instr.Handler;
    }

    [Test]
    public async Task Handprint_IsCorrect()
        => await Assert.That(new BaseFingerprint().Handprint).IsEqualTo(0x42415345);

    [Test]
    [Arguments(5, "101")]
    [Arguments(0, "0")]
    public async Task Instruction_B_BinaryOutput(int value, string expected)
    {
        var fp = new BaseFingerprint();
        var ctx = new TestContext();
        ctx.Push(value);

        await (await Instruction(fp, 'B'))(ctx);

        await Assert.That(ctx.Output).IsEqualTo(expected);
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    [Arguments(255, "FF")]
    [Arguments(16, "10")]
    public async Task Instruction_H_HexOutput(int value, string expected)
    {
        var fp = new BaseFingerprint();
        var ctx = new TestContext();
        ctx.Push(value);

        await (await Instruction(fp, 'H'))(ctx);

        await Assert.That(ctx.Output).IsEqualTo(expected);
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    [Arguments(8, "10")]
    [Arguments(9, "11")]
    public async Task Instruction_O_OctalOutput(int value, string expected)
    {
        var fp = new BaseFingerprint();
        var ctx = new TestContext();
        ctx.Push(value);

        await (await Instruction(fp, 'O'))(ctx);

        await Assert.That(ctx.Output).IsEqualTo(expected);
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    [Arguments("101", 2, 5)]
    [Arguments("42", 10, 42)]
    public async Task Instruction_I_ReadsInputInSpecifiedBase(string input, int baseVal, int expected)
    {
        var fp = new BaseFingerprint();
        var ctx = new TestContext();
        ctx.EnqueueInput(input);
        ctx.Push(baseVal);

        await (await Instruction(fp, 'I'))(ctx);

        await Assert.That(ctx.Pop()).IsEqualTo(expected);
        await Assert.That(ctx.Output).IsEqualTo(string.Empty);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_I_ReflectsOnEof()
    {
        var fp = new BaseFingerprint();
        var ctx = new TestContext();
        ctx.Push(2);

        await (await Instruction(fp, 'I'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    [Arguments(5, 2, "101")]
    [Arguments(255, 16, "FF")]
    public async Task Instruction_N_OutputInBase(int number, int baseVal, string expected)
    {
        var fp = new BaseFingerprint();
        var ctx = new TestContext();
        ctx.Push(number);
        ctx.Push(baseVal);

        await (await Instruction(fp, 'N'))(ctx);

        await Assert.That(ctx.Output).IsEqualTo(expected);
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task MissingCapabilities_AllInstructionsReflect()
    {
        var fp = new BaseFingerprint();
        foreach (var ch in new[] { 'B', 'H', 'I', 'N', 'O' })
        {
            var ctx = new CoreOnlyContext();
            await (await Instruction(fp, ch))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
        }
    }

    [Test]
    public async Task MissingCapabilities_PushOperandsBackAndReflect()
    {
        var fp = new BaseFingerprint();
        foreach (var ch in new[] { 'B', 'H', 'I', 'O' })
        {
            var ctx = new CoreOnlyContext();
            ctx.Push(42);
            await (await Instruction(fp, ch))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
            await Assert.That(ctx.Pop()).IsEqualTo(42);
        }

        var n = new CoreOnlyContext();
        n.Push(255);
        n.Push(16);
        await (await Instruction(fp, 'N'))(n);
        await Assert.That(n.Reflected).IsTrue();
        await Assert.That(n.Pop()).IsEqualTo(16);
        await Assert.That(n.Pop()).IsEqualTo(255);
    }

    [Test]
    public async Task Descriptors_DeclareOperandsAndEffects()
    {
        var fp = new BaseFingerprint();
        await Assert.That(fp.Instructions.Count).IsEqualTo(5);
        foreach (var definition in fp.Instructions.Values)
            await Assert.That(definition.Descriptor.IsUnknown).IsFalse();
        var input = fp.Instructions['I'].Descriptor;
        await Assert.That(input.Operands.Count).IsEqualTo(1);
        await Assert.That(input.Operands[0]).IsEqualTo(FingerprintOperand.Cell);
        await Assert.That(input.Effects)
            .IsEqualTo(FingerprintEffects.InputLine | FingerprintEffects.MayReflect);
        await Assert.That(input.MayWaitForInput).IsTrue();
        await Assert.That(fp.Instructions['N'].Descriptor.Operands.Count).IsEqualTo(2);
    }

    [Test]
    [Arguments("zz", 2)]
    [Arguments("2", 2)]
    [Arguments("ZZZZZZZ", 36)]
    [Arguments("", 36)]
    [Arguments("-", 36)]
    [Arguments("1.5", 36)]
    [Arguments("8", 7)]
    [Arguments("ZIK0ZK", 36)]
    [Arguments("-ZIK0ZL", 36)]
    [Arguments("+", 36)]
    [Arguments("   ", 36)]
    [Arguments("ZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZ", 36)]
    public async Task Instruction_I_InvalidInput_PushesZero(string input, int baseVal)
    {
        var fp = new BaseFingerprint();
        var ctx = new TestContext();
        ctx.EnqueueInput(input);
        ctx.Push(baseVal);

        await (await Instruction(fp, 'I'))(ctx);

        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Reflected).IsFalse();
    }


    [Test]
    [Arguments(5, 3, "12")]
    [Arguments(35, 36, "Z")]
    [Arguments(-35, 36, "-Z")]
    [Arguments(255, 10, "255")]
    [Arguments(0, 36, "0")]
    [Arguments(int.MinValue, 36, "-ZIK0ZK")]
    [Arguments(int.MaxValue, 36, "ZIK0ZJ")]
    // Bases 2/8/16 keep the established two's-complement form.
    [Arguments(-1, 16, "FFFFFFFF")]
    public async Task Instruction_N_OutputInAnyBaseFrom2To36(
        int number, int baseVal, string expected)
    {
        var fp = new BaseFingerprint();
        var ctx = new TestContext();
        ctx.Push(number);
        ctx.Push(baseVal);

        await (await Instruction(fp, 'N'))(ctx);

        await Assert.That(ctx.Output).IsEqualTo(expected);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    [Arguments(37)]
    [Arguments(1)]
    [Arguments(0)]
    [Arguments(-2)]
    public async Task Instruction_N_InvalidBase_ReflectsWithoutOutput(int baseVal)
    {
        var fp = new BaseFingerprint();
        var ctx = new TestContext();
        ctx.Push(42);
        ctx.Push(5);
        ctx.Push(baseVal);

        await (await Instruction(fp, 'N'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.Output).IsEqualTo(string.Empty);
        // Both operands are consumed; the sentinel stays on top.
        await Assert.That(ctx.Pop()).IsEqualTo(42);
    }

    [Test]
    [Arguments("10", 3, 3)]
    [Arguments("Z", 36, 35)]
    [Arguments("z", 36, 35)]
    [Arguments("-Z", 36, -35)]
    [Arguments("+Z", 36, 35)]
    [Arguments("1aZ", 36, 1691)]
    [Arguments("  -z  ", 36, -35)]
    [Arguments("-ZIK0ZK", 36, int.MinValue)]
    [Arguments("ZIK0ZJ", 36, int.MaxValue)]
    public async Task Instruction_I_ReadsAnyBaseFrom2To36(
        string input, int baseVal, int expected)
    {
        var fp = new BaseFingerprint();
        var ctx = new TestContext();
        ctx.EnqueueInput(input);
        ctx.Push(baseVal);

        await (await Instruction(fp, 'I'))(ctx);

        await Assert.That(ctx.Pop()).IsEqualTo(expected);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    [Arguments(37)]
    [Arguments(1)]
    [Arguments(0)]
    [Arguments(-2)]
    public async Task Instruction_I_InvalidBase_ReflectsWithoutReading(int baseVal)
    {
        var fp = new BaseFingerprint();
        var ctx = new TestContext();
        ctx.EnqueueInput("10");
        ctx.Push(42);
        ctx.Push(baseVal);

        await (await Instruction(fp, 'I'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
        // The base operand is consumed, nothing is pushed, and the
        // input line is not consumed: a following valid read sees it.
        await Assert.That(ctx.Pop()).IsEqualTo(42);
        ctx.Push(10);
        await (await Instruction(fp, 'I'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(10);
    }
}
