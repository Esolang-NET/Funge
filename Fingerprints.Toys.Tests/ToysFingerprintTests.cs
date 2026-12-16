using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;
namespace Esolang.Funge.Fingerprints.Toys;

sealed class TestContext : IFungeExecutionContext, IFungeVectorContext, IFungeSpaceContext, IFungePositionContext, IFungeStackContext, IFungeRandomContext
{
    readonly Stack<int> _stack = new();
    readonly Dictionary<(int, int, int), int> _space = [];
    public bool Reflected { get; set; }

    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;

    public int StackDepth => _stack.Count;
    public int Dimensions { get; set; } = 2;
    public uint NextPick { get; set; }
    public uint NextUInt32(uint exclusiveUpperBound) => NextPick % exclusiveUpperBound;
    public float NextSingle() => 0f;
    public void Reseed(uint seed) { }
    public void Reseed() { }
    public int GetCell(int x, int y, int z) => _space.TryGetValue((x, y, z), out var v) ? v : 0;
    public void SetCell(int x, int y, int z, int value) => _space[(x, y, z)] = value;

    public (int X, int Y, int Z) Position { get; set; } = (5, 5, 0);
    public (int X, int Y, int Z) Delta { get; set; } = (1, 0, 0);
    public void SuppressAdvance() { }

    public (int X, int Y, int Z) PopVector()
    {
        var z = Pop(); var y = Pop(); var x = Pop();
        return (x, y, z);
    }

    public void PushVector(int x, int y, int z) { Push(x); Push(y); Push(z); }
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

// Space without vector/position capabilities (for W's second reflect path).
sealed class SpaceOnlyContext : IFungeExecutionContext, IFungeSpaceContext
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
}

// Random + position without space (for U's dimension fallback).
sealed class RandomPositionContext : IFungeExecutionContext, IFungePositionContext, IFungeRandomContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public uint NextPick { get; set; }
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
    public (int X, int Y, int Z) Position { get; set; }
    public (int X, int Y, int Z) Delta { get; set; } = (1, 0, 0);
    public void SuppressAdvance() { }
    public uint NextUInt32(uint exclusiveUpperBound) => NextPick % exclusiveUpperBound;
    public float NextSingle() => 0f;
    public void Reseed(uint seed) { }
    public void Reseed() { }
}


// Vector without space capability (space handlers restore operands).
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
        var z = Pop(); var y = Pop(); var x = Pop();
        return (x, y, z);
    }

    public void PushVector(int x, int y, int z) { Push(x); Push(y); Push(z); }
}

