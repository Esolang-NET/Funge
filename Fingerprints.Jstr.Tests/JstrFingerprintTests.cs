using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;
namespace Esolang.Funge.Fingerprints.Jstr;

sealed class TestContext : IFungeExecutionContext, IFungeVectorContext, IFungeSpaceContext
{
    readonly Stack<int> _stack = new();
    readonly Dictionary<(int, int, int), int> _space = [];
    public bool Reflected { get; set; }

    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;

    public int Dimensions => 2;
    public int GetCell(int x, int y, int z) => _space.TryGetValue((x, y, z), out var v) ? v : 0;
    public void SetCell(int x, int y, int z, int value) => _space[(x, y, z)] = value;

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

sealed class BasicContext : IFungeExecutionContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
}

sealed class VectorOnlyContext : IFungeExecutionContext, IFungeVectorContext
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

public class JstrFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(JstrFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        return instr.Handler;
    }

    static string Pop0gnirts(TestContext ctx)
    {
        var chars = new List<char>();
        int c;
        while ((c = ctx.Pop()) != 0)
            chars.Insert(0, (char)c);
        return new string([.. chars]);
    }

    [Test]
    public async Task Handprint_IsCorrect()
        => await Assert.That(new JstrFingerprint().Handprint).IsEqualTo(0x4A535452);

    [Test]
    public async Task Instruction_P_G_RoundTrip()
    {
        var fp = new JstrFingerprint();
        var ctx = new TestContext();
        var str = "Hello";

        // Set up for P: push str, then delta (1,0,0), then pos (0,0,0), then n=5
        ctx.Push(0); // 0gnirts terminator
        foreach (var ch in str) ctx.Push(ch); // push chars left-to-right (last pushed = top = last char)
        // delta (1,0,0)
        ctx.Push(1); ctx.Push(0); ctx.Push(0);
        // pos (0,0,0)
        ctx.Push(0); ctx.Push(0); ctx.Push(0);
        ctx.Push(5); // n
        await (await Instruction(fp, 'P'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();

        // Now G: push delta (1,0,0), pos (0,0,0), n=5
        ctx.Push(1); ctx.Push(0); ctx.Push(0);
        ctx.Push(0); ctx.Push(0); ctx.Push(0);
        ctx.Push(5);
        await (await Instruction(fp, 'G'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(Pop0gnirts(ctx)).IsEqualTo("Hello");
    }

    [Test]
    public async Task Instruction_G_NegativeN_Reflects()
    {
        var fp = new JstrFingerprint();
        var ctx = new TestContext();
        ctx.Push(1); ctx.Push(0); ctx.Push(0); // delta
        ctx.Push(0); ctx.Push(0); ctx.Push(0); // pos
        ctx.Push(-1); // n
        await (await Instruction(fp, 'G'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_G_NoContexts_Reflects()
    {
        var fp = new JstrFingerprint();
        var ctx = new BasicContext();
        ctx.Push(0);
        await (await Instruction(fp, 'G'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_P_NegativeN_Reflects()
    {
        var fp = new JstrFingerprint();
        var ctx = new TestContext();
        ctx.Push(0); // string terminator
        ctx.Push(1); ctx.Push(0); ctx.Push(0); // delta
        ctx.Push(0); ctx.Push(0); ctx.Push(0); // pos
        ctx.Push(-1); // n

        await (await Instruction(fp, 'P'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_P_NoContexts_Reflects()
    {
        var fp = new JstrFingerprint();
        var ctx = new BasicContext();
        ctx.Push(0);

        await (await Instruction(fp, 'P'))(ctx);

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
        var fp = new JstrFingerprint();
        await Assert.That(fp.Instructions.Count).IsEqualTo(2);
        await AssertDescriptor(fp, 'G',
            FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect,
            FingerprintOperandKind.Cell, FingerprintOperandKind.Vector, FingerprintOperandKind.Vector);
        await AssertDescriptor(fp, 'P',
            FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
            FingerprintOperandKind.Cell, FingerprintOperandKind.Vector,
            FingerprintOperandKind.Vector, FingerprintOperandKind.String0);
    }

    [Test]
    public async Task Instruction_G_NegativeN_LeavesVectorsOnStack()
    {
        var fp = new JstrFingerprint();
        var ctx = new TestContext();
        ctx.Push(1); ctx.Push(2); ctx.Push(3); // delta
        ctx.Push(4); ctx.Push(5); ctx.Push(6); // pos
        ctx.Push(-1); // n
        await (await Instruction(fp, 'G'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
        // Only n was consumed.
        await Assert.That(ctx.Pop()).IsEqualTo(6);
        await Assert.That(ctx.Pop()).IsEqualTo(5);
        await Assert.That(ctx.Pop()).IsEqualTo(4);
        await Assert.That(ctx.Pop()).IsEqualTo(3);
        await Assert.That(ctx.Pop()).IsEqualTo(2);
        await Assert.That(ctx.Pop()).IsEqualTo(1);
    }

    [Test]
    public async Task Instruction_P_NegativeN_LeavesVectorsAndStringOnStack()
    {
        var fp = new JstrFingerprint();
        var ctx = new TestContext();
        ctx.Push(0); ctx.Push('A'); // 0gnirts "A"
        ctx.Push(1); ctx.Push(0); ctx.Push(0); // delta
        ctx.Push(0); ctx.Push(0); ctx.Push(0); // pos
        ctx.Push(-1); // n
        await (await Instruction(fp, 'P'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Pop()).IsEqualTo(1);
        await Assert.That(ctx.Pop()).IsEqualTo('A');
        await Assert.That(ctx.Pop()).IsEqualTo(0);
    }

    [Test]
    public async Task NoSpaceContext_LeavesStackUntouched()
    {
        var fp = new JstrFingerprint();

        var get = new VectorOnlyContext();
        get.Push(7);
        get.Push(1); get.Push(0); get.Push(0); // delta
        get.Push(0); get.Push(0); get.Push(0); // pos
        get.Push(2); // n
        await (await Instruction(fp, 'G'))(get);
        await Assert.That(get.Reflected).IsTrue();
        await Assert.That(get.Pop()).IsEqualTo(2);
        await Assert.That(get.Pop()).IsEqualTo(0);
        await Assert.That(get.Pop()).IsEqualTo(0);
        await Assert.That(get.Pop()).IsEqualTo(0);
        await Assert.That(get.Pop()).IsEqualTo(0);
        await Assert.That(get.Pop()).IsEqualTo(0);
        await Assert.That(get.Pop()).IsEqualTo(1);
        await Assert.That(get.Pop()).IsEqualTo(7);

        var put = new VectorOnlyContext();
        put.Push(7);
        put.Push(0); put.Push('A'); // 0gnirts "A"
        put.Push(1); put.Push(0); put.Push(0); // delta
        put.Push(0); put.Push(0); put.Push(0); // pos
        put.Push(1); // n
        await (await Instruction(fp, 'P'))(put);
        await Assert.That(put.Reflected).IsTrue();
        await Assert.That(put.Pop()).IsEqualTo(1);
        await Assert.That(put.Pop()).IsEqualTo(0);
        await Assert.That(put.Pop()).IsEqualTo(0);
        await Assert.That(put.Pop()).IsEqualTo(0);
        await Assert.That(put.Pop()).IsEqualTo(0);
        await Assert.That(put.Pop()).IsEqualTo(0);
        await Assert.That(put.Pop()).IsEqualTo(1);
        await Assert.That(put.Pop()).IsEqualTo('A');
        await Assert.That(put.Pop()).IsEqualTo(0);
        await Assert.That(put.Pop()).IsEqualTo(7);
    }

    [Test]
    public async Task Instruction_G_OversizedN_LeavesVectorsOnStack()
    {
        var fp = new JstrFingerprint();
        var ctx = new TestContext();
        ctx.Push(1); ctx.Push(0); ctx.Push(0); // delta
        ctx.Push(0); ctx.Push(0); ctx.Push(0); // pos
        ctx.Push(1_000_001); // n
        await (await Instruction(fp, 'G'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Pop()).IsEqualTo(1);
    }
}
