using System.Text;
using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Fingerprints.Orth;

sealed class TestContext : IFungeExecutionContext, IFungeOutputContext, IFungeSpaceContext, IFungePositionContext
{
    readonly Stack<int> _stack = new();
    readonly Dictionary<(int, int, int), int> _space = [];
    public bool Reflected { get; set; }
    public StringBuilder Output { get; } = new();

    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;

    public int Dimensions { get; set; } = 2;
    public int GetCell(int x, int y, int z) => _space.TryGetValue((x, y, z), out var v) ? v : 0;
    public void SetCell(int x, int y, int z, int value) => _space[(x, y, z)] = value;
    public async Task WriteStringAsync(string value)
    {
        await Task.Yield();
        Output.Append(value);
    }
    public Task WriteLineAsync(string value) => throw new NotImplementedException();
    public Task WriteCharAsync(char value) => throw new NotImplementedException();
    public Task WriteIntAsync(int value) => throw new NotImplementedException();

    public (int X, int Y, int Z) Position { get; set; } = (0, 0, 0);
    public void SuppressAdvance() { }
    public (int X, int Y, int Z) Delta { get; set; } = (1, 0, 0);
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

public class OrthogonalFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(OrthogonalFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        return instr.Handler;
    }

    [Test]
    public async Task Handprint_IsCorrect()
        => await Assert.That(new OrthogonalFingerprint().Handprint).IsEqualTo(0x4F525448);