public class ToysFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(ToysFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        return instr.Handler;
    }

    [Test]
    public async Task Handprint_IsCorrect()
        => await Assert.That(new ToysFingerprint().Handprint).IsEqualTo(0x544F5953);

    [Test]
    public async Task Instruction_A_Replicate()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext();
        ctx.Push(42); // value
        ctx.Push(3);  // n
        await (await Instruction(fp, 'A'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Pop()).IsEqualTo(42);
        await Assert.That(ctx.Pop()).IsEqualTo(42);
        await Assert.That(ctx.Pop()).IsEqualTo(42);
    }

    [Test]
    public async Task Instruction_B_Butterfly()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext();
        ctx.Push(3); // a
        ctx.Push(5); // b
        await (await Instruction(fp, 'B'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Pop()).IsEqualTo(-2); // a-b
        await Assert.That(ctx.Pop()).IsEqualTo(8);  // a+b
    }

    [Test]
    public async Task Instruction_D_Decrement()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext();
        ctx.Push(10);
        await (await Instruction(fp, 'D'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(9);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_I_Increment()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext();
        ctx.Push(9);
        await (await Instruction(fp, 'I'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(10);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_N_Negate()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext();
        ctx.Push(5);
        await (await Instruction(fp, 'N'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(-5);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_H_Shift()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext();
        ctx.Push(4); // a
        ctx.Push(2); // b
        await (await Instruction(fp, 'H'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(16); // 4 << 2
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_E_Sum()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext();
        ctx.Push(1); ctx.Push(2); ctx.Push(3);
        await (await Instruction(fp, 'E'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(6);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_P_Product()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext();
        ctx.Push(2); ctx.Push(3); ctx.Push(4);
        await (await Instruction(fp, 'P'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(24);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_X_IncrementX()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext { Position = (3, 4, 0) };
        await (await Instruction(fp, 'X'))(ctx);
        await Assert.That(ctx.Position).IsEqualTo((4, 4, 0));
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_Y_IncrementY()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext { Position = (3, 4, 0) };
        await (await Instruction(fp, 'Y'))(ctx);
        await Assert.That(ctx.Position).IsEqualTo((3, 5, 0));
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_R_PeekRight()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext { Position = (5, 5, 0), Delta = (1, 0, 0) };
        ctx.SetCell(6, 5, 0, 99);
        await (await Instruction(fp, 'R'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(99);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_L_PeekLeft()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext { Position = (5, 5, 0), Delta = (1, 0, 0) };
        ctx.SetCell(4, 5, 0, 77);
        await (await Instruction(fp, 'L'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(77);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_Q_SetPrevious()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext { Position = (5, 5, 0), Delta = (1, 0, 0) };
        ctx.Push(42);
        await (await Instruction(fp, 'Q'))(ctx);
        await Assert.That(ctx.GetCell(4, 5, 0)).IsEqualTo(42);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_S_FillSpace()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext();
        ctx.Push(7); // value
        ctx.Push(3); ctx.Push(2); ctx.Push(0); // size (3,2)
        ctx.Push(0); ctx.Push(0); ctx.Push(0); // dest (0,0,0)
        await (await Instruction(fp, 'S'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.GetCell(0, 0, 0)).IsEqualTo(7);
        await Assert.That(ctx.GetCell(2, 1, 0)).IsEqualTo(7);
    }

    [Test]
    public async Task Instruction_E_NoStackContext_Reflects()
    {
        var fp = new ToysFingerprint();
        var ctx = new BasicContext();
        await (await Instruction(fp, 'E'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    static void PushBlockArgs(TestContext ctx, (int X, int Y) src, (int X, int Y) size, (int X, int Y) dest)
    {
        ctx.PushVector(src.X, src.Y, 0);
        ctx.PushVector(size.X, size.Y, 0);
        ctx.PushVector(dest.X, dest.Y, 0);
    }

    static void SeedBlock(TestContext ctx)
    {
        ctx.SetCell(0, 0, 0, 'a');
        ctx.SetCell(1, 0, 0, 'b');
        ctx.SetCell(0, 1, 0, 'c');
        ctx.SetCell(1, 1, 0, 'd');
    }

    [Test]
    [Arguments('C')]
    [Arguments('K')]
    public async Task Instruction_CK_CopyBlock(char ch)
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext();
        SeedBlock(ctx);
        PushBlockArgs(ctx, (0, 0), (2, 2), (10, 10));
        await (await Instruction(fp, ch))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.GetCell(10, 10, 0)).IsEqualTo('a');
        await Assert.That(ctx.GetCell(11, 10, 0)).IsEqualTo('b');
        await Assert.That(ctx.GetCell(10, 11, 0)).IsEqualTo('c');
        await Assert.That(ctx.GetCell(11, 11, 0)).IsEqualTo('d');
        // Source is left intact for copies.
        await Assert.That(ctx.GetCell(0, 0, 0)).IsEqualTo('a');
    }

    [Test]
    public async Task Instruction_C_OneDimensionalSpace_Reflects()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext { Dimensions = 1 };
        PushBlockArgs(ctx, (0, 0), (2, 2), (10, 10));
        await (await Instruction(fp, 'C'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
        // Operands are restored: dest (10, 10, 0) is back on top.
        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Pop()).IsEqualTo(10);
        await Assert.That(ctx.Pop()).IsEqualTo(10);
    }

    [Test]
    [Arguments('M')]
    [Arguments('V')]
    public async Task Instruction_MV_MoveBlock_ClearsSource(char ch)
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext();
        SeedBlock(ctx);
        PushBlockArgs(ctx, (0, 0), (2, 2), (10, 10));
        await (await Instruction(fp, ch))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.GetCell(10, 10, 0)).IsEqualTo('a');
        await Assert.That(ctx.GetCell(11, 11, 0)).IsEqualTo('d');
        await Assert.That(ctx.GetCell(0, 0, 0)).IsEqualTo(' ');
        await Assert.That(ctx.GetCell(1, 1, 0)).IsEqualTo(' ');
    }

    [Test]
    public async Task Instruction_F_FillFromStack()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext();
        // Cells in row-major order below n, m, and the destination vector.
        ctx.Push('a'); ctx.Push('b'); ctx.Push('c'); ctx.Push('d');
        ctx.Push(2); // n (columns)
        ctx.Push(2); // m (rows)
        ctx.PushVector(10, 10, 0);
        await (await Instruction(fp, 'F'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.GetCell(10, 10, 0)).IsEqualTo('a');
        await Assert.That(ctx.GetCell(11, 10, 0)).IsEqualTo('b');
        await Assert.That(ctx.GetCell(10, 11, 0)).IsEqualTo('c');
        await Assert.That(ctx.GetCell(11, 11, 0)).IsEqualTo('d');
    }

    [Test]
    [Arguments(-1, 2)]
    [Arguments(2, -1)]
    [Arguments(2000, 2000)]
    public async Task Instruction_F_InvalidSize_Reflects(int n, int m)
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext();
        ctx.Push(77); // cell below the size operands
        ctx.Push(n);
        ctx.Push(m);
        ctx.PushVector(0, 0, 0);
        await (await Instruction(fp, 'F'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.Pop()).IsEqualTo(77);
    }

    [Test]
    public async Task Instruction_G_GetToStack()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext();
        SeedBlock(ctx);
        ctx.Push(2); // n
        ctx.Push(2); // m
        ctx.PushVector(0, 0, 0);
        await (await Instruction(fp, 'G'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Pop()).IsEqualTo('d');
        await Assert.That(ctx.Pop()).IsEqualTo('c');
        await Assert.That(ctx.Pop()).IsEqualTo('b');
        await Assert.That(ctx.Pop()).IsEqualTo('a');
    }

    [Test]
    public async Task Instruction_H_ShiftRightAndZero()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext();
        ctx.Push(16);
        ctx.Push(-2);
        await (await Instruction(fp, 'H'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(4);

        ctx.Push(16);
        ctx.Push(0);
        await (await Instruction(fp, 'H'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(16);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_J_ShiftColumn()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext { Position = (5, 5, 0), Delta = (1, 0, 0) };
        ctx.SetCell(5, 5, 0, 'x');
        ctx.Push(3);
        await (await Instruction(fp, 'J'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.GetCell(5, 8, 0)).IsEqualTo('x');
        await Assert.That(ctx.GetCell(5, 5, 0)).IsEqualTo(' ');
    }

    [Test]
    public async Task Instruction_O_ShiftRow()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext { Position = (5, 5, 0), Delta = (1, 0, 0) };
        ctx.SetCell(5, 5, 0, 'y');
        ctx.Push(-2);
        await (await Instruction(fp, 'O'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.GetCell(3, 5, 0)).IsEqualTo('y');
        await Assert.That(ctx.GetCell(5, 5, 0)).IsEqualTo(' ');
    }

    [Test]
    public async Task Instruction_T_SetDirection()
    {
        var fp = new ToysFingerprint();
        var setDirection = await Instruction(fp, 'T');

        async Task<(int, int, int)> Run((int, int, int) delta, int dimension, int a)
        {
            var ctx = new TestContext { Delta = delta };
            ctx.Push(dimension);
            ctx.Push(a);
            await setDirection(ctx);
            await Assert.That(ctx.Reflected).IsFalse();
            return ctx.Delta;
        }

        await Assert.That(await Run((1, 0, 0), 0, 1)).IsEqualTo((1, 0, 0));
        await Assert.That(await Run((1, 0, 0), 0, 0)).IsEqualTo((-1, 0, 0));
        await Assert.That(await Run((1, 0, 0), 1, 1)).IsEqualTo((1, 1, 0));
        await Assert.That(await Run((0, 1, 0), 1, 0)).IsEqualTo((0, -1, 0));
        await Assert.That(await Run((1, 0, 0), 2, 1)).IsEqualTo((1, 0, 1));
        await Assert.That(await Run((0, 0, 1), 2, 0)).IsEqualTo((0, 0, -1));

        var invalid = new TestContext();
        invalid.Push(9);
        invalid.Push(1);
        await setDirection(invalid);
        await Assert.That(invalid.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_U_RandomDirection_AllPicks()
    {
        var fp = new ToysFingerprint();
        var randomDirection = await Instruction(fp, 'U');
        (int, int, int)[] expected = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)];
        for (var pick = 0; pick < expected.Length; pick++)
        {
            var ctx = new TestContext { Dimensions = 3, NextPick = (uint)pick };
            await randomDirection(ctx);
            await Assert.That(ctx.Reflected).IsFalse();
            await Assert.That(ctx.Delta).IsEqualTo(expected[pick]);
        }

        // Without a space context the dimension count falls back to 2.
        var noSpace = new RandomPositionContext { NextPick = 1 };
        await randomDirection(noSpace);
        await Assert.That(noSpace.Reflected).IsFalse();
        await Assert.That(noSpace.Delta).IsEqualTo((-1, 0, 0));
    }

    [Test]
    public async Task Instruction_W_Wait_MatchAndMismatch()
    {
        var fp = new ToysFingerprint();
        var wait = await Instruction(fp, 'W');

        var match = new TestContext();
        match.SetCell(3, 4, 0, 99);
        match.PushVector(3, 4, 0);
        match.Push(99);
        await wait(match);
        await Assert.That(match.Reflected).IsFalse();

        var mismatch = new TestContext();
        mismatch.SetCell(3, 4, 0, 99);
        mismatch.PushVector(3, 4, 0);
        mismatch.Push(1);
        await wait(mismatch);
        await Assert.That(mismatch.Reflected).IsTrue();

        // Space but no vector capability.
        var spaceOnly = new SpaceOnlyContext();
        await wait(spaceOnly);
        await Assert.That(spaceOnly.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_Z_IncrementZ()
    {
        var fp = new ToysFingerprint();
        var ctx = new TestContext { Position = (3, 4, 5) };
        await (await Instruction(fp, 'Z'))(ctx);
        await Assert.That(ctx.Position).IsEqualTo((3, 4, 6));
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task MissingCapabilities_Reflect()
    {
        var fp = new ToysFingerprint();
        foreach (var ch in "CFGJKLMOPQRSTUVWXYZ")
        {
            var ctx = new BasicContext();
            await (await Instruction(fp, ch))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
        }
    }

    [Test]
    public async Task SpaceInstructions_VectorWithoutSpace_RestoresStackAndReflects()
    {
        var fp = new ToysFingerprint();
        foreach (var ch in "CFGKMSVW")
        {
            var ctx = new VectorOnlyContext();
            for (var i = 1; i <= 9; i++)
                ctx.Push(i);
            await (await Instruction(fp, ch))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
            for (var i = 9; i >= 1; i--)
                await Assert.That(ctx.Pop()).IsEqualTo(i);
        }
    }

    [Test]
    public async Task Descriptors_DeclareOperandsAndEffects()
    {
        var fp = new ToysFingerprint();
        // c = Cell, v = Vector, w = WholeStack, in pop order.
        // F declares only its always-popped prefix; its n*m cells are
        // popped by the handler after size validation.
        var expected = new Dictionary<char, (string Operands, FingerprintEffects Effects)>
        {
            ['A'] = ("cc", FingerprintEffects.None),
            ['B'] = ("cc", FingerprintEffects.None),
            ['C'] = ("vvv", FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect),
            ['D'] = ("c", FingerprintEffects.None),
            ['E'] = ("w", FingerprintEffects.MayReflect),
            ['F'] = ("vcc", FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect),
            ['G'] = ("vcc", FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect),
            ['H'] = ("cc", FingerprintEffects.None),
            ['I'] = ("c", FingerprintEffects.None),
            ['J'] = ("c", FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect),
            ['K'] = ("vvv", FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect),
            ['L'] = ("", FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect),
            ['M'] = ("vvv", FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect),
            ['N'] = ("c", FingerprintEffects.None),
            ['O'] = ("c", FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect),
            ['P'] = ("w", FingerprintEffects.MayReflect),
            ['Q'] = ("c", FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect),
            ['R'] = ("", FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect),
            ['S'] = ("vvc", FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect),
            ['T'] = ("cc", FingerprintEffects.IpControl | FingerprintEffects.MayReflect),
            ['U'] = ("", FingerprintEffects.Random | FingerprintEffects.IpControl | FingerprintEffects.MayReflect),
            ['V'] = ("vvv", FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect),
            ['W'] = ("cv", FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect),
            ['X'] = ("", FingerprintEffects.IpControl | FingerprintEffects.MayReflect),
            ['Y'] = ("", FingerprintEffects.IpControl | FingerprintEffects.MayReflect),
            ['Z'] = ("", FingerprintEffects.IpControl | FingerprintEffects.MayReflect),
        };
        await Assert.That(fp.Instructions.Count).IsEqualTo(expected.Count);
        foreach (var (ch, (operands, effects)) in expected)
        {
            var descriptor = fp.Instructions[ch].Descriptor;
            await Assert.That(descriptor.IsUnknown).IsFalse();
            var actual = string.Concat(descriptor.Operands.Select(static o => o.Kind switch
            {
                FingerprintOperandKind.Vector => "v",
                FingerprintOperandKind.WholeStack => "w",
                _ => "c",
            }));
            await Assert.That(actual).IsEqualTo(operands);
            await Assert.That(descriptor.Effects).IsEqualTo(effects);
        }
    }
}
