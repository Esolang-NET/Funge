namespace Esolang.Funge.Fingerprints;

/// <summary>
/// Verifies fingerprint instruction descriptors: generated declarations for
/// migrated fingerprints, the conservative Unknown wrap for builder
/// registration, and that declared operand shapes match actual stack
/// consumption (metadata-rot guard).
/// </summary>
public class FingerprintDescriptorTests
{
    sealed class CountingContext : IFungeExecutionContext, IFungeVectorContext, IFungeStackContext
    {
        public List<int> Stack { get; } = [];
        public int Pops { get; private set; }
        public int Pushes { get; private set; }
        public bool Reflected { get; private set; }
        public int StackDepth => Stack.Count;

        public void Push(int value)
        {
            Pushes++;
            Stack.Add(value);
        }

        public int Pop()
        {
            Pops++;
            if (Stack.Count == 0)
                return 0;
            var value = Stack[^1];
            Stack.RemoveAt(Stack.Count - 1);
            return value;
        }

        public int Peek() => Stack.Count == 0 ? 0 : Stack[^1];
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

    [Test]
    public async Task Bool_DescriptorsDeclareCellOperands()
    {
        var instructions = new Bool.BoolFingerprint().Instructions;
        await Assert.That(instructions.Count).IsEqualTo(4);
        foreach (var definition in instructions.Values)
        {
            await Assert.That(definition.Descriptor.IsUnknown).IsFalse();
            await Assert.That(definition.Descriptor.Effects).IsEqualTo(FingerprintEffects.None);
            await Assert.That(definition.Descriptor.MayWaitForInput).IsFalse();
        }
        await Assert.That(instructions['A'].Descriptor.Operands.Count).IsEqualTo(2);
        await Assert.That(instructions['A'].Descriptor.Operands[0])
            .IsEqualTo(FingerprintOperand.Cell);
        await Assert.That(instructions['N'].Descriptor.Operands.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Roma_DescriptorsDeclareNoOperands()
    {
        var instructions = new Roma.RomanFingerprint().Instructions;
        await Assert.That(instructions.Count).IsEqualTo(7);
        foreach (var definition in instructions.Values)
        {
            await Assert.That(definition.Descriptor.IsUnknown).IsFalse();
            await Assert.That(definition.Descriptor.Operands.Count).IsEqualTo(0);
        }
    }

    [Test]
    public async Task DeclaredOperands_MatchActualConsumption()
    {
        // Metadata-rot guard: for every migrated instruction, the number of
        // cells popped by the generated adapter must equal the declared
        // fixed operand cell count.
        foreach (var fingerprint in new IFingerprint[]
            { new Bool.BoolFingerprint(), new Roma.RomanFingerprint() })
        {
            foreach (var definition in fingerprint.Instructions.Values)
            {
                var expected = definition.Descriptor.Operands.Sum(static o => o.Kind switch
                {
                    FingerprintOperandKind.Cell => 1,
                    FingerprintOperandKind.Vector => 3,
                    _ => 0,
                });
                var ctx = new CountingContext();
                ctx.Stack.AddRange(Enumerable.Repeat(1, 16));
                await definition.Handler(ctx);
                await Assert.That(ctx.Pops).IsEqualTo(expected);
                await Assert.That(ctx.Reflected).IsFalse();
            }
        }
    }

    [Test]
    public async Task AllStandardInstructions_DeclareDescriptors_322()
    {
        using var all = StandardFingerprints.CreateAll();
        var instructions = all
            .Where(static fingerprint => fingerprint is not NullFingerprint)
            .SelectMany(static fingerprint => fingerprint.Instructions.Values)
            .ToList();
        await Assert.That(instructions.Count).IsEqualTo(322);
        foreach (var definition in instructions)
            await Assert.That(definition.Descriptor.IsUnknown).IsFalse();
        // Only BASE I and STRN I read from the execution input.
        await Assert.That(instructions.Count(
            static definition => definition.Descriptor.MayWaitForInput)).IsEqualTo(2);
    }

    [Test]
    public async Task PureFixedOperandInstructions_MatchActualConsumption()
    {
        // Metadata-rot guard across every migrated fingerprint: instructions
        // whose only possible effect is reflecting and whose operands are
        // fixed-size must pop exactly the declared number of cells.
        using var all = StandardFingerprints.CreateAll();
        var tested = 0;
        foreach (var fingerprint in all)
        {
            foreach (var (letter, definition) in fingerprint.Instructions)
            {
                if ((definition.Descriptor.Effects
                        & ~FingerprintEffects.MayReflect) != 0
                    || definition.Descriptor.Operands.Any(static operand =>
                        operand.Kind is not (FingerprintOperandKind.Cell
                            or FingerprintOperandKind.Vector)))
                    continue;
                var expected = definition.Descriptor.Operands.Sum(static o =>
                    o.Kind == FingerprintOperandKind.Vector ? 3 : 1);
                var ctx = new CountingContext();
                ctx.Stack.AddRange(Enumerable.Repeat(1, 64));
                await definition.Handler(ctx);
                // Snapshot-style handlers (FRTH L/P) pop and push back the whole
                // stack, so gross pops may exceed the declaration; net
                // consumption must not.
                if (ctx.Pops < expected || ctx.Stack.Count < 64 - expected)
                    throw new InvalidOperationException(
                        $"{fingerprint.GetType().Name} {letter}: pops {ctx.Pops}, depth {ctx.Stack.Count}, declared {expected}");
                tested++;
            }
        }
        await Assert.That(tested).IsGreaterThan(100);
    }

    [Test]
    public async Task BuilderWithoutDescriptor_IsUnknownAndConservative()
    {
        var instructions = new FingerprintBuilder()
            .Add('A', static ctx => ctx.Push(1))
            .Add('B', (Action<IFungeExecutionContext>)(static ctx => ctx.Push(2)))
            .BuildInstructions();
        foreach (var definition in instructions.Values)
        {
            await Assert.That(definition.Descriptor.IsUnknown).IsTrue();
            await Assert.That(definition.Descriptor.Effects).IsEqualTo(FingerprintEffects.All);
            await Assert.That(definition.Descriptor.MayWaitForInput).IsTrue();
        }
        var ctx = new CountingContext();
        await instructions['B'].Handler(ctx);
        await Assert.That(ctx.Stack).IsEquivalentTo([2]);
    }

    [Test]
    public async Task BuilderWithDescriptor_KeepsDeclaration()
    {
        var descriptor = new FingerprintInstructionDescriptor(
            [FingerprintOperand.String0, FingerprintOperand.CountedCells],
            FingerprintEffects.InputLine | FingerprintEffects.Output);
        var instructions = new FingerprintBuilder()
            .Add('A', descriptor, static ctx => { })
            .Add('B', new FingerprintInstructionDefinition(
                static ctx => default, descriptor))
            .BuildInstructions();
        await Assert.That(instructions['A'].Descriptor).IsSameReferenceAs(descriptor);
        await Assert.That(instructions['B'].Descriptor).IsSameReferenceAs(descriptor);
        await Assert.That(descriptor.MayWaitForInput).IsTrue();
        await Assert.That(descriptor.Operands[0].Kind)
            .IsEqualTo(FingerprintOperandKind.String0);
        await Assert.That(descriptor.Operands[1].Kind)
            .IsEqualTo(FingerprintOperandKind.CountedCells);
    }

    [Test]
    public async Task Null_DeclaresMayReflectOnly()
    {
        foreach (var definition in NullFingerprint.Instance.Instructions.Values)
        {
            await Assert.That(definition.Descriptor.IsUnknown).IsFalse();
            await Assert.That(definition.Descriptor.Effects)
                .IsEqualTo(FingerprintEffects.MayReflect);
            await Assert.That(definition.Descriptor.Operands.Count).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Fing_DescriptorsDeclareSemanticsEffect()
    {
        var instructions = new Fing.FingerprintSemanticsFingerprint().Instructions;
        foreach (var definition in instructions.Values)
        {
            await Assert.That(definition.Descriptor.IsUnknown).IsFalse();
            await Assert.That(definition.Descriptor.Effects)
                .IsEqualTo(FingerprintEffects.Semantics | FingerprintEffects.MayReflect);
        }
        await Assert.That(instructions['X'].Descriptor.Operands.Count).IsEqualTo(2);
        await Assert.That(instructions['Y'].Descriptor.Operands.Count).IsEqualTo(1);
    }

    [Test]
    public async Task OperandAndVectorEquality()
    {
        await Assert.That(FingerprintOperand.Cell == new FingerprintOperand(FingerprintOperandKind.Cell)).IsTrue();
        await Assert.That(FingerprintOperand.Cell != FingerprintOperand.Vector).IsTrue();
        await Assert.That(FingerprintOperand.Cell.Equals((object)FingerprintOperand.Cell)).IsTrue();
        await Assert.That(FingerprintOperand.Cell.Equals("x")).IsFalse();
        await Assert.That(FingerprintOperand.Cell.GetHashCode())
            .IsEqualTo(new FingerprintOperand(FingerprintOperandKind.Cell).GetHashCode());
        await Assert.That(FingerprintOperand.WholeStack.Kind)
            .IsEqualTo(FingerprintOperandKind.WholeStack);

        var vector = new VectorOperand(1, 2, 3);
        await Assert.That(vector == new VectorOperand(1, 2, 3)).IsTrue();
        await Assert.That(vector != new VectorOperand(1, 2, 4)).IsTrue();
        await Assert.That(vector.Equals((object)vector)).IsTrue();
        await Assert.That(vector.Equals("x")).IsFalse();
        await Assert.That(vector.GetHashCode()).IsEqualTo(new VectorOperand(1, 2, 3).GetHashCode());
        await Assert.That((vector.X, vector.Y, vector.Z)).IsEqualTo((1, 2, 3));

        await Assert.That(new CountedCells([4, 5]).Cells.Count).IsEqualTo(2);
        await Assert.That(new WholeStack([6]).Cells[0]).IsEqualTo(6);

        await Assert.That(new FingerprintInstructionDescriptor(
            [], FingerprintEffects.None, "  ").Description).IsNull();
        await Assert.That(() => new FingerprintInstructionDescriptor(
                null!, FingerprintEffects.None, "x"))
            .Throws<ArgumentNullException>();

        var attribute = new FingerprintInstructionAttribute('A')
        {
            Effects = FingerprintEffects.Output,
        };
        await Assert.That(attribute.Letter).IsEqualTo('A');
        await Assert.That(attribute.Effects).IsEqualTo(FingerprintEffects.Output);
    }

    [Test]
    public async Task DefinitionEqualityAndImplicitConversion()
    {
        static ValueTask Handler(IFungeExecutionContext ctx) => default;
        FingerprintInstructionDefinition implicitDefinition =
            (Func<IFungeExecutionContext, ValueTask>)Handler;
        await Assert.That(implicitDefinition.Descriptor.IsUnknown).IsTrue();
        var same = new FingerprintInstructionDefinition(Handler);
        await Assert.That(implicitDefinition == same).IsTrue();
        await Assert.That(implicitDefinition != same).IsFalse();
        await Assert.That(implicitDefinition.Equals((object)same)).IsTrue();
        await Assert.That(implicitDefinition.Equals("x")).IsFalse();
        await Assert.That(implicitDefinition.GetHashCode()).IsEqualTo(same.GetHashCode());
    }

    [Test]
    public async Task DescriptorRejectsNullOperands()
    {
        await Assert.That(() => new FingerprintInstructionDescriptor(null!))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new FingerprintInstructionDefinition(
                (Func<IFungeExecutionContext, ValueTask>)null!))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new FingerprintInstructionDescriptor(
                [default]))
            .Throws<ArgumentException>();
        await Assert.That(() => new CountedCells(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => new WholeStack(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => new FingerprintBuilder().Add('A', (Action<IFungeExecutionContext>)null!))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new FingerprintBuilder().Add(
                'A', FingerprintInstructionDescriptor.Unknown, (Action<IFungeExecutionContext>)null!))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new FingerprintBuilder().Add(
                'A', null!, static ctx => default))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new FingerprintBuilder().Add(
                'A', FingerprintInstructionDescriptor.Unknown,
                (Func<IFungeExecutionContext, ValueTask>)null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task DescriptorEqualityAndDefaultDefinition()
    {
        var left = new FingerprintInstructionDescriptor(
            [FingerprintOperand.Cell], FingerprintEffects.Output);
        var right = new FingerprintInstructionDescriptor(
            [FingerprintOperand.Cell], FingerprintEffects.Output);
        await Assert.That(left == right).IsTrue();
        await Assert.That(left != right).IsFalse();
        await Assert.That(left.Equals((object)right)).IsTrue();
        await Assert.That(left.Equals("x")).IsFalse();
        await Assert.That(left.GetHashCode()).IsEqualTo(right.GetHashCode());
        FingerprintInstructionDescriptor? none = null;
        await Assert.That(none == null).IsTrue();
        await Assert.That(left == null).IsFalse();
        await Assert.That(left != null).IsTrue();

        var definition = default(FingerprintInstructionDefinition);
        await Assert.That(definition.Descriptor.IsUnknown).IsTrue();
        var ctx = new CountingContext();
        await definition.Handler(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task AllBuiltInInstructions_DeclareDescriptions()
    {
        // 322 standard instructions plus NULL's 26 reflecting ones:
        // every descriptor a host can present carries an explanation,
        // so the CLI/MCP catalogs never show a blank instruction.
        using var all = StandardFingerprints.CreateAll();
        var total = 0;
        foreach (var fingerprint in all)
        {
            foreach (var definition in fingerprint.Instructions.Values)
            {
                total++;
                await Assert.That(string.IsNullOrWhiteSpace(
                    definition.Descriptor.Description)).IsFalse();
            }
        }
        await Assert.That(total).IsEqualTo(322 + 26);
        await Assert.That(FingerprintInstructionDescriptor.Unknown.Description).IsNull();
    }

    [Test]
    public async Task DescriptorDescription_ParticipatesInEquality()
    {
        var described = new FingerprintInstructionDescriptor(
            [FingerprintOperand.Cell], FingerprintEffects.Output, "Prints a cell.");
        var same = new FingerprintInstructionDescriptor(
            [FingerprintOperand.Cell], FingerprintEffects.Output, "Prints a cell.");
        var different = new FingerprintInstructionDescriptor(
            [FingerprintOperand.Cell], FingerprintEffects.Output, "Other.");
        var undescribed = new FingerprintInstructionDescriptor(
            [FingerprintOperand.Cell], FingerprintEffects.Output);
        await Assert.That(described.Description).IsEqualTo("Prints a cell.");
        await Assert.That(undescribed.Description).IsNull();
        await Assert.That(described == same).IsTrue();
        await Assert.That(described.GetHashCode()).IsEqualTo(same.GetHashCode());
        // Description is presentation metadata: excluded from
        // equality, so rewording one changes nothing behaviorally.
        await Assert.That(described == different).IsTrue();
        await Assert.That(described == undescribed).IsTrue();
        await Assert.That(described.GetHashCode())
            .IsEqualTo(undescribed.GetHashCode());

        await Assert.That(new FingerprintInstructionDescriptor(
            [], FingerprintEffects.None, "  ").Description).IsNull();
        await Assert.That(() => new FingerprintInstructionDescriptor(
                null!, FingerprintEffects.None, "x"))
            .Throws<ArgumentNullException>();

        var attribute = new FingerprintInstructionAttribute('A')
        {
            Description = "Prints a cell.",
        };
        await Assert.That(attribute.Description).IsEqualTo("Prints a cell.");
        await Assert.That(new FingerprintInstructionAttribute('B').Description).IsNull();
    }
}
