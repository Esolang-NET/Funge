using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Fingerprints.Fing;

sealed class TestContext : IFungeExecutionContext, IFungeSemanticsContext
{
    readonly Stack<int> _stack = new();
    readonly Dictionary<char, Stack<FingerprintInstruction>> _semantics = [];

    public bool Reflected { get; set; }

    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;

    public void PushSemantic(char letter, FingerprintInstruction instruction)
    {
        if (!_semantics.TryGetValue(letter, out var stack))
            _semantics[letter] = stack = new Stack<FingerprintInstruction>();
        stack.Push(instruction);
    }

    public FingerprintInstruction? PopSemantic(char letter)
        => _semantics.TryGetValue(letter, out var stack) && stack.Count > 0 ? stack.Pop() : null;

    public FingerprintInstruction? PeekSemantic(char letter)
        => _semantics.TryGetValue(letter, out var stack) && stack.Count > 0 ? stack.Peek() : null;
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

public class FingerprintSemanticsFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(FingerprintSemanticsFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        Assert.NotNull(instr);
        return instr;
    }

    [Test]
    public async Task Handprint_IsFingMagic()
        => await Assert.That(new FingerprintSemanticsFingerprint().Handprint).IsEqualTo(0x46494E47);

    [Test]
    public async Task Swap_ExchangesSemantics_WithBothIndexAndAsciiSpecifiers()
    {
        var fp = new FingerprintSemanticsFingerprint();
        var swap = await Instruction(fp, 'X');
        var ctx = new TestContext();

        static ValueTask Push1(IFungeExecutionContext c) { c.Push(1); return default; }
        static ValueTask Push2(IFungeExecutionContext c) { c.Push(2); return default; }
        ctx.PushSemantic('A', Push1);
        ctx.PushSemantic('B', Push2);

        // Swap 'A' (0) and 'B' ('B')
        ctx.Push('B');
        ctx.Push(0);
        await swap(ctx);

        await Assert.That(ctx.Reflected).IsFalse();
        await ctx.PeekSemantic('A')!(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(2);
        await ctx.PeekSemantic('B')!(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(1);
    }

    [Test]
    public async Task Swap_WithEmptyStack_PushesReflectingSemantic()
    {
        var fp = new FingerprintSemanticsFingerprint();
        var swap = await Instruction(fp, 'X');
        var ctx = new TestContext();

        static ValueTask Push42(IFungeExecutionContext c) { c.Push(42); return default; }
        ctx.PushSemantic('A', Push42);

        ctx.Push('C');
        ctx.Push('A');
        await swap(ctx);

        await Assert.That(ctx.Reflected).IsFalse();
        await ctx.PeekSemantic('C')!(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(42);

        await ctx.PeekSemantic('A')!(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Drop_PopsTopSemantic()
    {
        var fp = new FingerprintSemanticsFingerprint();
        var drop = await Instruction(fp, 'Y');
        var ctx = new TestContext();

        static ValueTask Push1(IFungeExecutionContext c) { c.Push(1); return default; }
        static ValueTask Push2(IFungeExecutionContext c) { c.Push(2); return default; }
        ctx.PushSemantic('A', Push1);
        ctx.PushSemantic('A', Push2);

        ctx.Push('A');
        await drop(ctx);

        await Assert.That(ctx.Reflected).IsFalse();
        await ctx.PeekSemantic('A')!(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(1);
    }

    [Test]
    public async Task Copy_PushesSourceSemanticOntoDestination()
    {
        var fp = new FingerprintSemanticsFingerprint();
        var copy = await Instruction(fp, 'Z');
        var ctx = new TestContext();

        static ValueTask Push99(IFungeExecutionContext c) { c.Push(99); return default; }
        ctx.PushSemantic('A', Push99);

        // Stack: src dst Z
        ctx.Push('A');
        ctx.Push('D');
        await copy(ctx);

        await Assert.That(ctx.Reflected).IsFalse();
        await ctx.PeekSemantic('D')!(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(99);
        await ctx.PeekSemantic('A')!(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(99);
    }

    [Test]
    public async Task InvalidSpecifier_OrMissingCapability_Reflects()
    {
        var fp = new FingerprintSemanticsFingerprint();
        var drop = await Instruction(fp, 'Y');

        var ctx = new TestContext();
        ctx.Push(999);
        await drop(ctx);
        await Assert.That(ctx.Reflected).IsTrue();

        foreach (var ch in new[] { 'X', 'Y', 'Z' })
        {
            var instr = await Instruction(fp, ch);
            var core = new CoreOnlyContext();
            await instr(core);
            await Assert.That(core.Reflected).IsTrue();
        }
    }

    [Test]
    [Arguments('X')]
    [Arguments('Z')]
    public async Task InvalidSpecifier_ReflectsForSwapAndCopy(char instruction)
    {
        var fp = new FingerprintSemanticsFingerprint();
        var ctx = new TestContext();
        ctx.Push('A');
        ctx.Push(999);

        await (await Instruction(fp, instruction))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

}
