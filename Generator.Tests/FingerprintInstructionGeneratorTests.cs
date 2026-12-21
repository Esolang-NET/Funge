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
}
