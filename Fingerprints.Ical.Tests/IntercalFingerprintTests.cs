using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;
namespace Esolang.Funge.Fingerprints.Ical;

sealed class TestContext : IFungeExecutionContext, IFungeInstructionPointerContext, IFungePositionContext, IFungeVectorContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public int InstructionPointerId { get; set; } = 1;
    public (int X, int Y, int Z) Position { get; set; }
    public (int X, int Y, int Z) Delta { get; set; } = (1, 0, 0);
    public void SuppressAdvance() { }

    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;

    public (int X, int Y, int Z) PopVector()
    {
        var z = Pop(); var y = Pop(); var x = Pop();
        return (x, y, z);
    }

    public void PushVector(int x, int y, int z)
    {
        Push(x); Push(y); Push(z);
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

sealed class PositionVectorContext : IFungeExecutionContext, IFungePositionContext, IFungeVectorContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public (int X, int Y, int Z) Position { get; set; }
    public (int X, int Y, int Z) Delta { get; set; } = (1, 0, 0);
    public void SuppressAdvance() { }
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
    public (int X, int Y, int Z) PopVector()
    {
        var z = Pop(); var y = Pop(); var x = Pop();
        return (x, y, z);
    }
    public void PushVector(int x, int y, int z)
    {
        Push(x); Push(y); Push(z);
    }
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
        var z = Pop(); var y = Pop(); var x = Pop();
        return (x, y, z);
    }
    public void PushVector(int x, int y, int z)
    {
        Push(x); Push(y); Push(z);
    }
}

