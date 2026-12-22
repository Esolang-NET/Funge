using Basic.Reference.Assemblies;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Collections.Immutable;

namespace Esolang.Funge.Generator.Tests;

public class FingerprintInstructionGeneratorTests
{
    static (Compilation Output, ImmutableArray<Diagnostic> Diagnostics) Run(string source)
    {
        var references = new List<PortableExecutableReference>(
#if NET11_0_OR_GREATER
            Net110.References.All
#elif NET10_0_OR_GREATER
            Net100.References.All
#else
            Net472.References.All
#endif
        )
        {
            MetadataReference.CreateFromFile(typeof(IFingerprint).Assembly.Location),
#if !NET10_0_OR_GREATER
            MetadataReference.CreateFromFile(typeof(ValueTask).Assembly.Location),
#endif
        };
        var compilation = CSharpCompilation.Create(
            "FingerprintGeneratorTest_" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(source)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driver = CSharpGeneratorDriver.Create(new FingerprintInstructionGenerator());
        driver = (CSharpGeneratorDriver)driver.RunGeneratorsAndUpdateCompilation(
            compilation, out var output, out var diagnostics);
        return (output, diagnostics);
    }

    static string GeneratedSource(Compilation output) => string.Join(
        "\n",
        output.SyntaxTrees.Skip(1).Select(static t => t.GetText().ToString()));

    [Test]
    public async Task AllOperandAndReturnShapes_GenerateDescriptors()
    {
        var (output, diagnostics) = Run("""
            using System.Threading.Tasks;
            using Esolang.Funge;
            namespace Sample;
            public sealed partial class SampleFingerprint : IFingerprint
            {
                public int Handprint => 0;
                [FingerprintInstruction('A', Effects = FingerprintEffects.Output)]
                static int Add(int b, int a) => a + b;
                [FingerprintInstruction('B')]
                static VectorOperand Vec(VectorOperand v) => v;
                [FingerprintInstruction('C')]
                static string Echo(string s) => s;
                [FingerprintInstruction('D')]
                static void Counted(CountedCells cells) { }
                [FingerprintInstruction('E')]
                static void Whole(WholeStack stack) { }
                [FingerprintInstruction('F', Effects = FingerprintEffects.InputChar)]
                static async ValueTask WithContext(IFungeExecutionContext ctx, int a) { await Task.Yield(); ctx.Push(a); }
            }
            """);
        await Assert.That(diagnostics.Where(static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        var generated = GeneratedSource(output);
        await Assert.That(generated).Contains("FingerprintOperand.Cell");
        await Assert.That(generated).Contains("FingerprintOperand.Vector");
        await Assert.That(generated).Contains("FingerprintOperand.String0");
        await Assert.That(generated).Contains("FingerprintOperand.CountedCells");
        await Assert.That(generated).Contains("FingerprintOperand.WholeStack");
        await Assert.That(generated).Contains("sealed partial class SampleFingerprint");
        var errors = output.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error).ToList();
        await Assert.That(errors).IsEmpty();
    }

    [Test]
    public async Task GlobalNamespaceInternalNonSealed_Generates()
    {
        var (output, diagnostics) = Run("""
            using Esolang.Funge;
            partial class PlainFingerprint : IFingerprint
            {
                public int Handprint => 0;
                [FingerprintInstruction('A')]
                void Instance(int a) { }
            }
            """);
        await Assert.That(diagnostics.Where(static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        await Assert.That(GeneratedSource(output)).Contains("internal partial class PlainFingerprint");
    }

    [Test]
    public async Task GenericClass_Generates()
    {
        var (output, diagnostics) = Run("""
            using Esolang.Funge;
            namespace Sample;
            public sealed partial class GenericFingerprint<T> : IFingerprint
            {
                public int Handprint => 0;
                [FingerprintInstruction('A')]
                static int One(int a) => a;
            }
            """);
        await Assert.That(diagnostics.Where(static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        await Assert.That(GeneratedSource(output)).Contains("partial class GenericFingerprint<T>");
        await Assert.That(output.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
    }

    [Test]
    public async Task GenericMethodAndByReference_ReportFG0015()
    {
        var (_, diagnostics) = Run("""
            using Esolang.Funge;
            namespace Sample;
            public sealed partial class BadGenericFingerprint : IFingerprint
            {
                public int Handprint => 0;
                [FingerprintInstruction('A')]
                static void Generic<T>(int a) { }
                [FingerprintInstruction('B')]
                static void ByRef(ref int a) { }
            }
            """);
        await Assert.That(diagnostics.Count(static d => d.Id == "FG0015")).IsEqualTo(2);
    }

    [Test]
    public async Task UnsupportedContainingTypeAndNullableString_ReportFG0015()
    {
        var (_, diagnostics) = Run("""
            using Esolang.Funge;
            namespace Sample;
            public partial struct StructFingerprint
            {
                [FingerprintInstruction('A')]
                static void One(int a) { }
            }
            public sealed partial class NullableFingerprint : IFingerprint
            {
                public int Handprint => 0;
                [FingerprintInstruction('A')]
                static string? Maybe(string? value) => value;
                [FingerprintInstruction('B')]
                static string? MaybeReturn(int value) => null;
            }
            """);
        await Assert.That(diagnostics.Count(static d => d.Id == "FG0015"))
            .IsGreaterThanOrEqualTo(2);
    }

    [Test]
    public async Task InvalidLetter_ReportsFG0013()
    {
        var (_, diagnostics) = Run("""
            using Esolang.Funge;
            namespace Sample;
            public sealed partial class BadFingerprint : IFingerprint
            {
                public int Handprint => 0;
                [FingerprintInstruction('a')]
                static void Lower() { }
            }
            """);
        await Assert.That(diagnostics.Any(static d => d.Id == "FG0013")).IsTrue();
    }

    [Test]
    public async Task DuplicateLetter_ReportsFG0014()
    {
        var (_, diagnostics) = Run("""
            using Esolang.Funge;
            namespace Sample;
            public sealed partial class DupFingerprint : IFingerprint
            {
                public int Handprint => 0;
                [FingerprintInstruction('A')]
                static void One() { }
                [FingerprintInstruction('A')]
                static void Two() { }
            }
            """);
        await Assert.That(diagnostics.Any(static d => d.Id == "FG0014")).IsTrue();
    }

    [Test]
    public async Task UnsupportedParameterAndReturn_ReportFG0015()
    {
        var (_, diagnostics) = Run("""
            using Esolang.Funge;
            namespace Sample;
            public sealed partial class BadSignatureFingerprint : IFingerprint
            {
                public int Handprint => 0;
                [FingerprintInstruction('A')]
                static void Param(double value) { }
                [FingerprintInstruction('B')]
                static double Return() => 0;
            }
            """);
        await Assert.That(diagnostics.Count(static d => d.Id == "FG0015")).IsEqualTo(2);
    }

    [Test]
    public async Task NotPartial_ReportsFG0016()
    {
        var (_, diagnostics) = Run("""
            using Esolang.Funge;
            namespace Sample;
            public sealed class NotPartialFingerprint : IFingerprint
            {
                public int Handprint => 0;
                [FingerprintInstruction('A')]
                static void One() { }
            }
            """);
        await Assert.That(diagnostics.Any(static d => d.Id == "FG0016")).IsTrue();
    }

    [Test]
    public async Task Nested_ReportsFG0017()
    {
        var (_, diagnostics) = Run("""
            using Esolang.Funge;
            namespace Sample;
            public static class Outer
            {
                public sealed partial class NestedFingerprint : IFingerprint
                {
                    public int Handprint => 0;
                    [FingerprintInstruction('A')]
                    static void One() { }
                }
            }
            """);
        await Assert.That(diagnostics.Any(static d => d.Id == "FG0017")).IsTrue();
    }

    [Test]
    public async Task StaticFileAndStructContainingTypes_ReportFG0015()
    {
        foreach (var source in new[]
        {
            """
            using Esolang.Funge;
            namespace Sample;
            public static partial class StaticFingerprint
            {
                [FingerprintInstruction('A')]
                static void One() { }
            }
            """,
            """
            using Esolang.Funge;
            namespace Sample;
            file sealed partial class FileFingerprint : IFingerprint
            {
                public int Handprint => 0;
                [FingerprintInstruction('A')]
                static void One() { }
            }
            """,
            """
            using Esolang.Funge;
            namespace Sample;
            public partial struct StructFingerprint : IFingerprint
            {
                public int Handprint => 0;
                [FingerprintInstruction('A')]
                static void One() { }
            }
            """,
        })
        {
            var (_, diagnostics) = Run(source);
            await Assert.That(diagnostics.Any(static d => d.Id == "FG0015")).IsTrue();
        }
    }

    [Test]
    public async Task Description_IsCarriedIntoDescriptor()
    {
        var (output, diagnostics) = Run("""
            using Esolang.Funge;
            namespace Sample;
            public sealed partial class DescribedFingerprint : IFingerprint
            {
                public int Handprint => 0;
                [FingerprintInstruction('A', Description = "Pops b, pops a, pushes a + b.")]
                static int Add(int b, int a) => a + b;
                [FingerprintInstruction('B', Description = "Quotes \" and backslash \\ survive.")]
                static void Quoted() { }
            }
            """);
        await Assert.That(diagnostics.Where(static d => d.Id == "FG0023")).IsEmpty();
        var generated = GeneratedSource(output);
        await Assert.That(generated).Contains("Pops b, pops a, pushes a + b.");
        await Assert.That(output.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
    }

    [Test]
    public async Task MissingOrBlankDescription_ReportsFG0023Info()
    {
        var (output, diagnostics) = Run("""
            using Esolang.Funge;
            namespace Sample;
            public sealed partial class UndescribedFingerprint : IFingerprint
            {
                public int Handprint => 0;
                [FingerprintInstruction('A')]
                static void Missing() { }
                [FingerprintInstruction('B', Description = "  ")]
                static void Blank() { }
                [FingerprintInstruction('C', Description = null)]
                static void Null() { }
            }
            """);
        var reported = diagnostics.Where(static d => d.Id == "FG0023").ToList();
        await Assert.That(reported.Count).IsEqualTo(3);
        await Assert.That(reported.All(
            static d => d.Severity == DiagnosticSeverity.Info)).IsTrue();
        // Generation still succeeds and uses the original
        // two-argument descriptor constructor.
        await Assert.That(GeneratedSource(output))
            .Contains("FingerprintInstructionDescriptor(");
        await Assert.That(output.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
    }

    [Test]
    public async Task CancellationTokenParameter_IsNotAnOperandAndReceivesToken()
    {
        var (output, diagnostics) = Run("""
            using System.Threading;
            using System.Threading.Tasks;
            using Esolang.Funge;
            namespace Sample;
            public sealed partial class CancellableFingerprint : IFingerprint
            {
                public int Handprint => 0;
                [FingerprintInstruction('A', Description = "Pushes the operand, or reflects when cancelled.")]
                static async ValueTask Wait(
                    int value, IFungeExecutionContext ctx,
                    CancellationToken cancellationToken)
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                    ctx.Push(value);
                }
                [FingerprintInstruction('B', Description = "Pushes 1 when the token can be cancelled.")]
                static int Probe(CancellationToken cancellationToken)
                    => cancellationToken.CanBeCanceled ? 1 : 0;
                [FingerprintInstruction('C', Description = "Pops b, pops a, pushes a - b.")]
                static int Subtract(
                    CancellationToken cancellationToken, int b, int a) => a - b;
            }
            """);
        await Assert.That(diagnostics.Where(
            static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        var generated = GeneratedSource(output);
        // The adapter is the cancellation-aware shape and forwards
        // its token; the descriptor declares only the int operand.
        await Assert.That(generated).Contains("(ctx, ct) =>");
        await Assert.That(generated).Contains("Wait(__arg0, ctx, ct)");
        await Assert.That(generated).Contains("Probe(ct)");
        // A leading token does not disturb operand pop order.
        await Assert.That(generated).Contains("Subtract(ct, __arg1, __arg2)");
        await Assert.That(output.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();

        // Execute the generated dictionary: 'B' sees the dispatched
        // token, 'A' stops when that token is cancelled.
        using var stream = new MemoryStream();
        var emit = output.Emit(stream);
        await Assert.That(emit.Success).IsTrue();
        var assembly = System.Reflection.Assembly.Load(stream.ToArray());
        var fingerprint = (IFingerprint)Activator.CreateInstance(
            assembly.GetType("Sample.CancellableFingerprint")!)!;
        await Assert.That(fingerprint.Instructions['A'].Descriptor.Operands.Count)
            .IsEqualTo(1);
        await Assert.That(fingerprint.Instructions['B'].Descriptor.Operands.Count)
            .IsEqualTo(0);

        var ctx = new StubContext();
        using var cts = new CancellationTokenSource();
        await fingerprint.Instructions['B'].InvokeAsync(ctx, cts.Token);
        await Assert.That(ctx.Stack).IsEquivalentTo([1]);
        ctx.Stack.Clear();
        ctx.Stack.Add(9);
        var wait = fingerprint.Instructions['A']
            .InvokeAsync(ctx, cts.Token).AsTask();
        cts.Cancel();
        await Assert.That(async () => await wait)
            .Throws<OperationCanceledException>();
        await Assert.That(fingerprint.Instructions['C'].Descriptor.Operands.Count)
            .IsEqualTo(2);
        ctx.Stack.Clear();
        ctx.Stack.Add(10);
        ctx.Stack.Add(3);
        await fingerprint.Instructions['C']
            .InvokeAsync(ctx, CancellationToken.None);
        await Assert.That(ctx.Stack).IsEquivalentTo([7]);
    }

    [Test]
    public async Task DuplicateCancellationTokenParameter_ReportsFG0015()
    {
        var (_, diagnostics) = Run("""
            using System.Threading;
            using Esolang.Funge;
            namespace Sample;
            public sealed partial class DuplicateTokenFingerprint : IFingerprint
            {
                public int Handprint => 0;
                [FingerprintInstruction('A', Description = "Two tokens.")]
                static void Two(
                    CancellationToken first, CancellationToken second) { }
            }
            """);
        var reported = diagnostics.Where(static d => d.Id == "FG0015").ToList();
        await Assert.That(reported.Count).IsEqualTo(1);
        await Assert.That(reported[0].GetMessage()).Contains("duplicate");
    }

    static (Compilation Output, ImmutableArray<Diagnostic> Diagnostics)
        RunWithOlderAbstractions(string handler)
    {
        // Stub types standing in for an Abstractions version
        // predating the cancellation-aware handler shape (no
        // InvokeAsync on the definition), with no real Abstractions
        // reference.
        var source = $$"""
            namespace Esolang.Funge
            {
                public interface IFingerprint
                {
                    int Handprint { get; }
                    System.Collections.Generic.IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions { get; }
                }
                public interface IFungeExecutionContext
                {
                    void Push(int value);
                    int Pop();
                    int Peek();
                    void Reflect();
                }
                public sealed class FingerprintInstructionAttribute(char letter)
                    : System.Attribute
                {
                    public char Letter { get; } = letter;
                    public FingerprintEffects Effects { get; set; }
                    public string? Description { get; set; }
                }
                public enum FingerprintEffects { None = 0 }
                public enum FingerprintOperand { Cell }
                public sealed class FingerprintInstructionDescriptor(
                    FingerprintOperand[] operands, FingerprintEffects effects,
                    string? description = null)
                {
                }
                public sealed class FingerprintInstructionDefinition(
                    System.Func<IFungeExecutionContext, System.Threading.Tasks.ValueTask> handler,
                    FingerprintInstructionDescriptor descriptor)
                {
                }
            }
            namespace Sample
            {
                public sealed partial class OlderFingerprint
                    : Esolang.Funge.IFingerprint
                {
                    public int Handprint => 0;
                    {{handler}}
                }
            }
            """;
        var references = new List<PortableExecutableReference>(
#if NET11_0_OR_GREATER
            Net110.References.All
#elif NET10_0_OR_GREATER
            Net100.References.All
#else
            Net472.References.All
#endif
        );
#if !NET10_0_OR_GREATER
        references.Add(MetadataReference.CreateFromFile(
            typeof(ValueTask).Assembly.Location));
#endif
        var compilation = CSharpCompilation.Create(
            "OlderAbstractionsConsumer_" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(source)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driver = CSharpGeneratorDriver.Create(
            new FingerprintInstructionGenerator());
        driver.RunGeneratorsAndUpdateCompilation(
            compilation, out var output, out var diagnostics);
        return (output, diagnostics);
    }

    [Test]
    public async Task OlderAbstractions_TokenlessAdapterStillGenerated()
    {
        var (output, diagnostics) = RunWithOlderAbstractions("""
            [Esolang.Funge.FingerprintInstruction('A',
                Description = "Does nothing.")]
            static void A() { }
            """);
        await Assert.That(diagnostics.Where(
            static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        var generated = GeneratedSource(output);
        await Assert.That(generated).Contains("ctx =>");
        await Assert.That(generated).DoesNotContain("(ctx, ct)");
        await Assert.That(output.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
    }

    [Test]
    public async Task OlderAbstractions_CancellationTokenParameterReportsFG0015()
    {
        var (_, diagnostics) = RunWithOlderAbstractions("""
            [Esolang.Funge.FingerprintInstruction('A',
                Description = "Waits.")]
            static void A(System.Threading.CancellationToken cancellationToken) { }
            """);
        var reported = diagnostics.Where(static d => d.Id == "FG0015").ToList();
        await Assert.That(reported.Count).IsEqualTo(1);
        await Assert.That(reported[0].GetMessage())
            .Contains("newer Esolang.Funge.Abstractions");
    }

    sealed class StubContext : IFungeExecutionContext
    {
        public List<int> Stack { get; } = [];
        public void Push(int value) => Stack.Add(value);
        public int Pop()
        {
            if (Stack.Count == 0)
                return 0;
            var value = Stack[^1];
            Stack.RemoveAt(Stack.Count - 1);
            return value;
        }
        public int Peek() => Stack.Count == 0 ? 0 : Stack[^1];
        public void Reflect() { }
    }
}
