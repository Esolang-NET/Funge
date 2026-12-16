using TUnit.Assertions.Enums;
using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;
namespace Esolang.Funge.Fingerprints.Sets;

sealed class TestContext : IFungeExecutionContext, IFungeVectorContext, IFungeSpaceContext, IFungeOutputContext
{
    readonly Stack<int> _stack = new();
    readonly Dictionary<(int, int, int), int> _space = [];
    public bool Reflected { get; set; }
    public System.Text.StringBuilder Output { get; } = new();
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;

    public int Dimensions => 3;
    public int GetCell(int x, int y, int z) => _space.TryGetValue((x, y, z), out var v) ? v : 0;
    public void SetCell(int x, int y, int z, int value) => _space[(x, y, z)] = value;

    public (int X, int Y, int Z) PopVector()
    {
        var z = Pop(); var y = Pop(); var x = Pop();
        return (x, y, z);
    }

    public void PushVector(int x, int y, int z) { Push(x); Push(y); Push(z); }

    public Task WriteStringAsync(string value)
    {
        Output.Append(value);
        return Task.CompletedTask;
    }

    public Task WriteLineAsync(string value) => throw new NotImplementedException();
    public Task WriteCharAsync(char value) => throw new NotImplementedException();
    public Task WriteIntAsync(int value) => throw new NotImplementedException();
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

public class SetOperationsFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(SetOperationsFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        return instr.Handler;
    }

    static void PushSet(TestContext ctx, params int[] elements)
    {
        foreach (var e in elements)
            ctx.Push(e);
        ctx.Push(elements.Length);
    }

    static HashSet<int> PopSet(TestContext ctx)
    {
        var count = ctx.Pop();
        var set = new HashSet<int>();
        for (var i = 0; i < count; i++)
            set.Add(ctx.Pop());
        return set;
    }

    [Test]
    public async Task Handprint_IsCorrect()
        => await Assert.That(new SetOperationsFingerprint().Handprint).IsEqualTo(0x53455453);

