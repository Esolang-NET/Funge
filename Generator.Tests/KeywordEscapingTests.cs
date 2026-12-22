using Basic.Reference.Assemblies;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Esolang.Funge.Generator.Tests;

// Keyword-named user declarations (@event, @class, ...) and user names
// colliding with generated locals must still produce compilable code.
// Every test asserts on the real compilation (diagnostics + Emit), not
// on generated text alone.
public class KeywordEscapingTests
{
    static Compilation RunGenerator(ISourceGenerator generator, string source)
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
            MetadataReference.CreateFromFile(
                typeof(Microsoft.Extensions.Logging.ILogger).Assembly.Location),
#if !NET10_0_OR_GREATER
            MetadataReference.CreateFromFile(typeof(ValueTask).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(IAsyncEnumerable<>).Assembly.Location),
#endif
        };
        var hasPipelines = references.Any(static r =>
            string.Equals(Path.GetFileNameWithoutExtension(r.FilePath),
                "System.IO.Pipelines", StringComparison.OrdinalIgnoreCase));
        if (!hasPipelines)
            references.Add(MetadataReference.CreateFromFile(
                typeof(System.IO.Pipelines.PipeWriter).Assembly.Location));
        var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp12);
        var compilation = CSharpCompilation.Create(
            "KeywordEscapingTest_" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(source, parseOptions)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driver = CSharpGeneratorDriver.Create([generator])
            .WithUpdatedParseOptions(parseOptions);
        driver.RunGeneratorsAndUpdateCompilation(
            compilation, out var output, out var diagnostics);
        var generatorErrors = diagnostics
            .Where(static d => d.Severity >= DiagnosticSeverity.Warning).ToList();
        if (generatorErrors.Count > 0)
            Assert.Fail("Generator errors: " + string.Join("; ", generatorErrors));
        return output;
    }

    static async Task AssertCompiles(Compilation output)
    {
        // Warnings in generated trees count too (a generated field
        // hiding an inherited member is CS0108, for example), except
        // CS8619: the emitted runtime has a pre-existing nullability
        // warning against the net48 reference assemblies.
        var errors = output.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error
                || d.Severity == DiagnosticSeverity.Warning
                    && d.Id != "CS8619"
                    && d.Location.SourceTree?.FilePath.Contains(".g.cs") == true)
            .ToList();
        if (errors.Count > 0)
        {
            var generated = string.Join("\n",
                output.SyntaxTrees.Where(static t => t.FilePath.Contains(".g.cs"))
                    .Select(static t => t.GetText().ToString())
                    .Select(static text => text.Length > 4000 ? text[..4000] : text));
            Assert.Fail("Compilation errors: "
                + string.Join("; ", errors) + "\n" + generated);
        }
        using var stream = new MemoryStream();
        await Assert.That(output.Emit(stream).Success).IsTrue();
    }

    [Test]
    public async Task KeywordNames_MethodGenerator_Compiles()
    {
        var output = RunGenerator(new MethodGenerator().AsSourceGenerator(), """
            using System.Collections.Generic;
            using System.Threading;
            using Esolang.Funge;

            namespace @namespace.@class;

            public interface @interface { }

            public partial class @event<@string> where @string : class
            {
                public partial class @struct
                {
                    [GenerateFungeMethod(
                        InlineSource = "\"LLUN\"4(y@",
                        FingerprintsProvider = "operator")]
                    public partial string @void<@int>(
                        CancellationToken @namespace,
                        string[] args,
                        string[] envs) where @int : @interface;

                    static IEnumerable<IFingerprint> @operator() => [];
                }
            }
            """);
        await AssertCompiles(output);
    }

    [Test]
    public async Task KeywordNames_StaticProviderAndContainingType_Compiles()
    {
        var output = RunGenerator(new MethodGenerator().AsSourceGenerator(), """
            using System.Collections.Generic;
            using Esolang.Funge;

            namespace @event;

            public static partial class @class<@void>
            {
                [GenerateFungeMethod(
                    InlineSource = "\"LLUN\"4(@",
                    FingerprintsProvider = "namespace")]
                public static partial void @struct();

                static IEnumerable<IFingerprint> @namespace { get; } = [];
            }
            """);
        await AssertCompiles(output);
    }

    [Test]
    public async Task KeywordNames_CancellationTokenParameter_Compiles()
    {
        // The cancellation-token parameter name is emitted by this
        // generator (the binder hands over the bare name), so a
        // keyword name must be escaped here. Input/output/logger
        // expressions are constructed by the shared signature
        // binder and are covered by that audit instead.
        var output = RunGenerator(new MethodGenerator().AsSourceGenerator(), """
            using System.Threading;
            using Esolang.Funge;

            namespace Sample;

            public partial class WithKeywordCancellation
            {
                [GenerateFungeMethod(InlineSource = "@")]
                public partial void Run(CancellationToken @event);
            }
            """);
        await AssertCompiles(output);
    }

    [Test]
    public async Task KeywordNames_AsyncEnumerableCancellationToken_GetsEnumeratorCancellation()
    {
        // Regression: the [EnumeratorCancellation] placement check
        // compares the parameter's bare symbol name against the
        // name handed over by the shared signature binder, which
        // returns the verbatim-escaped form (@event) in newer
        // versions. Both forms must match, or a keyword-named
        // token on an IAsyncEnumerable<byte> method silently loses
        // the attribute when the binder is updated.
        var output = RunGenerator(new MethodGenerator().AsSourceGenerator(), """
            using System.Collections.Generic;
            using System.Threading;
            using Esolang.Funge;

            namespace Sample;

            public partial class WithKeywordAsyncCancellation
            {
                [GenerateFungeMethod(InlineSource = "@")]
                public partial IAsyncEnumerable<byte> Run(CancellationToken @event);
            }
            """);
        await AssertCompiles(output);
        var generated = string.Join("\n",
            output.SyntaxTrees.Where(static t => t.FilePath.Contains(".g.cs"))
                .Select(static t => t.GetText().ToString()));
        await Assert.That(generated).Contains(
            "[global::System.Runtime.CompilerServices.EnumeratorCancellation] "
            + "global::System.Threading.CancellationToken @event");
    }

    [Test]
    public async Task IdentifiersEscape_IsIdempotent()
    {
        // Binder-provided names may already be escaped; escaping
        // them again must not produce a double verbatim prefix.
        await Assert.That(Identifiers.Escape("event")).IsEqualTo("@event");
        await Assert.That(Identifiers.Escape("@event")).IsEqualTo("@event");
        await Assert.That(Identifiers.Escape("record")).IsEqualTo("@record");
        await Assert.That(Identifiers.Escape("@record")).IsEqualTo("@record");
        await Assert.That(Identifiers.Escape("plain")).IsEqualTo("plain");
        await Assert.That(Identifiers.Escape("@plain")).IsEqualTo("@plain");
        await Assert.That(Identifiers.Escape("")).IsEqualTo("");
    }

    [Test]
    public async Task IdentifiersMatchesBinderName_AcceptsRawAndEscapedForms()
    {
        // The binder version resolved today returns the raw form,
        // so the escaped-form branch is exercised directly here;
        // the generator test above covers the end-to-end shape and
        // will keep passing once the binder returns @event.
        await Assert.That(Identifiers.MatchesBinderName("event", "event")).IsTrue();
        await Assert.That(Identifiers.MatchesBinderName("event", "@event")).IsTrue();
        await Assert.That(Identifiers.MatchesBinderName("value", "@value")).IsTrue();
        await Assert.That(Identifiers.MatchesBinderName("plain", "plain")).IsTrue();
        await Assert.That(Identifiers.MatchesBinderName("plain", "@plain")).IsTrue();
        await Assert.That(Identifiers.MatchesBinderName("event", "class")).IsFalse();
        await Assert.That(Identifiers.MatchesBinderName("event", "@class")).IsFalse();
        await Assert.That(Identifiers.MatchesBinderName("event", "@@event")).IsFalse();
        await Assert.That(Identifiers.MatchesBinderName("event", "@Event")).IsFalse();
    }

    [Test]
    public async Task GeneratedLocalCollisions_MethodGenerator_Compiles()
    {
        var output = RunGenerator(new MethodGenerator().AsSourceGenerator(), """
            using System.Collections.Generic;
            using System.IO;
            using System.IO.Pipelines;
            using System.Threading;
            using System.Threading.Tasks;
            using Esolang.Funge;

            namespace Sample;

            public partial class Colliding
            {
                [GenerateFungeMethod(InlineSource = "@")]
                public partial void Sync(
                    TextReader __cells,
                    TextWriter __minX,
                    CancellationToken __maxZ);

                [GenerateFungeMethod(InlineSource = "@")]
                public partial Task Pipe(PipeWriter __fungeOutput);

                [GenerateFungeMethod(InlineSource = "@")]
                public partial Task PipePattern(PipeWriter __fungePipeWriter);

                [GenerateFungeMethod(InlineSource = "@")]
                public partial Task LocalFunction(PipeWriter __RunTaskWithPipeWriter);

                [GenerateFungeMethod(InlineSource = "@")]
                public partial IEnumerable<byte> Enumerable(TextReader __b);

                [GenerateFungeMethod(InlineSource = "@")]
                public partial IAsyncEnumerable<byte> AsyncEnumerable(
                    PipeReader __fungePipeReader);
            }
            """);
        await AssertCompiles(output);
    }

    [Test]
    public async Task GeneratedLocalCollisions_PrimaryConstructorLogger_Compiles()
    {
        // A logger taken from a primary-constructor parameter is
        // referenced unqualified in the generated body, so a
        // parameter named like a generated local must not be
        // shadowed by that local.
        var output = RunGenerator(new MethodGenerator().AsSourceGenerator(), """
            using Esolang.Funge;
            using Microsoft.Extensions.Logging;

            namespace Sample;

            public partial class WithPrimaryConstructorLogger(ILogger __cells)
            {
                [GenerateFungeMethod(InlineSource = "@")]
                public partial void Run();
            }
            """);
        await AssertCompiles(output);
        var generated = string.Join("\n",
            output.SyntaxTrees.Where(static t => t.FilePath.Contains(".g.cs"))
                .Select(static t => t.GetText().ToString()));
        await Assert.That(generated).Contains("logger: __cells");
        await Assert.That(generated).Contains("__cells_ = new();");
    }

    [Test]
    public async Task KeywordNames_FingerprintGenerator_Compiles()
    {
        var output = RunGenerator(
            new FingerprintInstructionGenerator().AsSourceGenerator(), """
            using Esolang.Funge;

            namespace @namespace;

            public sealed partial class @event<@string> : IFingerprint
                where @string : class
            {
                public int Handprint => 0;

                [FingerprintInstruction('A', Description = "Keyword handler.")]
                static int @void(int a) => a;

                [FingerprintInstruction('B', Description = "Instance keyword handler.")]
                void @operator() { }
            }
            """);
        await AssertCompiles(output);

        // Global namespace + static handler: the qualifier is the
        // bare global:: prefix and the hint name has no namespace.
        var globalOutput = RunGenerator(
            new FingerprintInstructionGenerator().AsSourceGenerator(), """
            using Esolang.Funge;

            public sealed partial class @event : IFingerprint
            {
                public int Handprint => 0;

                [FingerprintInstruction('A', Description = "Global static keyword handler.")]
                static int @void(int a) => a;
            }
            """);
        await AssertCompiles(globalOutput);
    }

    [Test]
    public async Task GeneratedNameCollisions_FingerprintGenerator_Compiles()
    {
        var output = RunGenerator(
            new FingerprintInstructionGenerator().AsSourceGenerator(), """
            using Esolang.Funge;

            namespace Sample;

            public sealed partial class CollidingFingerprint : IFingerprint
            {
                public int Handprint => 0;

                public object __instructions = new();

                [FingerprintInstruction('A', Description = "Handler named ctx.")]
                static int ctx(int a) => a;

                [FingerprintInstruction('B', Description = "Handler named like the pop helper.")]
                static string __Pop0gnirts(string s) => s;

                [FingerprintInstruction('C', Description = "Handler named like the vector pattern.")]
                static VectorOperand __vector(VectorOperand v) => v;

                [FingerprintInstruction('D', Description = "Handler named like the result local.")]
                static int __result(int a) => a;

                [FingerprintInstruction('E', Description = "Handler named like an argument local.")]
                static int __arg0(int a) => a;

                [FingerprintInstruction('F', Description = "Handler named like the stack pattern.")]
                static void __stack(WholeStack stack) { }
            }
            """);
        await AssertCompiles(output);
    }

    [Test]
    public async Task ContextualKeywordNames_MethodGenerator_Compiles()
    {
        // @var as containing type and type parameter would capture
        // var declarations in the generated body; @notnull as a
        // type parameter would parse as the built-in constraint on
        // the right of the where colon if left unescaped.
        var output = RunGenerator(new MethodGenerator().AsSourceGenerator(), """
            using System.Collections.Generic;
            using System.IO;
            using System.IO.Pipelines;
            using System.Threading.Tasks;
            using Esolang.Funge;

            namespace Sample;

            public partial class @var
            {
                [GenerateFungeMethod(InlineSource = "@")]
                public partial IEnumerable<byte> Enumerable<@var>(TextReader @record);

                [GenerateFungeMethod(InlineSource = "@")]
                public partial Task Pipe<@notnull, @T>(PipeWriter @value)
                    where @T : @notnull;
            }
            """);
        await AssertCompiles(output);
    }

    [Test]
    public async Task GeneratedNameCollisions_FingerprintTypeParameters_Compiles()
    {
        // Type parameters named like adapter lambda names must not
        // be captured by those names in the qualified handler call,
        // and __instructions collisions with the type name, a type
        // parameter, a primary-constructor parameter, and an
        // inherited member must freshen the backing field.
        var output = RunGenerator(
            new FingerprintInstructionGenerator().AsSourceGenerator(), """
            using Esolang.Funge;

            namespace Sample;

            public sealed partial class Generic<ctx, __arg0, @var> : IFingerprint
            {
                public int Handprint => 0;

                [FingerprintInstruction('A', Description = "Static handler.")]
                static int Add(int a) => a;

                [FingerprintInstruction('B', Description = "Instance handler named like the stack pattern.")]
                void __stack(WholeStack stack) { }
            }

            public sealed partial class __instructions : IFingerprint
            {
                public int Handprint => 0;

                [FingerprintInstruction('A', Description = "Type named like the field.")]
                static int Add(int a) => a;
            }

            public sealed partial class WithTypeParameter<__instructions> : IFingerprint
            {
                public int Handprint => 0;

                [FingerprintInstruction('A', Description = "Type parameter named like the field.")]
                static int Add(int a) => a;
            }

            public sealed partial class WithPrimaryConstructor(int __instructions)
                : IFingerprint
            {
                public int Handprint => __instructions;

                [FingerprintInstruction('A', Description = "Primary constructor parameter named like the field.")]
                static int Add(int a) => a;
            }

            public class BaseWithField
            {
                protected object __instructions = new();
            }

            public sealed partial class Derived : BaseWithField, IFingerprint
            {
                public int Handprint => 0;

                [FingerprintInstruction('A', Description = "Inherited member named like the field.")]
                static int Add(int a) => a;
            }
            """);
        await AssertCompiles(output);
    }
}
