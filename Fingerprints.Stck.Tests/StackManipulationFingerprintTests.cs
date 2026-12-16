using System.Text;
using TUnit.Assertions.Enums;
using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Fingerprints.Stck;

sealed class TestContext : IFungeExecutionContext, IFungeStackContext, IFungeVectorContext, IFungeSpaceContext, IFungeStorageOffsetContext, IFungeOutputContext
{
    readonly Stack<int> _stack = new();
    readonly Dictionary<(int X, int Y, int Z), int> _space = [];
    readonly StringBuilder _output = new();

    public bool Reflected { get; private set; }

    public int StackDepth => _stack.Count;

    public (int X, int Y, int Z) StorageOffset { get; set; }

    public int Dimensions => 3;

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

    public int GetCell(int x, int y, int z) => _space.TryGetValue((x, y, z), out var value) ? value : 32;

    public void SetCell(int x, int y, int z, int value) => _space[(x, y, z)] = value;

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
    public int StackDepth => _stack.Count;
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

sealed class StackOnlyContext : IFungeExecutionContext, IFungeStackContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; private set; }
    public int StackDepth => _stack.Count;
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
}

public class StackManipulationFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(StackManipulationFingerprint fingerprint, char instruction)
    {
        await Assert.That(fingerprint.Instructions.TryGetValue(instruction, out var handler)).IsTrue();
        return handler.Handler;
    }

    static TestContext CreateContext(params int[] values)
    {
        var context = new TestContext();
        foreach (var value in values)
            context.Push(value);
        return context;
    }

    static int[] PopAll(TestContext context)
    {
        List<int> values = [];
        while (context.StackDepth > 0)
            values.Add(context.Pop());

        values.Reverse();
        return [.. values];
    }

    [Test]
    public async Task Handprint_IsCorrect()
        => await Assert.That(new StackManipulationFingerprint().Handprint).IsEqualTo(0x5354434B);

    [Test]
    public async Task B_BuriesValueAtRequestedDepth()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(1, 2, 3, 99, 2);

        await (await Instruction(fingerprint, 'B'))(context);

        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[1, 99, 2, 3], CollectionOrdering.Matching);
        await Assert.That(context.Reflected).IsFalse();
    }

    [Test]
    public async Task B_WithNegativeDepth_PushesZeroesAboveValue()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(7, 42, -2);

        await (await Instruction(fingerprint, 'B'))(context);

        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[7, 42, 0, 0], CollectionOrdering.Matching);
        await Assert.That(context.Reflected).IsFalse();
    }

    [Test]
    public async Task B_ReflectsWhenRequestedDepthIsTooDeep()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(1, 2, 99, 3);

        await (await Instruction(fingerprint, 'B'))(context);

        await Assert.That(context.Reflected).IsTrue();
        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[1, 2], CollectionOrdering.Matching);
    }

    [Test]
    public async Task C_PushesCurrentStackDepth()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(1, 2, 3);

        await (await Instruction(fingerprint, 'C'))(context);

        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[1, 2, 3, 3], CollectionOrdering.Matching);
    }

    [Test]
    public async Task D_DuplicatesTopNValues()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(1, 2, 3, 3);

        await (await Instruction(fingerprint, 'D'))(context);

        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[1, 1, 2, 2, 3, 3], CollectionOrdering.Matching);
        await Assert.That(context.Reflected).IsFalse();
    }

    [Test]
    public async Task G_ReproducesValuesWrittenByW()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(10, 20, 30);
        context.StorageOffset = (10, 0, 0);
        context.Push(3);
        context.PushVector(1, 0, 0);
        context.PushVector(1, 0, 0);

        await (await Instruction(fingerprint, 'W'))(context);

        await Assert.That(context.GetCell(11, 0, 0)).IsEqualTo(30);
        await Assert.That(context.GetCell(12, 0, 0)).IsEqualTo(20);
        await Assert.That(context.GetCell(13, 0, 0)).IsEqualTo(10);

        context.Push(3);
        context.PushVector(1, 0, 0);
        context.PushVector(1, 0, 0);

        await (await Instruction(fingerprint, 'G'))(context);

        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[10, 20, 30], CollectionOrdering.Matching);
        await Assert.That(context.Reflected).IsFalse();
    }

    [Test]
    public async Task K_MovesRequestedBlockToTop()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(1, 2, 3, 4, 5, 3, 1);

        await (await Instruction(fingerprint, 'K'))(context);

        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[1, 5, 2, 3, 4], CollectionOrdering.Matching);
        await Assert.That(context.Reflected).IsFalse();
    }

    [Test]
    public async Task K_ReflectsWhenEndIsDeeperThanStart()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(1, 2, 1, 2);

        await (await Instruction(fingerprint, 'K'))(context);

        await Assert.That(context.Reflected).IsTrue();
        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[1, 2], CollectionOrdering.Matching);
    }

    [Test]
    public async Task N_ReversesTopNValues()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(1, 2, 3, 4, 3);

        await (await Instruction(fingerprint, 'N'))(context);

        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[1, 4, 3, 2], CollectionOrdering.Matching);
        await Assert.That(context.Reflected).IsFalse();
    }

    [Test]
    public async Task P_PrintsBottomToTopNonDestructively()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(1, 2, 3);

        await (await Instruction(fingerprint, 'P'))(context);

        await Assert.That(context.Output).IsEqualTo("1 2 3 ");
        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[1, 2, 3], CollectionOrdering.Matching);
        await Assert.That(context.Reflected).IsFalse();
    }

    [Test]
    public async Task R_ReversesEntireStack()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(1, 2, 3, 4);

        await (await Instruction(fingerprint, 'R'))(context);

        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[4, 3, 2, 1], CollectionOrdering.Matching);
        await Assert.That(context.Reflected).IsFalse();
    }

    [Test]
    public async Task S_DuplicatesSecondValue()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(1, 2);

        await (await Instruction(fingerprint, 'S'))(context);

        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[1, 1, 2], CollectionOrdering.Matching);
    }

    [Test]
    public async Task T_SwapsSecondAndThirdValues()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(1, 2, 3);

        await (await Instruction(fingerprint, 'T'))(context);

        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[2, 1, 3], CollectionOrdering.Matching);
    }

    [Test]
    public async Task U_DropsUntilValueIsFound()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(1, 2, 3, 4, 2);

        await (await Instruction(fingerprint, 'U'))(context);

        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[1, 2, 2], CollectionOrdering.Matching);
        await Assert.That(context.Reflected).IsFalse();
    }

    [Test]
    public async Task U_ReflectsWhenValueIsNotFound()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(1, 2, 3, 9);

        await (await Instruction(fingerprint, 'U'))(context);

        await Assert.That(context.Reflected).IsTrue();
        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[1, 2, 3], CollectionOrdering.Matching);
    }

    [Test]
    public async Task W_ReflectsOnNegativeCount()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(1, -1);
        context.PushVector(1, 0, 0);
        context.PushVector(0, 0, 0);

        await (await Instruction(fingerprint, 'W'))(context);

        await Assert.That(context.Reflected).IsTrue();
    }

    [Test]
    public async Task Z_ConvertsZeroStringToZeroGnirts()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext('a', 'b', 'c', 0);

        await (await Instruction(fingerprint, 'Z'))(context);

        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[0, 'a', 'b', 'c'], CollectionOrdering.Matching);
        await Assert.That(context.Reflected).IsFalse();
    }

    [Test]
    [Arguments('B')]
    [Arguments('C')]
    [Arguments('G')]
    [Arguments('K')]
    [Arguments('P')]
    [Arguments('R')]
    [Arguments('U')]
    [Arguments('W')]
    [Arguments('Z')]
    public async Task MissingCapability_Reflects(char instruction)
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = new CoreOnlyContext();
        context.Push(1);
        context.Push(0);

        await (await Instruction(fingerprint, instruction))(context);

        await Assert.That(context.Reflected).IsTrue();
    }

    [Test]
    [Arguments('D')]
    [Arguments('N')]
    public async Task NegativeCount_Reflects(char instruction)
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(-1);

        await (await Instruction(fingerprint, instruction))(context);

        await Assert.That(context.Reflected).IsTrue();
    }

    [Test]
    public async Task G_ReflectsOnNegativeCount()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(1, -1);
        context.PushVector(1, 0, 0);
        context.PushVector(0, 0, 0);

        await (await Instruction(fingerprint, 'G'))(context);

        await Assert.That(context.Reflected).IsTrue();
    }

    [Test]
    public async Task Z_OnEmptyStack_PushesZero()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext();

        await (await Instruction(fingerprint, 'Z'))(context);

        await Assert.That(context.Reflected).IsFalse();
        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[0], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Z_ReflectsWhenTopIsNotZero()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(0, 'a');

        await (await Instruction(fingerprint, 'Z'))(context);

        await Assert.That(context.Reflected).IsTrue();
        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[0, 'a'], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments('G')]
    [Arguments('W')]
    public async Task SpaceAccessWithoutSpaceCapability_RestoresOperandsAndReflects(char instruction)
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = new VectorOnlyContext();
        context.Push(9);
        if (instruction == 'W')
            context.Push(30);
        context.Push(1);
        context.PushVector(1, 0, 0);
        context.PushVector(2, 0, 0);

        await (await Instruction(fingerprint, instruction))(context);

        await Assert.That(context.Reflected).IsTrue();
        await Assert.That(context.PopVector()).IsEqualTo((2, 0, 0));
        await Assert.That(context.PopVector()).IsEqualTo((1, 0, 0));
        await Assert.That(context.Pop()).IsEqualTo(1);
        if (instruction == 'W')
            await Assert.That(context.Pop()).IsEqualTo(30);
        await Assert.That(context.Pop()).IsEqualTo(9);
        await Assert.That(context.StackDepth).IsEqualTo(0);
    }

    [Test]
    public async Task P_WithoutOutputCapability_RestoresStackAndReflects()
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = new StackOnlyContext();
        context.Push(1);
        context.Push(2);
        context.Push(3);

        await (await Instruction(fingerprint, 'P'))(context);

        await Assert.That(context.Reflected).IsTrue();
        await Assert.That(context.Pop()).IsEqualTo(3);
        await Assert.That(context.Pop()).IsEqualTo(2);
        await Assert.That(context.Pop()).IsEqualTo(1);
        await Assert.That(context.StackDepth).IsEqualTo(0);
    }

    [Test]
    [Arguments('D')]
    [Arguments('N')]
    public async Task OversizedCount_ReflectsAndKeepsBelowCells(char instruction)
    {
        var fingerprint = new StackManipulationFingerprint();
        var context = CreateContext(7, 1_000_001);

        await (await Instruction(fingerprint, instruction))(context);

        await Assert.That(context.Reflected).IsTrue();
        await Assert.That(PopAll(context)).IsEquivalentTo((int[])[7], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Descriptors_DeclareOperandsAndEffects()
    {
        var fingerprint = new StackManipulationFingerprint();
        (char Letter, string Operands, FingerprintEffects Effects)[] expected =
        [
            ('B', "Cell,Cell", FingerprintEffects.MayReflect),
            ('C', "", FingerprintEffects.MayReflect),
            ('D', "CountedCells", FingerprintEffects.MayReflect),
            ('G', "Vector,Vector,Cell", FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect),
            ('K', "Cell,Cell", FingerprintEffects.MayReflect),
            ('N', "CountedCells", FingerprintEffects.MayReflect),
            ('P', "WholeStack", FingerprintEffects.Output | FingerprintEffects.MayReflect),
            ('R', "WholeStack", FingerprintEffects.MayReflect),
            ('S', "Cell,Cell", FingerprintEffects.None),
            ('T', "Cell,Cell,Cell", FingerprintEffects.None),
            ('U', "Cell", FingerprintEffects.MayReflect),
            ('W', "Vector,Vector,CountedCells", FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect),
            ('Z', "WholeStack", FingerprintEffects.MayReflect),
        ];

        await Assert.That(fingerprint.Instructions.Count).IsEqualTo(expected.Length);
        foreach (var (letter, operands, effects) in expected)
        {
            var descriptor = fingerprint.Instructions[letter].Descriptor;
            await Assert.That(descriptor.IsUnknown).IsFalse();
            await Assert.That(string.Join(",", descriptor.Operands.Select(static o => o.Kind)))
                .IsEqualTo(operands);
            await Assert.That(descriptor.Effects).IsEqualTo(effects);
        }
    }

}