    [Test]
    [Arguments(0b1010, 0b1100, 0b1000)]
    public async Task Instruction_A_And(int a, int b, int expected)
    {
        var fp = new OrthogonalFingerprint();
        var ctx = new TestContext();
        ctx.Push(a); ctx.Push(b);
        await (await Instruction(fp, 'A'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(expected);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    [Arguments(0b1010, 0b1100, 0b0110)]
    public async Task Instruction_E_Xor(int a, int b, int expected)
    {
        var fp = new OrthogonalFingerprint();
        var ctx = new TestContext();
        ctx.Push(a); ctx.Push(b);
        await (await Instruction(fp, 'E'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(expected);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    [Arguments(0b1010, 0b1100, 0b1110)]
    public async Task Instruction_O_Or(int a, int b, int expected)
    {
        var fp = new OrthogonalFingerprint();
        var ctx = new TestContext();
        ctx.Push(a); ctx.Push(b);
        await (await Instruction(fp, 'O'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(expected);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_G_GetCell()
    {
        var fp = new OrthogonalFingerprint();
        var ctx = new TestContext();
        ctx.SetCell(3, 5, 0, 42);
        ctx.Push(5); // y
        ctx.Push(3); // x
        await (await Instruction(fp, 'G'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(42);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_P_PutCell()
    {
        var fp = new OrthogonalFingerprint();
        var ctx = new TestContext();
        ctx.Push(7); // y
        ctx.Push(2); // x
        ctx.Push(99); // value
        await (await Instruction(fp, 'P'))(ctx);
        await Assert.That(ctx.GetCell(2, 7, 0)).IsEqualTo(99);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_S_WriteString()
    {
        var fp = new OrthogonalFingerprint();
        var ctx = new TestContext();
        ctx.Push(0);
        ctx.Push('H');
        ctx.Push('i');
        ctx.Push('!');
        await (await Instruction(fp, 'S'))(ctx);
        await Assert.That(ctx.Output.ToString()).IsEqualTo("Hi!");
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_V_SetDeltaX()
    {
        var fp = new OrthogonalFingerprint();
        var ctx = new TestContext();
        ctx.Push(-1);
        await (await Instruction(fp, 'V'))(ctx);
        await Assert.That(ctx.Delta.X).IsEqualTo(-1);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_W_SetDeltaY()
    {
        var fp = new OrthogonalFingerprint();
        var ctx = new TestContext();
        ctx.Push(3);
        await (await Instruction(fp, 'W'))(ctx);
        await Assert.That(ctx.Delta.Y).IsEqualTo(3);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_X_SetPositionX()
    {
        var fp = new OrthogonalFingerprint();
        var ctx = new TestContext();
        ctx.Push(10);
        await (await Instruction(fp, 'X'))(ctx);
        await Assert.That(ctx.Position.X).IsEqualTo(10);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_Y_SetPositionY()
    {
        var fp = new OrthogonalFingerprint();
        var ctx = new TestContext();
        ctx.Push(20);
        await (await Instruction(fp, 'Y'))(ctx);
        await Assert.That(ctx.Position.Y).IsEqualTo(20);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_Z_SkipIfZero()
    {
        var fp = new OrthogonalFingerprint();
        var ctx = new TestContext { Position = (5, 5, 0), Delta = (1, 0, 0) };
        ctx.Push(0);
        await (await Instruction(fp, 'Z'))(ctx);
        await Assert.That(ctx.Position).IsEqualTo((6, 5, 0));
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_Z_NonZero_NoSkip()
    {
        var fp = new OrthogonalFingerprint();
        var ctx = new TestContext { Position = (5, 5, 0), Delta = (1, 0, 0) };
        ctx.Push(1);
        await (await Instruction(fp, 'Z'))(ctx);
        await Assert.That(ctx.Position).IsEqualTo((5, 5, 0));
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_G_NoSpace_Reflects()
    {
        var fp = new OrthogonalFingerprint();
        var ctx = new BasicContext();
        ctx.Push(0); ctx.Push(0);
        await (await Instruction(fp, 'G'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    [Arguments('P')]
    [Arguments('S')]
    [Arguments('V')]
    [Arguments('W')]
    [Arguments('X')]
    [Arguments('Y')]
    [Arguments('Z')]
    public async Task MissingCapability_Reflects(char instruction)
    {
        var fp = new OrthogonalFingerprint();
        var ctx = new BasicContext();

        await (await Instruction(fp, instruction))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    [Arguments('W')]
    [Arguments('Y')]
    public async Task OneDimensionalSpace_ReflectsForYInstructions(char instruction)
    {
        var fp = new OrthogonalFingerprint();
        var ctx = new TestContext { Dimensions = 1 };
        ctx.Push(3);

        await (await Instruction(fp, instruction))(ctx);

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
        var fp = new OrthogonalFingerprint();
        await Assert.That(fp.Instructions.Count).IsEqualTo(11);
        foreach (var letter in "AEO")
            await AssertDescriptor(fp, letter, FingerprintEffects.None,
                FingerprintOperandKind.Cell, FingerprintOperandKind.Cell);
        await AssertDescriptor(fp, 'G',
            FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect,
            FingerprintOperandKind.Cell, FingerprintOperandKind.Cell);
        await AssertDescriptor(fp, 'P',
            FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
            FingerprintOperandKind.Cell, FingerprintOperandKind.Cell, FingerprintOperandKind.Cell);
        await AssertDescriptor(fp, 'S',
            FingerprintEffects.Output | FingerprintEffects.MayReflect,
            FingerprintOperandKind.String0);
        foreach (var letter in "VWXYZ")
            await AssertDescriptor(fp, letter,
                FingerprintEffects.IpControl | FingerprintEffects.MayReflect,
                FingerprintOperandKind.Cell);
    }

    [Test]
    public async Task MissingCapability_LeavesStackUntouched()
    {
        var fp = new OrthogonalFingerprint();

        var get = new BasicContext();
        get.Push(7); get.Push(3); get.Push(4); // y, x on top
        await (await Instruction(fp, 'G'))(get);
        await Assert.That(get.Reflected).IsTrue();
        await Assert.That(get.Pop()).IsEqualTo(4);
        await Assert.That(get.Pop()).IsEqualTo(3);
        await Assert.That(get.Pop()).IsEqualTo(7);

        var put = new BasicContext();
        put.Push(7); put.Push(3); put.Push(4); put.Push(9); // value on top
        await (await Instruction(fp, 'P'))(put);
        await Assert.That(put.Reflected).IsTrue();
        await Assert.That(put.Pop()).IsEqualTo(9);
        await Assert.That(put.Pop()).IsEqualTo(4);
        await Assert.That(put.Pop()).IsEqualTo(3);
        await Assert.That(put.Pop()).IsEqualTo(7);

        var write = new BasicContext();
        write.Push(7); write.Push(0); write.Push('A');
        await (await Instruction(fp, 'S'))(write);
        await Assert.That(write.Reflected).IsTrue();
        await Assert.That(write.Pop()).IsEqualTo('A');
        await Assert.That(write.Pop()).IsEqualTo(0);
        await Assert.That(write.Pop()).IsEqualTo(7);

        foreach (var letter in "VWXYZ")
        {
            var ctx = new BasicContext();
            ctx.Push(7); ctx.Push(3);
            await (await Instruction(fp, letter))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
            await Assert.That(ctx.Pop()).IsEqualTo(3);
            await Assert.That(ctx.Pop()).IsEqualTo(7);
        }
    }

    [Test]
    [Arguments('W')]
    [Arguments('Y')]
    public async Task OneDimensionalSpace_LeavesStackUntouched(char instruction)
    {
        var fp = new OrthogonalFingerprint();
        var ctx = new TestContext { Dimensions = 1 };
        ctx.Push(7);
        ctx.Push(3);
        await (await Instruction(fp, instruction))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.Pop()).IsEqualTo(3);
        await Assert.That(ctx.Pop()).IsEqualTo(7);
    }
}
