using Basic.Reference.Assemblies;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using System.Collections.Immutable;
using TUnit.Assertions.Enums;

namespace Esolang.Funge.Generator.Tests;

/// <summary>
/// Compile-time fingerprint autoload: the export declaration the
/// fingerprint instruction generator embeds from a public constant
/// <c>NAME</c>, and the <c>AutoLoadFingerprintCollection</c> the
/// autoload generator emits for a consumer that sets
/// <c>FungeAutoload=true</c> (declaration-based discovery only, Info
/// diagnostic FG0024, duplicate handprint FG0025, invalid export
/// FG0026, unknown exclude FG0027).
/// </summary>
public class FingerprintAutoloadGeneratorTests
{
    static List<PortableExecutableReference> References()
        =>
        [
#if NET11_0_OR_GREATER
            .. Net110.References.All,
#elif NET10_0_OR_GREATER
            .. Net100.References.All,
#else
            .. Net472.References.All,
#endif
            MetadataReference.CreateFromFile(typeof(IFingerprint).Assembly.Location),
#if !NET10_0_OR_GREATER
            MetadataReference.CreateFromFile(typeof(ValueTask).Assembly.Location),
#endif
        ];

    static CSharpCompilation Compilation(
        string assemblyName, string source,
        IEnumerable<MetadataReference>? extraReferences = null)
        => CSharpCompilation.Create(
            assemblyName,
            [CSharpSyntaxTree.ParseText(source)],
            References().Concat(extraReferences ?? []),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

    static string GeneratedSource(Compilation output) => string.Join(
        "\n",
        output.SyntaxTrees.Skip(1).Select(static t => t.GetText().ToString()));

    static (Compilation Output, ImmutableArray<Diagnostic> Diagnostics)
        RunInstructionGenerator(string source)
    {
        var compilation = Compilation(
            "ExportTest_" + Guid.NewGuid().ToString("N"), source);
        var driver = CSharpGeneratorDriver.Create(
            new FingerprintInstructionGenerator());
        driver.RunGeneratorsAndUpdateCompilation(
            compilation, out var output, out var diagnostics);
        return (output, diagnostics);
    }

    // A fingerprint library compiled to an image, as a referenced
    // package would arrive. The image is also returned so tests can
    // load it and run the generated collection against it.
    static MetadataReference Library(
        string source, string name, out byte[] image)
    {
        var compilation = Compilation(name, source);
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success)
            throw new InvalidOperationException(string.Join(
                "\n",
                result.Diagnostics
                    .Where(static d => d.Severity == DiagnosticSeverity.Error)
                    .Select(static d => d.ToString())));
        image = stream.ToArray();
        return MetadataReference.CreateFromImage(image);
    }

    // A library compilation used through its metadata even though it
    // has errors (a malformed export declaration a real package
    // could not ship, but the generator must still diagnose rather
    // than crash on).
    static MetadataReference BrokenLibrary(string source, string name)
        => Compilation(name, source).ToMetadataReference();

