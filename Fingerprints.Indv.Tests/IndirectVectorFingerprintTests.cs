using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;
namespace Esolang.Funge.Fingerprints.Indv;

sealed class TestContext : IFungeExecutionContext, IFungeVectorContext, IFungeSpaceContext, IFungeStorageOffsetContext
{
    readonly Stack<int> _stack = new();
    readonly Dictionary<(int X, int Y, int Z), int> _cells = [];

    public TestContext(int dimensions = 3)
        => Dimensions = dimensions;

    public bool Reflected { get; private set; }

    public int Dimensions { get; }

    public (int X, int Y, int Z) StorageOffset { get; set; }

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

    public int GetCell(int x, int y, int z) => _cells.TryGetValue((x, y, z), out var value) ? value : ' ';

    public void SetCell(int x, int y, int z, int value)
    {
        if (value == ' ')
            _cells.Remove((x, y, z));
        else
            _cells[(x, y, z)] = value;
    }
}

sealed class CoreOnlyContext : IFungeExecutionContext
{
    readonly Stack<int> _stack = new();

    public bool Reflected { get; private set; }

    public void Push(int value) => _stack.Push(value);

    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;

    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;

    public void Reflect() => Reflected = true;
}

sealed class VectorOnlyContext : IFungeExecutionContext, IFungeVectorContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; private set; }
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