    [Test]
    public async Task Instruction_A_AddElement()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        PushSet(ctx, 1, 2, 3);
        ctx.Push(4);
        await (await Instruction(fp, 'A'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        var result = PopSet(ctx);
        await Assert.That(result).IsEquivalentTo((int[])[1, 2, 3, 4], CollectionOrdering.Any);
    }

    [Test]
    public async Task Instruction_A_AddExisting_NoChange()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        PushSet(ctx, 1, 2);
        ctx.Push(2);
        await (await Instruction(fp, 'A'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        var result = PopSet(ctx);
        await Assert.That(result).IsEquivalentTo((int[])[1, 2], CollectionOrdering.Any);
    }

    [Test]
    public async Task Instruction_U_Union()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        PushSet(ctx, 1, 2);
        PushSet(ctx, 2, 3);
        await (await Instruction(fp, 'U'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        var result = PopSet(ctx);
        await Assert.That(result).IsEquivalentTo((int[])[1, 2, 3], CollectionOrdering.Any);
    }

    [Test]
    public async Task Instruction_I_Intersect()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        PushSet(ctx, 1, 2, 3);
        PushSet(ctx, 2, 3, 4);
        await (await Instruction(fp, 'I'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        var result = PopSet(ctx);
        await Assert.That(result).IsEquivalentTo((int[])[2, 3], CollectionOrdering.Any);
    }

    [Test]
    public async Task Instruction_S_Subtract()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        PushSet(ctx, 1, 2, 3);
        PushSet(ctx, 2, 3);
        await (await Instruction(fp, 'S'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        var result = PopSet(ctx);
        await Assert.That(result).IsEquivalentTo((int[])[1], CollectionOrdering.Any);
    }

    [Test]
    public async Task Instruction_R_Remove()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        PushSet(ctx, 1, 2, 3);
        ctx.Push(2);
        await (await Instruction(fp, 'R'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        var result = PopSet(ctx);
        await Assert.That(result).IsEquivalentTo((int[])[1, 3], CollectionOrdering.Any);
    }

    [Test]
    public async Task Instruction_M_Member_Found()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        ctx.Push(2);
        PushSet(ctx, 1, 2, 3);
        await (await Instruction(fp, 'M'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Pop()).IsEqualTo(1);
    }

    [Test]
    public async Task Instruction_M_Member_NotFound()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        ctx.Push(99);
        PushSet(ctx, 1, 2, 3);
        await (await Instruction(fp, 'M'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Pop()).IsEqualTo(0);
    }

    [Test]
    public async Task Instruction_Z_Discard()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        PushSet(ctx, 1, 2, 3);
        await (await Instruction(fp, 'Z'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Pop()).IsEqualTo(0); // stack empty
    }

    [Test]
    public async Task Instruction_D_Duplicate()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        PushSet(ctx, 5, 6);
        await (await Instruction(fp, 'D'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        var first = PopSet(ctx);
        var second = PopSet(ctx);
        await Assert.That(first).IsEquivalentTo((int[])[5, 6], CollectionOrdering.Any);
        await Assert.That(second).IsEquivalentTo((int[])[5, 6], CollectionOrdering.Any);
    }

    [Test]
    public async Task Instruction_X_Exchange()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        PushSet(ctx, 1, 2);
        PushSet(ctx, 3, 4);
        await (await Instruction(fp, 'X'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        var top = PopSet(ctx);
        var bottom = PopSet(ctx);
        await Assert.That(top).IsEquivalentTo((int[])[1, 2], CollectionOrdering.Any);
        await Assert.That(bottom).IsEquivalentTo((int[])[3, 4], CollectionOrdering.Any);
    }

    [Test]
    public async Task Instruction_C_Count_KeepsSetAndPushesCount()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        PushSet(ctx, 10, 20, 30);
        await (await Instruction(fp, 'C'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Pop()).IsEqualTo(3);
        var result = PopSet(ctx);
        await Assert.That(result).IsEquivalentTo((int[])[10, 20, 30], CollectionOrdering.Any);
    }

    [Test]
    [Arguments(-1)]
    [Arguments(1_000_001)]
    public async Task Instruction_C_InvalidCount_Reflects(int count)
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        ctx.Push(count);
        await (await Instruction(fp, 'C'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_P_Print_WritesSetNotation()
    {
        var fp = new SetOperationsFingerprint();
        var print = await Instruction(fp, 'P');

        var single = new TestContext();
        PushSet(single, 42);
        await print(single);
        await Assert.That(single.Reflected).IsFalse();
        await Assert.That(single.Output.ToString()).IsEqualTo("{42}");

        var empty = new TestContext();
        PushSet(empty);
        await print(empty);
        await Assert.That(empty.Output.ToString()).IsEqualTo("{}");

        var multi = new TestContext();
        PushSet(multi, 1, 2);
        await print(multi);
        var text = multi.Output.ToString();
        await Assert.That(text).Contains("1");
        await Assert.That(text).Contains("2");
        await Assert.That(text).Contains(", ");
    }

    [Test]
    public async Task Instruction_P_NoOutputContext_Reflects()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new BasicContext();
        ctx.Push(0);
        await (await Instruction(fp, 'P'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_G_GetFromSpace_ReadsSetAlongDelta()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        // Count at (10, 0, 0), elements stepping by delta (0, 1, 0).
        ctx.SetCell(10, 0, 0, 3);
        ctx.SetCell(10, 1, 0, 7);
        ctx.SetCell(10, 2, 0, 8);
        ctx.SetCell(10, 3, 0, 9);
        ctx.PushVector(0, 1, 0);   // delta (below)
        ctx.PushVector(10, 0, 0);  // source (on top)
        await (await Instruction(fp, 'G'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        var result = PopSet(ctx);
        await Assert.That(result).IsEquivalentTo((int[])[7, 8, 9], CollectionOrdering.Any);
    }

    [Test]
    public async Task Instruction_G_InvalidSpaceContents_Reflect()
    {
        var fp = new SetOperationsFingerprint();
        var get = await Instruction(fp, 'G');

        // Negative count stored in space.
        var negative = new TestContext();
        negative.SetCell(0, 0, 0, -1);
        negative.PushVector(1, 0, 0);
        negative.PushVector(0, 0, 0);
        await get(negative);
        await Assert.That(negative.Reflected).IsTrue();

        // Duplicate elements stored in space.
        var duplicate = new TestContext();
        duplicate.SetCell(0, 0, 0, 2);
        duplicate.SetCell(1, 0, 0, 5);
        duplicate.SetCell(2, 0, 0, 5);
        duplicate.PushVector(1, 0, 0);
        duplicate.PushVector(0, 0, 0);
        await get(duplicate);
        await Assert.That(duplicate.Reflected).IsTrue();

        // Missing vector/space capabilities.
        var basic = new BasicContext();
        await get(basic);
        await Assert.That(basic.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_W_WriteToSpace_WritesSetAlongDeltaAndKeepsIt()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        PushSet(ctx, 11, 22);
        ctx.PushVector(1, 0, 0);   // delta
        ctx.PushVector(20, 5, 0);  // destination (on top)
        await (await Instruction(fp, 'W'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.GetCell(20, 5, 0)).IsEqualTo(2);
        var written = new HashSet<int> { ctx.GetCell(21, 5, 0), ctx.GetCell(22, 5, 0) };
        await Assert.That(written).IsEquivalentTo((int[])[11, 22], CollectionOrdering.Any);
        var kept = PopSet(ctx);
        await Assert.That(kept).IsEquivalentTo((int[])[11, 22], CollectionOrdering.Any);
    }

    [Test]
    public async Task Instruction_W_NoSpaceContext_Reflects()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new BasicContext();
        await (await Instruction(fp, 'W'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task InvalidSets_ReflectForEveryInstruction()
    {
        var fp = new SetOperationsFingerprint();

        // Each case leaves an invalid set (negative count) where the
        // instruction expects to pop one, plus any operand it pops first.
        async Task Check(char ch, Action<TestContext> arrange)
        {
            var ctx = new TestContext();
            arrange(ctx);
            await (await Instruction(fp, ch))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
        }

        static void InvalidSet(TestContext ctx) => ctx.Push(-1);

        await Check('A', ctx => { InvalidSet(ctx); ctx.Push(1); });
        await Check('D', InvalidSet);
        await Check('I', InvalidSet);
        await Check('M', InvalidSet);
        await Check('P', InvalidSet);
        await Check('R', ctx => { InvalidSet(ctx); ctx.Push(1); });
        await Check('S', InvalidSet);
        await Check('U', InvalidSet);
        await Check('X', InvalidSet);
        await Check('Z', InvalidSet);
        await Check('W', ctx =>
        {
            InvalidSet(ctx);
            ctx.PushVector(1, 0, 0);
            ctx.PushVector(0, 0, 0);
        });
    }

    [Test]
    public async Task DuplicateElementsInSet_Reflect()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        ctx.Push(5);
        ctx.Push(5);
        ctx.Push(2);
        await (await Instruction(fp, 'Z'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task OversizedSetCount_Reflects()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        ctx.Push(1_000_001);
        await (await Instruction(fp, 'Z'))(ctx);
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
        var fp = new SetOperationsFingerprint();
        await Assert.That(fp.Instructions.Count).IsEqualTo(13);
        foreach (var letter in "AR")
            await AssertDescriptor(fp, letter, FingerprintEffects.MayReflect,
                FingerprintOperandKind.Cell, FingerprintOperandKind.CountedCells);
        foreach (var letter in "CDPZ")
            await AssertDescriptor(fp, letter,
                letter == 'P'
                    ? FingerprintEffects.Output | FingerprintEffects.MayReflect
                    : FingerprintEffects.MayReflect,
                FingerprintOperandKind.CountedCells);
        foreach (var letter in "ISUX")
            await AssertDescriptor(fp, letter, FingerprintEffects.MayReflect,
                FingerprintOperandKind.CountedCells, FingerprintOperandKind.CountedCells);
        await AssertDescriptor(fp, 'M', FingerprintEffects.MayReflect,
            FingerprintOperandKind.CountedCells, FingerprintOperandKind.Cell);
        await AssertDescriptor(fp, 'G',
            FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect,
            FingerprintOperandKind.Vector, FingerprintOperandKind.Vector);
        await AssertDescriptor(fp, 'W',
            FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
            FingerprintOperandKind.Vector, FingerprintOperandKind.Vector,
            FingerprintOperandKind.CountedCells);
    }

    [Test]
    public async Task DuplicateElements_LeaveUnpoppedTailOnStack()
    {
        var fp = new SetOperationsFingerprint();

        // Set {5, 5, 9}: the duplicate is found before 9 is popped.
        var discard = new TestContext();
        discard.Push(9); discard.Push(5); discard.Push(5); discard.Push(3);
        await (await Instruction(fp, 'Z'))(discard);
        await Assert.That(discard.Reflected).IsTrue();
        await Assert.That(discard.Pop()).IsEqualTo(9);

        // Member: the value below the set is not popped either.
        var member = new TestContext();
        member.Push(42); member.Push(9); member.Push(5); member.Push(5); member.Push(3);
        await (await Instruction(fp, 'M'))(member);
        await Assert.That(member.Reflected).IsTrue();
        await Assert.That(member.Pop()).IsEqualTo(9);
        await Assert.That(member.Pop()).IsEqualTo(42);

        // Two sets: b (on top) has a duplicate, so a below stays untouched.
        var union = new TestContext();
        PushSet(union, 1, 2); // a
        union.Push(9); union.Push(5); union.Push(5); union.Push(3); // b
        await (await Instruction(fp, 'U'))(union);
        await Assert.That(union.Reflected).IsTrue();
        await Assert.That(union.Pop()).IsEqualTo(9);
        await Assert.That(PopSet(union)).IsEquivalentTo((int[])[1, 2], CollectionOrdering.Any);

        // Two sets: b is valid but a has a duplicate; a's tail stays.
        var intersect = new TestContext();
        intersect.Push(9); intersect.Push(5); intersect.Push(5); intersect.Push(3); // a
        PushSet(intersect, 5); // b
        await (await Instruction(fp, 'I'))(intersect);
        await Assert.That(intersect.Reflected).IsTrue();
        await Assert.That(intersect.Pop()).IsEqualTo(9);
    }

    [Test]
    public async Task Instruction_P_NoOutputContext_LeavesSetOnStack()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new BasicContext();
        ctx.Push(7); ctx.Push(1); ctx.Push(2); ctx.Push(2);
        await (await Instruction(fp, 'P'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.Pop()).IsEqualTo(2);
        await Assert.That(ctx.Pop()).IsEqualTo(2);
        await Assert.That(ctx.Pop()).IsEqualTo(1);
        await Assert.That(ctx.Pop()).IsEqualTo(7);
    }

    [Test]
    public async Task Instruction_C_PeeksWithoutConsumingSet()
    {
        var fp = new SetOperationsFingerprint();
        var ctx = new TestContext();
        ctx.Push(7);
        PushSet(ctx, 3, 1, 2);
        await (await Instruction(fp, 'C'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(ctx.Pop()).IsEqualTo(3);
        await Assert.That(PopSet(ctx)).IsEquivalentTo((int[])[1, 2, 3], CollectionOrdering.Any);
        await Assert.That(ctx.Pop()).IsEqualTo(7);
    }

    [Test]
    public async Task NoSpaceContext_LeavesStackUntouched()
    {
        var fp = new SetOperationsFingerprint();

        var get = new VectorOnlyContext();
        get.Push(7);
        get.PushVector(1, 0, 0); // delta
        get.PushVector(0, 0, 0); // source
        await (await Instruction(fp, 'G'))(get);
        await Assert.That(get.Reflected).IsTrue();
        await Assert.That(get.Pop()).IsEqualTo(0);
        await Assert.That(get.Pop()).IsEqualTo(0);
        await Assert.That(get.Pop()).IsEqualTo(0);
        await Assert.That(get.Pop()).IsEqualTo(0);
        await Assert.That(get.Pop()).IsEqualTo(0);
        await Assert.That(get.Pop()).IsEqualTo(1);
        await Assert.That(get.Pop()).IsEqualTo(7);

        var write = new VectorOnlyContext();
        write.Push(7);
        write.Push(1); write.Push(2); write.Push(2); // set {1, 2}
        write.PushVector(1, 0, 0); // delta
        write.PushVector(0, 0, 0); // dest
        await (await Instruction(fp, 'W'))(write);
        await Assert.That(write.Reflected).IsTrue();
        await Assert.That(write.Pop()).IsEqualTo(0);
        await Assert.That(write.Pop()).IsEqualTo(0);
        await Assert.That(write.Pop()).IsEqualTo(0);
        await Assert.That(write.Pop()).IsEqualTo(0);
        await Assert.That(write.Pop()).IsEqualTo(0);
        await Assert.That(write.Pop()).IsEqualTo(1);
        await Assert.That(write.Pop()).IsEqualTo(2);
        await Assert.That(write.Pop()).IsEqualTo(2);
        await Assert.That(write.Pop()).IsEqualTo(1);
        await Assert.That(write.Pop()).IsEqualTo(7);
    }

    [Test]
    public async Task DuplicateElements_ReflectForRemainingInstructions()
    {
        var fp = new SetOperationsFingerprint();

        async Task Check(char ch, Action<TestContext> arrange)
        {
            var ctx = new TestContext();
            arrange(ctx);
            await (await Instruction(fp, ch))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
            // The element below the duplicate was not popped.
            await Assert.That(ctx.Pop()).IsEqualTo(9);
        }

        static void DuplicateSet(TestContext ctx)
        {
            ctx.Push(9); ctx.Push(5); ctx.Push(5); ctx.Push(3);
        }

        await Check('A', ctx => { DuplicateSet(ctx); ctx.Push(1); });
        await Check('D', DuplicateSet);
        await Check('P', DuplicateSet);
        await Check('R', ctx => { DuplicateSet(ctx); ctx.Push(1); });
        await Check('S', ctx => { PushSet(ctx, 1); DuplicateSet(ctx); });
        await Check('X', ctx => { PushSet(ctx, 1); DuplicateSet(ctx); });
        await Check('W', ctx =>
        {
            DuplicateSet(ctx);
            ctx.PushVector(1, 0, 0);
            ctx.PushVector(0, 0, 0);
        });
    }
}