    sealed class TestOptionsProvider(
        IReadOnlyDictionary<string, string> values)
        : AnalyzerConfigOptionsProvider
    {
        readonly AnalyzerConfigOptions options = new TestOptions(values);

        public override AnalyzerConfigOptions GlobalOptions => options;

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree)
            => options;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile)
            => options;

        sealed class TestOptions(IReadOnlyDictionary<string, string> values)
            : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, out string value)
            {
                if (values.TryGetValue(key, out var found))
                {
                    value = found;
                    return true;
                }
                value = string.Empty;
                return false;
            }
        }
    }

    static (Compilation Output, ImmutableArray<Diagnostic> Diagnostics)
        RunAutoload(
            string consumerSource = "namespace Consumer;",
            string? exclude = null,
            bool enabled = true,
            params MetadataReference[] libraries)
    {
        var values = new Dictionary<string, string>();
        if (enabled)
            values["build_property.FungeAutoload"] = "true";
        if (exclude is not null)
            values["build_property.FungeAutoloadExclude"] = exclude;
        var compilation = Compilation(
            "AutoloadConsumer_" + Guid.NewGuid().ToString("N"),
            consumerSource, libraries);
        var driver = CSharpGeneratorDriver.Create(
                new FingerprintAutoloadGenerator())
            .WithUpdatedAnalyzerConfigOptions(new TestOptionsProvider(values));
        driver.RunGeneratorsAndUpdateCompilation(
            compilation, out var output, out var diagnostics);
        return (output, diagnostics);
    }

    static List<Diagnostic> ById(
        ImmutableArray<Diagnostic> diagnostics, string id)
        => [.. diagnostics.Where(d => d.Id == id)];

    const string StubFingerprint = """
        public sealed class {0} : Esolang.Funge.IFingerprint
        {{
            public int Handprint => Esolang.Funge.FingerprintHandprint.Compute("{1}");
            public System.Collections.Generic.IReadOnlyDictionary<char, Esolang.Funge.FingerprintInstructionDefinition> Instructions
                => new System.Collections.Generic.Dictionary<char, Esolang.Funge.FingerprintInstructionDefinition>();
        }}
        """;

    static string Stub(string typeName, string name)
        => string.Format(StubFingerprint, typeName, name);

    // ---- Export embedding (FingerprintInstructionGenerator) ----

    [Test]
    public async Task Export_PublicNameConstant_Embedded()
    {
        var (output, diagnostics) = RunInstructionGenerator("""
            using Esolang.Funge;
            namespace Sample;
            public sealed partial class AlphaFingerprint : IFingerprint
            {
                public const string NAME = "ALPH";
                public int Handprint => FingerprintHandprint.Compute(NAME);
                [FingerprintInstruction('A', Description = "Does nothing.")]
                static void A() { }
            }
            """);

        await Assert.That(diagnostics
            .Where(static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        await Assert.That(GeneratedSource(output)).Contains(
            "[assembly: global::Esolang.Funge.FingerprintExportAttribute("
            + "typeof(global::Sample.AlphaFingerprint), \"ALPH\")]");
        await Assert.That(output.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
    }

    [Test]
    public async Task Export_HostAccessName_MarkedRequiresHostAccess()
    {
        var (output, _) = RunInstructionGenerator("""
            using Esolang.Funge;
            namespace Sample;
            public sealed partial class FileFingerprint : IFingerprint
            {
                public const string NAME = "FILE";
                public int Handprint => FingerprintHandprint.Compute(NAME);
                [FingerprintInstruction('A', Description = "Does nothing.")]
                static void A() { }
            }
            """);

        await Assert.That(GeneratedSource(output)).Contains(
            "\"FILE\", RequiresHostAccess = true)]");
    }

    [Test]
    public async Task Export_HandWritten_SuppressesGenerated()
    {
        var (output, _) = RunInstructionGenerator("""
            using Esolang.Funge;
            [assembly: FingerprintExport(
                typeof(Sample.AlphaFingerprint), "ALPH",
                RequiresHostAccess = true)]
            namespace Sample;
            public sealed partial class AlphaFingerprint : IFingerprint
            {
                public const string NAME = "ALPH";
                public int Handprint => FingerprintHandprint.Compute(NAME);
                [FingerprintInstruction('A', Description = "Does nothing.")]
                static void A() { }
            }
            """);

        // The hand-written declaration (with its host-access mark)
        // stands; no second, generated one is emitted.
        await Assert.That(GeneratedSource(output))
            .DoesNotContain("FingerprintExportAttribute");
    }

    [Test]
    public async Task Export_NotEligibleShapes_NotEmbedded()
    {
        var (output, _) = RunInstructionGenerator("""
            using Esolang.Funge;
            namespace Sample;
            // Internal: not constructible by a downstream consumer.
            internal sealed partial class InternalFingerprint : IFingerprint
            {
                public const string NAME = "INTN";
                public int Handprint => 0;
                [FingerprintInstruction('A', Description = "Does nothing.")]
                static void A() { }
            }
            // Generic.
            public sealed partial class GenericFingerprint<T> : IFingerprint
            {
                public const string NAME = "GENR";
                public int Handprint => 0;
                [FingerprintInstruction('A', Description = "Does nothing.")]
                static void A() { }
            }
            // No NAME constant.
            public sealed partial class NamelessFingerprint : IFingerprint
            {
                public int Handprint => 0;
                [FingerprintInstruction('A', Description = "Does nothing.")]
                static void A() { }
            }
            // Empty NAME.
            public sealed partial class EmptyNameFingerprint : IFingerprint
            {
                public const string NAME = "";
                public int Handprint => 0;
                [FingerprintInstruction('A', Description = "Does nothing.")]
                static void A() { }
            }
            // NAME is not a constant.
            public sealed partial class FieldNameFingerprint : IFingerprint
            {
                public static readonly string NAME = "FELD";
                public int Handprint => 0;
                [FingerprintInstruction('A', Description = "Does nothing.")]
                static void A() { }
            }
            // NAME is not public.
            public sealed partial class PrivateNameFingerprint : IFingerprint
            {
                const string NAME = "PRVT";
                public int Handprint => 0;
                [FingerprintInstruction('A', Description = "Does nothing.")]
                static void A() { }
            }
            // NAME is not a string.
            public sealed partial class IntNameFingerprint : IFingerprint
            {
                public const int NAME = 42;
                public int Handprint => 0;
                [FingerprintInstruction('A', Description = "Does nothing.")]
                static void A() { }
            }
            // NAME is inherited, not declared on the fingerprint.
            public class NameBase
            {
                public const string NAME = "INHR";
            }
            public sealed partial class InheritedNameFingerprint
                : NameBase, IFingerprint
            {
                public int Handprint => 0;
                [FingerprintInstruction('A', Description = "Does nothing.")]
                static void A() { }
            }
            // Does not implement IFingerprint.
            public sealed partial class NotFingerprint
            {
                public const string NAME = "NOTF";
                [FingerprintInstruction('A', Description = "Does nothing.")]
                static void A() { }
            }
            """);

        await Assert.That(GeneratedSource(output))
            .DoesNotContain("FingerprintExportAttribute");
    }

    [Test]
    public async Task Export_GlobalNamespaceAndKeywordNames_Qualified()
    {
        var (globalOutput, _) = RunInstructionGenerator("""
            using Esolang.Funge;
            public sealed partial class GlobalFingerprint : IFingerprint
            {
                public const string NAME = "GLOB";
                public int Handprint => FingerprintHandprint.Compute(NAME);
                [FingerprintInstruction('A', Description = "Does nothing.")]
                static void A() { }
            }
            """);
        await Assert.That(GeneratedSource(globalOutput)).Contains(
            "typeof(global::GlobalFingerprint), \"GLOB\"");

        var (keywordOutput, _) = RunInstructionGenerator("""
            using Esolang.Funge;
            namespace @event;
            public sealed partial class @class : IFingerprint
            {
                public const string NAME = "KEYW";
                public int Handprint => FingerprintHandprint.Compute(NAME);
                [FingerprintInstruction('A', Description = "Does nothing.")]
                static void A() { }
            }
            """);
        await Assert.That(GeneratedSource(keywordOutput)).Contains(
            "typeof(global::@event.@class), \"KEYW\"");
        await Assert.That(keywordOutput.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
    }

    [Test]
    public async Task Export_OlderAbstractionsWithoutExportAttribute_Skipped()
    {
        // A newer generator paired with an Abstractions version
        // predating FingerprintExportAttribute: the catalog
        // declaration is skipped instead of breaking the build.
        // The stub types below stand in for that older Abstractions
        // (no real reference, so the attribute type is absent).
        var compilation = CSharpCompilation.Create(
            "OlderAbstractionsConsumer",
            [CSharpSyntaxTree.ParseText("""
                namespace Esolang.Funge
                {
                    public interface IFingerprint
                    {
                        int Handprint { get; }
                        System.Collections.Generic.IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions { get; }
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
                        System.Func<object, System.Threading.Tasks.ValueTask> handler,
                        FingerprintInstructionDescriptor descriptor)
                    {
                    }
                }
                namespace Sample
                {
                    public sealed partial class AlphaFingerprint
                        : Esolang.Funge.IFingerprint
                    {
                        public const string NAME = "ALPH";
                        public int Handprint => 0;
                        [Esolang.Funge.FingerprintInstruction('A',
                            Description = "Does nothing.")]
                        static void A() { }
                    }
                }
                """)],
            References().Where(static reference =>
                !reference.Display!.Contains("Abstractions")),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driver = CSharpGeneratorDriver.Create(
            new FingerprintInstructionGenerator());
        driver.RunGeneratorsAndUpdateCompilation(
            compilation, out var output, out var diagnostics);

        await Assert.That(diagnostics
            .Where(static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        await Assert.That(GeneratedSource(output))
            .DoesNotContain("FingerprintExportAttribute");
        await Assert.That(GeneratedSource(output)).Contains("Instructions");
    }

    // ---- Autoload discovery (FingerprintAutoloadGenerator) ----

    static string SampleLibrarySource => $$"""
        using Esolang.Funge;
        [assembly: FingerprintExport(typeof(Sample.AlphaFingerprint), "ALPH")]
        [assembly: FingerprintExport(typeof(Sample.HostFingerprint), "HOST",
            RequiresHostAccess = true)]
        [assembly: FingerprintExport(typeof(Sample.Outer.NestedFingerprint), "NEST")]
        namespace Sample;
        {{Stub("AlphaFingerprint", "ALPH")}}
        public sealed class HostFingerprint : IFingerprint, System.IDisposable
        {
            public bool Disposed { get; private set; }
            public int DisposeCount { get; private set; }
            public int Handprint => FingerprintHandprint.Compute("HOST");
            public System.Collections.Generic.IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions
                => new System.Collections.Generic.Dictionary<char, FingerprintInstructionDefinition>();
            public void Dispose()
            {
                Disposed = true;
                DisposeCount++;
            }
        }
        public static class Outer
        {
            {{Stub("NestedFingerprint", "NEST")}}
        }
        """;

    [Test]
    public async Task Autoload_DiscoversDeclaredOnly_AndReportsInfo()
    {
        var library = Library(SampleLibrarySource, "SampleLibrary", out _);
        // An undeclared fingerprint type in the consumer itself is
        // never scanned for (declaration-based discovery only).
        var (output, diagnostics) = RunAutoload(
            consumerSource: $$"""
                namespace Consumer;
                {{Stub("UndeclaredFingerprint", "UNDC")}}
                """,
            libraries: library);

        var info = ById(diagnostics, "FG0024");
        await Assert.That(info.Count).IsEqualTo(1);
        await Assert.That(info[0].Severity).IsEqualTo(DiagnosticSeverity.Info);
        // NULL comes from the Abstractions reference; sorted by name.
        await Assert.That(info[0].GetMessage()).Contains(
            "registers ALPH, HOST, NEST, NULL");
        await Assert.That(info[0].GetMessage()).Contains(
            "CreateSandboxSafe excludes host-access fingerprints: HOST");
        var generated = GeneratedSource(output);
        await Assert.That(generated).Contains("AutoLoadFingerprintCollection");
        await Assert.That(generated).Contains("new global::Sample.AlphaFingerprint()");
        await Assert.That(generated).Contains("new global::Sample.Outer.NestedFingerprint()");
        await Assert.That(generated).Contains("new global::Esolang.Funge.NullFingerprint()");
        await Assert.That(generated).DoesNotContain("UndeclaredFingerprint");
        await Assert.That(output.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
    }

    [Test]
    public async Task Autoload_GeneratedCollection_FreshInstancesAndDispose()
    {
        var library = Library(SampleLibrarySource, "SampleLibraryRun", out var image);
        var (output, _) = RunAutoload(libraries: library);

        using var stream = new MemoryStream();
        var emit = output.Emit(stream);
        await Assert.That(emit.Success).IsTrue().Because(string.Join(
            "\n", emit.Diagnostics
                .Where(static d => d.Severity == DiagnosticSeverity.Error)));
        // Load from files in one directory so the consumer's
        // reference to the library assembly resolves by probing.
        var directory = Directory.CreateDirectory(Path.Combine(
            Path.GetTempPath(),
            "funge-autoload-test-" + Guid.NewGuid().ToString("N")));
        File.WriteAllBytes(
            Path.Combine(directory.FullName, "SampleLibraryRun.dll"), image);
        var consumerPath = Path.Combine(
            directory.FullName, output.AssemblyName + ".dll");
        File.WriteAllBytes(consumerPath, stream.ToArray());
        var consumer = System.Reflection.Assembly.LoadFrom(consumerPath);
        var collectionType = consumer.GetType(
            "Esolang.Funge.Fingerprints.Autoload.AutoLoadFingerprintCollection")!;
        var createAll = collectionType.GetMethod("CreateAll")!;
        var createSandboxSafe = collectionType.GetMethod("CreateSandboxSafe")!;

        var all = (IReadOnlyList<IFingerprint>)createAll.Invoke(null, null)!;
        var allAgain = (IReadOnlyList<IFingerprint>)createAll.Invoke(null, null)!;
        var safe = (IReadOnlyList<IFingerprint>)createSandboxSafe.Invoke(null, null)!;
        await Assert.That(all.Count).IsEqualTo(4);
        await Assert.That(safe.Count).IsEqualTo(3);
        await Assert.That(all.Select(static f => f.Handprint).OrderBy(static h => h))
            .IsEquivalentTo(new[]
            {
                FingerprintHandprint.Compute("ALPH"),
                FingerprintHandprint.Compute("HOST"),
                FingerprintHandprint.Compute("NEST"),
                FingerprintHandprint.Compute("NULL"),
            }.OrderBy(static h => h), CollectionOrdering.Matching);
        await Assert.That(safe.Select(static f => f.Handprint))
            .DoesNotContain(FingerprintHandprint.Compute("HOST"));
        // Fresh instances per call: no shared fingerprint state.
        for (var i = 0; i < all.Count; i++)
            await Assert.That(ReferenceEquals(all[i], allAgain[i])).IsFalse();
        // Indexer and enumeration agree with Count.
        await Assert.That(all[0]).IsEqualTo(all.First());
        await Assert.That(((System.Collections.IEnumerable)all)
            .Cast<object>().Count()).IsEqualTo(4);

        var host = all.Single(static f =>
            f.Handprint == FingerprintHandprint.Compute("HOST"));
        var disposable = (IDisposable)all;
        disposable.Dispose();
        disposable.Dispose();
        await Assert.That((bool)host.GetType().GetProperty("Disposed")!
            .GetValue(host)!).IsTrue();
        // The second Dispose is a no-op for members.
        await Assert.That(host.GetType().GetProperty("DisposeCount")!
            .GetValue(host)).IsEqualTo(1);
        ((IDisposable)allAgain).Dispose();
        ((IDisposable)safe).Dispose();
    }

    [Test]
    public async Task Autoload_Disabled_GeneratesNothing()
    {
        var library = Library(SampleLibrarySource, "SampleLibraryOff", out _);
        var (output, diagnostics) = RunAutoload(
            enabled: false, libraries: library);

        await Assert.That(diagnostics.Length).IsEqualTo(0);
        await Assert.That(GeneratedSource(output))
            .DoesNotContain("AutoLoadFingerprintCollection");
    }

    [Test]
    public async Task Autoload_Exclude_DropsNamesCaseInsensitively()
    {
        var library = Library(SampleLibrarySource, "SampleLibraryExcl", out _);
        var (output, diagnostics) = RunAutoload(
            exclude: "host, ALPH;; ", libraries: library);

        var info = ById(diagnostics, "FG0024");
        await Assert.That(info[0].GetMessage()).Contains("registers NEST, NULL");
        await Assert.That(info[0].GetMessage()).Contains(
            "excludes host-access fingerprints: (none)");
        await Assert.That(ById(diagnostics, "FG0027")).IsEmpty();
        var generated = GeneratedSource(output);
        await Assert.That(generated).DoesNotContain("AlphaFingerprint");
        await Assert.That(generated).DoesNotContain("HostFingerprint");
    }

    [Test]
    public async Task Autoload_ExcludeUnknown_WarnsFG0027()
    {
        var library = Library(SampleLibrarySource, "SampleLibraryUnk", out _);
        var (_, diagnostics) = RunAutoload(
            exclude: "NOPE", libraries: library);

        var warning = ById(diagnostics, "FG0027");
        await Assert.That(warning.Count).IsEqualTo(1);
        await Assert.That(warning[0].Severity)
            .IsEqualTo(DiagnosticSeverity.Warning);
        await Assert.That(warning[0].GetMessage()).Contains("'NOPE'");
        await Assert.That(warning[0].GetMessage()).Contains(
            "discovered: ALPH, HOST, NEST, NULL");
        // A warning does not block generation.
        await Assert.That(ById(diagnostics, "FG0024").Count).IsEqualTo(1);
    }

    [Test]
    public async Task Autoload_ExcludeEverything_EmptyCollection()
    {
        var library = Library(SampleLibrarySource, "SampleLibraryNone", out _);
        var (output, diagnostics) = RunAutoload(
            exclude: "ALPH;HOST;NEST;NULL", libraries: library);

        var info = ById(diagnostics, "FG0024");
        await Assert.That(info[0].GetMessage()).Contains("registers (none)");
        await Assert.That(output.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
    }

    [Test]
    public async Task Autoload_OwnAssemblyHandWrittenExport_Discovered()
    {
        var (output, diagnostics) = RunAutoload(consumerSource: $$"""
            using Esolang.Funge;
            [assembly: FingerprintExport(typeof(Consumer.OwnFingerprint), "OWNF")]
            namespace Consumer;
            {{Stub("OwnFingerprint", "OWNF")}}
            """);

        var info = ById(diagnostics, "FG0024");
        await Assert.That(info[0].GetMessage()).Contains("registers NULL, OWNF");
        await Assert.That(GeneratedSource(output))
            .Contains("new global::Consumer.OwnFingerprint()");
    }

    [Test]
    public async Task Autoload_DuplicateHandprint_ErrorFG0025()
    {
        var library = Library($$"""
            using Esolang.Funge;
            [assembly: FingerprintExport(typeof(Sample.FirstFingerprint), "DUPE")]
            [assembly: FingerprintExport(typeof(Sample.SecondFingerprint), "DUPE")]
            namespace Sample;
            {{Stub("FirstFingerprint", "DUPE")}}
            {{Stub("SecondFingerprint", "DUPE")}}
            """, "DupeLibrary", out _);
        var (output, diagnostics) = RunAutoload(libraries: library);

        var error = ById(diagnostics, "FG0025");
        await Assert.That(error.Count).IsEqualTo(1);
        await Assert.That(error[0].Severity).IsEqualTo(DiagnosticSeverity.Error);
        await Assert.That(error[0].GetMessage()).Contains("Sample.FirstFingerprint");
        await Assert.That(error[0].GetMessage()).Contains("Sample.SecondFingerprint");
        await Assert.That(GeneratedSource(output))
            .DoesNotContain("AutoLoadFingerprintCollection");

        // Excluding the shared name drops both and resolves it.
        var (excludedOutput, excludedDiagnostics) = RunAutoload(
            exclude: "DUPE", libraries: library);
        await Assert.That(ById(excludedDiagnostics, "FG0025")).IsEmpty();
        await Assert.That(GeneratedSource(excludedOutput))
            .Contains("AutoLoadFingerprintCollection");
    }

    [Test]
    public async Task Autoload_DuplicateHandprintDifferentNames_ErrorFG0025()
    {
        // "XDUPE" shifts past 32 bits and lands on the "DUPE"
        // handprint; the duplicate is by handprint, not by name.
        var library = Library($$"""
            using Esolang.Funge;
            [assembly: FingerprintExport(typeof(Sample.FirstFingerprint), "DUPE")]
            [assembly: FingerprintExport(typeof(Sample.SecondFingerprint), "XDUPE")]
            namespace Sample;
            {{Stub("FirstFingerprint", "DUPE")}}
            {{Stub("SecondFingerprint", "XDUPE")}}
            """, "DupeLibrary2", out _);
        var (_, diagnostics) = RunAutoload(libraries: library);
        await Assert.That(ById(diagnostics, "FG0025").Count).IsEqualTo(1);

        // Excluding only one of the two names keeps the other.
        var (output, excludedDiagnostics) = RunAutoload(
            exclude: "XDUPE", libraries: library);
        await Assert.That(ById(excludedDiagnostics, "FG0025")).IsEmpty();
        await Assert.That(ById(excludedDiagnostics, "FG0024")[0].GetMessage())
            .Contains("registers DUPE, NULL");
        await Assert.That(GeneratedSource(output))
            .Contains("new global::Sample.FirstFingerprint()");
    }

    [Test]
    [Arguments("unresolved", "the declared type could not be resolved")]
    [Arguments("empty-name", "the declared name is null, empty, or padded")]
    [Arguments("null-name", "the declared name is null, empty, or padded")]
    [Arguments("not-fingerprint", "does not implement Esolang.Funge.IFingerprint")]
    [Arguments("abstract", "the declared type is abstract or static")]
    [Arguments("generic", "the declared type is generic")]
    [Arguments("constructed-generic", "the declared type is generic")]
    [Arguments("internal", "the declared type is not accessible")]
    [Arguments("required-ctor", "no accessible constructor")]
    [Arguments("private-ctor", "no accessible constructor")]
    [Arguments("padded-name", "the declared name is null, empty, or padded")]
    [Arguments("array-type", "the declared type is not a named type")]
    [Arguments("no-args", "the declared type could not be resolved")]
    [Arguments("one-arg", "the declared type could not be resolved")]
    public async Task Autoload_InvalidExport_ErrorFG0026(
        string shape, string problem)
    {
        var source = shape switch
        {
            "unresolved" => """
                using Esolang.Funge;
                [assembly: FingerprintExport(typeof(Sample.Missing), "MISS")]
                namespace Sample;
                """,
            "empty-name" => $$"""
                using Esolang.Funge;
                [assembly: FingerprintExport(typeof(Sample.AlphaFingerprint), "")]
                namespace Sample;
                {{Stub("AlphaFingerprint", "ALPH")}}
                """,
            "null-name" => $$"""
                using Esolang.Funge;
                [assembly: FingerprintExport(typeof(Sample.AlphaFingerprint), null!)]
                namespace Sample;
                {{Stub("AlphaFingerprint", "ALPH")}}
                """,
            "not-fingerprint" => """
                using Esolang.Funge;
                [assembly: FingerprintExport(typeof(Sample.Plain), "PLAN")]
                namespace Sample;
                public sealed class Plain { }
                """,
            "abstract" => """
                using Esolang.Funge;
                [assembly: FingerprintExport(typeof(Sample.AbstractFingerprint), "ABST")]
                namespace Sample;
                public abstract class AbstractFingerprint : IFingerprint
                {
                    public abstract int Handprint { get; }
                    public abstract System.Collections.Generic.IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions { get; }
                }
                """,
            "generic" => """
                using Esolang.Funge;
                [assembly: FingerprintExport(typeof(Sample.GenericFingerprint<>), "GENR")]
                namespace Sample;
                public sealed class GenericFingerprint<T> : IFingerprint
                {
                    public int Handprint => 0;
                    public System.Collections.Generic.IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions
                        => new System.Collections.Generic.Dictionary<char, FingerprintInstructionDefinition>();
                }
                """,
            "constructed-generic" => """
                using Esolang.Funge;
                [assembly: FingerprintExport(typeof(Sample.GenericFingerprint<int>), "GENR")]
                namespace Sample;
                public sealed class GenericFingerprint<T> : IFingerprint
                {
                    public int Handprint => 0;
                    public System.Collections.Generic.IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions
                        => new System.Collections.Generic.Dictionary<char, FingerprintInstructionDefinition>();
                }
                """,
            "internal" => $$"""
                using Esolang.Funge;
                [assembly: FingerprintExport(typeof(Sample.InternalFingerprint), "INTN")]
                namespace Sample;
                internal sealed class InternalFingerprint : IFingerprint
                {
                    public int Handprint => 0;
                    public System.Collections.Generic.IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions
                        => new System.Collections.Generic.Dictionary<char, FingerprintInstructionDefinition>();
                }
                """,
            "required-ctor" => """
                using Esolang.Funge;
                [assembly: FingerprintExport(typeof(Sample.NeedyFingerprint), "NEED")]
                namespace Sample;
                public sealed class NeedyFingerprint(string name) : IFingerprint
                {
                    public int Handprint => FingerprintHandprint.Compute(name);
                    public System.Collections.Generic.IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions
                        => new System.Collections.Generic.Dictionary<char, FingerprintInstructionDefinition>();
                }
                """,
            "private-ctor" => """
                using Esolang.Funge;
                [assembly: FingerprintExport(typeof(Sample.ShyFingerprint), "SHYF")]
                namespace Sample;
                public sealed class ShyFingerprint : IFingerprint
                {
                    ShyFingerprint() { }
                    public int Handprint => 0;
                    public System.Collections.Generic.IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions
                        => new System.Collections.Generic.Dictionary<char, FingerprintInstructionDefinition>();
                }
                """,
            "padded-name" => $$"""
                using Esolang.Funge;
                [assembly: FingerprintExport(typeof(Sample.AlphaFingerprint), " ALPH ")]
                namespace Sample;
                {{Stub("AlphaFingerprint", "ALPH")}}
                """,
            "array-type" => """
                using Esolang.Funge;
                [assembly: FingerprintExport(typeof(int[]), "ARRY")]
                namespace Sample;
                """,
            "no-args" => """
                using Esolang.Funge;
                [assembly: FingerprintExport]
                namespace Sample;
                """,
            _ => $$"""
                using Esolang.Funge;
                [assembly: FingerprintExport(typeof(Sample.AlphaFingerprint))]
                namespace Sample;
                {{Stub("AlphaFingerprint", "ALPH")}}
                """,
        };
        var library = BrokenLibrary(
            source, "BrokenLibrary_" + shape.Replace('-', '_'));
        var (output, diagnostics) = RunAutoload(libraries: library);

        var error = ById(diagnostics, "FG0026");
        await Assert.That(error.Count).IsEqualTo(1);
        await Assert.That(error[0].Severity).IsEqualTo(DiagnosticSeverity.Error);
        await Assert.That(error[0].GetMessage()).Contains(problem);
        await Assert.That(GeneratedSource(output))
            .DoesNotContain("AutoLoadFingerprintCollection");
    }

    [Test]
    public async Task Autoload_InvalidExportExcluded_NoError()
    {
        // Exclusion applies before validation, so dropping a broken
        // declaration by name is a working remedy.
        var library = BrokenLibrary("""
            using Esolang.Funge;
            [assembly: FingerprintExport(typeof(Sample.Plain), "PLAN")]
            namespace Sample;
            public sealed class Plain { }
            """, "BrokenLibraryExcluded");
        var (output, diagnostics) = RunAutoload(
            exclude: "PLAN", libraries: library);

        await Assert.That(ById(diagnostics, "FG0026")).IsEmpty();
        await Assert.That(GeneratedSource(output))
            .Contains("AutoLoadFingerprintCollection");
    }

    [Test]
    public async Task Autoload_WithoutAbstractionsReference_DiagnosedFG0026()
    {
        // FungeAutoload=true set solution-wide, in a project that
        // does not reference Abstractions: diagnose instead of
        // emitting a collection that cannot name IFingerprint.
        var compilation = CSharpCompilation.Create(
            "NoAbstractionsConsumer",
            [CSharpSyntaxTree.ParseText("namespace Consumer;")],
            References().Where(static reference =>
                !reference.Display!.Contains("Abstractions")),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driver = CSharpGeneratorDriver.Create(
                new FingerprintAutoloadGenerator())
            .WithUpdatedAnalyzerConfigOptions(new TestOptionsProvider(
                new Dictionary<string, string>
                {
                    ["build_property.FungeAutoload"] = "true",
                }));
        driver.RunGeneratorsAndUpdateCompilation(
            compilation, out var output, out var diagnostics);

        var error = ById(diagnostics, "FG0026");
        await Assert.That(error.Count).IsEqualTo(1);
        await Assert.That(error[0].GetMessage()).Contains(
            "Esolang.Funge.Abstractions is not referenced");
        await Assert.That(GeneratedSource(output))
            .DoesNotContain("AutoLoadFingerprintCollection");
    }

    [Test]
    public async Task Autoload_KeywordNames_Qualified()
    {
        var library = Library($$"""
            using Esolang.Funge;
            [assembly: FingerprintExport(typeof(@event.@class), "KEYW")]
            namespace @event;
            {{Stub("@class", "KEYW")}}
            """, "KeywordLibrary", out _);
        var (output, diagnostics) = RunAutoload(libraries: library);

        await Assert.That(ById(diagnostics, "FG0024")[0].GetMessage())
            .Contains("registers KEYW, NULL");
        await Assert.That(GeneratedSource(output))
            .Contains("new global::@event.@class()");
        await Assert.That(output.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
    }
}