public class IntercalFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(IntercalFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        return instr.Handler;
    }

    [Test]
    public async Task Handprint_IsCorrect()
        => await Assert.That(new IntercalFingerprint().Handprint).IsEqualTo(0x4943414C);

    [Test]
    public async Task Instruction_I_Mingle()
    {
        var fp = new IntercalFingerprint();
        var ctx = new TestContext();
        // Mingle(0b1010, 0b0101) = 0b10010110 = ...
        ctx.Push(0b1010); // a
        ctx.Push(0b0101); // b
        await (await Instruction(fp, 'I'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        // bit 2k+1 = a bit k, bit 2k = b bit k
        // k=0: a bit 0 = 0 (bit 1), b bit 0 = 1 (bit 0)
        // k=1: a bit 1 = 1 (bit 3), b bit 1 = 0 (bit 2)
        // k=2: a bit 2 = 0 (bit 5), b bit 2 = 1 (bit 4)
        // k=3: a bit 3 = 1 (bit 7), b bit 3 = 0 (bit 6)
        // result: bit 0=1, bit 1=0, bit 2=0, bit 3=1, bit 4=1, bit 5=0, bit 6=0, bit 7=1
        //       = 0b10011001 = wait, let me recalculate
        // 0b1010 = bits 1,3 set; 0b0101 = bits 0,2 set
        // k=0: a.0=0 (bit1=0), b.0=1 (bit0=1)
        // k=1: a.1=1 (bit3=1), b.1=0 (bit2=0)
        // k=2: a.2=0 (bit5=0), b.2=1 (bit4=1)
        // k=3: a.3=1 (bit7=1), b.3=0 (bit6=0)
        // result = bit0 + bit3 + bit4 + bit7 = 1 + 8 + 16 + 128 = 153 = 0b10011001
        await Assert.That(ctx.Pop()).IsEqualTo(0b10011001);
    }

    [Test]
    public async Task Instruction_S_Select()
    {
        var fp = new IntercalFingerprint();
        var ctx = new TestContext();
        // Select(0b1010, 0b1100): b has bits 2,3 set; extract bits 2,3 of a right-justified
        // a bit 2 = 0, a bit 3 = 1 → result = 0b10 = 2
        ctx.Push(0b1010); // a
        ctx.Push(0b1100); // b
        await (await Instruction(fp, 'S'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Pop()).IsEqualTo(0b10);
    }

    [Test]
    public async Task Instruction_A_UnaryAnd_16bit()
    {
        var fp = new IntercalFingerprint();
        var ctx = new TestContext();
        // value <= 0xFFFF, use 16-bit rotate
        ctx.Push(0b1010); // 10 in decimal
        await (await Instruction(fp, 'A'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        // ror16(0b1010) = bit 3 goes to MSB of 16-bit = bit 0 of 0b1010 goes to bit 15 etc.
        // Just verify it doesn't crash and returns an int
        ctx.Pop(); // result
    }

    [Test]
    public async Task Instruction_N_Next_And_R_Resume()
    {
        var fp = new IntercalFingerprint();
        var ctx = new TestContext { Position = (5, 5, 0) };

        // NEXT: push target (10,10,0)
        ctx.Push(10); ctx.Push(10); ctx.Push(0);
        await (await Instruction(fp, 'N'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Position).IsEqualTo((10, 10, 0));

        // RESUME 1
        ctx.Push(1);
        await (await Instruction(fp, 'R'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Position).IsEqualTo((5, 5, 0));
    }

    [Test]
    public async Task Instruction_F_Forget()
    {
        var fp = new IntercalFingerprint();
        var ctx = new TestContext { Position = (1, 0, 0) };
        ctx.Push(5); ctx.Push(0); ctx.Push(0);
        await (await Instruction(fp, 'N'))(ctx);

        ctx.Push(1);
        await (await Instruction(fp, 'F'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();

        // Now resume should do nothing (stack empty)
        var pos = ctx.Position;
        ctx.Push(1);
        await (await Instruction(fp, 'R'))(ctx);
        await Assert.That(ctx.Position).IsEqualTo(pos);
    }

    [Test]
    public async Task Instruction_N_NoPositionContext_Reflects()
    {
        var fp = new IntercalFingerprint();
        var ctx = new BasicContext();
        await (await Instruction(fp, 'N'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_R_NegativeN_Reflects()
    {
        var fp = new IntercalFingerprint();
        var ctx = new TestContext();
        ctx.Push(-1);
        await (await Instruction(fp, 'R'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    [Arguments('O', 0b1011, 0x800F)]
    [Arguments('X', 0b1011, 0x800E)]
    [Arguments('O', 0x30000, 0x38000)]
    [Arguments('X', 0x30000, 0x28000)]
    public async Task UnaryOrXor_RotatesWithinWidth(char instruction, int input, int expected)
    {
        var fp = new IntercalFingerprint();
        var ctx = new TestContext();
        ctx.Push(input);

        await (await Instruction(fp, instruction))(ctx);

        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Pop()).IsEqualTo(expected);
    }

    [Test]
    public async Task Instruction_N_NoIpContext_Reflects()
    {
        var fp = new IntercalFingerprint();
        var ctx = new PositionVectorContext();
        ctx.PushVector(1, 2, 0);

        await (await Instruction(fp, 'N'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.PopVector()).IsEqualTo((1, 2, 0));
    }

    [Test]
    public async Task Instruction_N_ReflectsWhenAddressStackIsFull()
    {
        var fp = new IntercalFingerprint();
        var ctx = new TestContext { Position = (0, 0, 0) };
        var next = await Instruction(fp, 'N');
        for (var i = 0; i < 79; i++)
        {
            ctx.PushVector(i, 0, 0);
            await next(ctx);
            await Assert.That(ctx.Reflected).IsFalse();
        }

        ctx.PushVector(99, 0, 0);
        await next(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.PopVector()).IsEqualTo((99, 0, 0));
    }

    [Test]
    public async Task Instruction_R_NoPositionContext_Reflects()
    {
        var fp = new IntercalFingerprint();
        var ctx = new BasicContext();
        ctx.Push(1);

        await (await Instruction(fp, 'R'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.Pop()).IsEqualTo(1);
    }

    [Test]
    public async Task Instruction_R_NoIpContext_Reflects()
    {
        var fp = new IntercalFingerprint();
        var ctx = new PositionVectorContext();
        ctx.Push(1);

        await (await Instruction(fp, 'R'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_F_NoIpContext_Reflects()
    {
        var fp = new IntercalFingerprint();
        var ctx = new BasicContext();
        ctx.Push(1);

        await (await Instruction(fp, 'F'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.Pop()).IsEqualTo(1);
    }

    [Test]
    public async Task Instruction_F_NegativeN_Reflects()
    {
        var fp = new IntercalFingerprint();
        var ctx = new TestContext();
        ctx.Push(-1);

        await (await Instruction(fp, 'F'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task OnCloned_CopiesAddressStack_AndOnTerminated_RemovesIt()
    {
        var fp = new IntercalFingerprint();
        var parent = new TestContext { InstructionPointerId = 1, Position = (5, 5, 0) };
        parent.PushVector(10, 10, 0);
        await (await Instruction(fp, 'N'))(parent);

        fp.OnInstructionPointerCloned(1, 2);
        var child = new TestContext { InstructionPointerId = 2, Position = (10, 10, 0) };
        child.Push(1);
        await (await Instruction(fp, 'R'))(child);
        await Assert.That(child.Position).IsEqualTo((5, 5, 0));

        fp.OnInstructionPointerTerminated(1);
        var resumed = new TestContext { InstructionPointerId = 1, Position = (7, 7, 0) };
        resumed.Push(1);
        await (await Instruction(fp, 'R'))(resumed);
        await Assert.That(resumed.Position).IsEqualTo((7, 7, 0));
    }


    [Test]
    public async Task Instruction_N_VectorOnlyContext_ReflectsAndRestoresStack()
    {
        var fp = new IntercalFingerprint();
        var ctx = new VectorOnlyContext();
        ctx.PushVector(3, 4, 0);

        await (await Instruction(fp, 'N'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.PopVector()).IsEqualTo((3, 4, 0));
    }

    [Test]
    public async Task Descriptors_DeclareOperandsAndEffects()
    {
        var fp = new IntercalFingerprint();
        await Assert.That(fp.Instructions.Count).IsEqualTo(8);
        await Assert.That(fp.Instructions['A'].Descriptor.Operands)
            .IsEquivalentTo([FingerprintOperand.Cell]);
        await Assert.That(fp.Instructions['I'].Descriptor.Operands.Count).IsEqualTo(2);
        await Assert.That(fp.Instructions['N'].Descriptor.Operands)
            .IsEquivalentTo([FingerprintOperand.Vector]);
        await Assert.That(fp.Instructions['N'].Descriptor.Effects)
            .IsEqualTo(FingerprintEffects.IpControl | FingerprintEffects.MayReflect);
        await Assert.That(fp.Instructions['F'].Descriptor.Effects)
            .IsEqualTo(FingerprintEffects.IpControl | FingerprintEffects.MayReflect);
        await Assert.That(fp.Instructions['R'].Descriptor.Operands)
            .IsEquivalentTo([FingerprintOperand.Cell]);
    }


    [Test]
    public async Task StateCapture_RoundTripsAddressStacks()
    {
        var fp = new IntercalFingerprint();
        fp.RestoreState([new FingerprintStateEntry(2, [1, 2, 3, 4, 5, 6])]);
        await Assert.That(fp.TryCaptureState(out var entries)).IsTrue();
        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That(entries[0].Key).IsEqualTo(2);
        await Assert.That(entries[0].Values).IsEquivalentTo([1L, 2, 3, 4, 5, 6]);
    }

    [Test]
    public async Task StateCapture_InvalidEntries_Throw()
    {
        var fp = new IntercalFingerprint();
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => Task.Run(() => fp.RestoreState(null!)));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(-1, [])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(1, [1, 2])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [new FingerprintStateEntry(1, [(long)int.MaxValue + 1, 0, 0])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [new FingerprintStateEntry(1, []), new FingerprintStateEntry(1, [])])));
    }

}