public class IndirectVectorFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(IndirectVectorFingerprint fingerprint, char instruction)
    {
        await Assert.That(fingerprint.Instructions.TryGetValue(instruction, out var handler)).IsTrue();
        return handler.Handler;
    }

    static void PushVector(TestContext context, int x, int y, int z)
        => context.PushVector(x, y, z);

    static void SeedStoredVector(TestContext context, int originX, int originY, int originZ, int x, int y, int z)
    {
        switch (context.Dimensions)
        {
            case 1:
                context.SetCell(originX, originY, originZ, x);
                break;
            case 2:
                context.SetCell(originX, originY, originZ, y);
                context.SetCell(originX + 1, originY, originZ, x);
                break;
            default:
                context.SetCell(originX, originY, originZ, z);
                context.SetCell(originX + 1, originY, originZ, y);
                context.SetCell(originX + 2, originY, originZ, x);
                break;
        }
    }

    static async Task AssertVector(TestContext context, int x, int y, int z)
    {
        await Assert.That(context.Pop()).IsEqualTo(z);
        await Assert.That(context.Pop()).IsEqualTo(y);
        await Assert.That(context.Pop()).IsEqualTo(x);
    }

    [Test]
    public async Task Handprint_IsCorrect()
        => await Assert.That(new IndirectVectorFingerprint().Handprint).IsEqualTo(0x494E4456);

    [Test]
    public async Task G_AppliesStorageOffsetToPointerAndTarget()
    {
        var fingerprint = new IndirectVectorFingerprint();
        var context = new TestContext
        {
            StorageOffset = (10, 20, 30),
        };
        SeedStoredVector(context, 11, 22, 33, 7, 6, -5);
        context.SetCell(17, 26, 25, 123);
        PushVector(context, 1, 2, 3);

        await (await Instruction(fingerprint, 'G'))(context);

        await Assert.That(context.Pop()).IsEqualTo(123);
        await Assert.That(context.Reflected).IsFalse();
    }

    [Test]
    public async Task P_WritesCellThroughIndirectPointer()
    {
        var fingerprint = new IndirectVectorFingerprint();
        var context = new TestContext
        {
            StorageOffset = (4, 5, 6),
        };
        SeedStoredVector(context, 5, 5, 6, 7, 8, 9);
        context.Push(55);
        PushVector(context, 1, 0, 0);

        await (await Instruction(fingerprint, 'P'))(context);

        await Assert.That(context.GetCell(11, 13, 15)).IsEqualTo(55);
        await Assert.That(context.Reflected).IsFalse();
    }

    [Test]
    public async Task V_ReadsVectorUsingLogicalOrder()
    {
        var fingerprint = new IndirectVectorFingerprint();
        var context = new TestContext(2);
        SeedStoredVector(context, 3, 4, 0, 9, 4, 0);
        SeedStoredVector(context, 9, 4, 0, 8, -3, 0);
        PushVector(context, 3, 4, 0);

        await (await Instruction(fingerprint, 'V'))(context);

        await AssertVector(context, 8, -3, 0);
        await Assert.That(context.Reflected).IsFalse();
    }

    [Test]
    public async Task W_WritesVectorUsingLogicalOrder()
    {
        var fingerprint = new IndirectVectorFingerprint();
        var context = new TestContext();
        SeedStoredVector(context, 2, 2, 2, 7, 4, -1);
        PushVector(context, 9, 8, 7);
        PushVector(context, 2, 2, 2);

        await (await Instruction(fingerprint, 'W'))(context);

        await Assert.That(context.GetCell(7, 4, -1)).IsEqualTo(7);
        await Assert.That(context.GetCell(8, 4, -1)).IsEqualTo(8);
        await Assert.That(context.GetCell(9, 4, -1)).IsEqualTo(9);
        await Assert.That(context.Reflected).IsFalse();
    }

    [Test]
    public async Task MissingCapabilities_Reflects()
    {
        var fingerprint = new IndirectVectorFingerprint();
        var context = new CoreOnlyContext();

        await (await Instruction(fingerprint, 'G'))(context);

        await Assert.That(context.Reflected).IsTrue();
    }

    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task V_And_W_UseDimensionSizedStoredVector(int dimensions)
    {
        var fingerprint = new IndirectVectorFingerprint();
        var context = new TestContext(dimensions);
        SeedStoredVector(context, 2, 2, 2, 7, 4, -1);
        PushVector(context, 9, 8, 7);
        PushVector(context, 2, 2, 2);

        await (await Instruction(fingerprint, 'W'))(context);

        await Assert.That(context.Reflected).IsFalse();
        await Assert.That(context.GetCell(7, dimensions == 1 ? 0 : 4, 0)).IsEqualTo(dimensions == 1 ? 9 : 8);
        if (dimensions == 2)
            await Assert.That(context.GetCell(8, 4, 0)).IsEqualTo(9);

        var readContext = new TestContext(dimensions);
        SeedStoredVector(readContext, 2, 2, 2, 7, 4, -1);
        SeedStoredVector(readContext, 7, dimensions == 1 ? 0 : 4, 0, 11, 12, 13);
        PushVector(readContext, 2, 2, 2);

        await (await Instruction(fingerprint, 'V'))(readContext);

        await Assert.That(readContext.Reflected).IsFalse();
        await AssertVector(readContext, 11, dimensions == 1 ? 0 : 12, 0);
    }

    [Test]
    [Arguments('P')]
    [Arguments('V')]
    [Arguments('W')]
    public async Task MissingCapabilities_ReflectsForPutAndVector(char instruction)
    {
        var fingerprint = new IndirectVectorFingerprint();
        var context = new CoreOnlyContext();

        await (await Instruction(fingerprint, instruction))(context);

        await Assert.That(context.Reflected).IsTrue();
    }


    [Test]
    [Arguments('G')]
    [Arguments('V')]
    public async Task MissingSpaceCapability_ReflectsAndRestoresPointer(char instruction)
    {
        var fingerprint = new IndirectVectorFingerprint();
        var context = new VectorOnlyContext();
        context.PushVector(2, 3, 4);

        await (await Instruction(fingerprint, instruction))(context);

        await Assert.That(context.Reflected).IsTrue();
        await Assert.That(context.PopVector()).IsEqualTo((2, 3, 4));
    }

    [Test]
    public async Task P_MissingSpaceCapability_ReflectsAndRestoresStack()
    {
        var fingerprint = new IndirectVectorFingerprint();
        var context = new VectorOnlyContext();
        context.Push(99);
        context.PushVector(2, 3, 4);

        await (await Instruction(fingerprint, 'P'))(context);

        await Assert.That(context.Reflected).IsTrue();
        await Assert.That(context.PopVector()).IsEqualTo((2, 3, 4));
        await Assert.That(context.Pop()).IsEqualTo(99);
    }

    [Test]
    public async Task W_MissingSpaceCapability_ReflectsAndRestoresStack()
    {
        var fingerprint = new IndirectVectorFingerprint();
        var context = new VectorOnlyContext();
        context.PushVector(5, 6, 7);
        context.PushVector(2, 3, 4);

        await (await Instruction(fingerprint, 'W'))(context);

        await Assert.That(context.Reflected).IsTrue();
        await Assert.That(context.PopVector()).IsEqualTo((2, 3, 4));
        await Assert.That(context.PopVector()).IsEqualTo((5, 6, 7));
    }

    [Test]
    public async Task Descriptors_DeclareOperandsAndEffects()
    {
        var fp = new IndirectVectorFingerprint();
        await Assert.That(fp.Instructions.Count).IsEqualTo(4);
        await Assert.That(fp.Instructions['G'].Descriptor.Operands)
            .IsEquivalentTo([FingerprintOperand.Vector]);
        await Assert.That(fp.Instructions['G'].Descriptor.Effects)
            .IsEqualTo(FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect);
        await Assert.That(fp.Instructions['V'].Descriptor.Effects)
            .IsEqualTo(FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect);
        await Assert.That(fp.Instructions['P'].Descriptor.Operands)
            .IsEquivalentTo([FingerprintOperand.Vector, FingerprintOperand.Cell]);
        await Assert.That(fp.Instructions['P'].Descriptor.Effects)
            .IsEqualTo(FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect);
        await Assert.That(fp.Instructions['W'].Descriptor.Operands)
            .IsEquivalentTo([FingerprintOperand.Vector, FingerprintOperand.Vector]);
        await Assert.That(fp.Instructions['W'].Descriptor.Effects)
            .IsEqualTo(FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect);
    }

}
