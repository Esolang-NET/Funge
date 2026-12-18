using Basic.Reference.Assemblies;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using System.Collections.Immutable;
using System.IO.Pipelines;
using System.Reflection;
using System.Text;

namespace Esolang.Funge.Generator.Tests;

// Coverage for generator paths the main test class does not reach:
// diagnostics, signature binding edges, containing-type shapes, and
// regressions for defects found by the generated-code probe.
public class MethodGeneratorCoverageTests
{
    const int Timeout = 1000 * 30;

    static int AssemblySequence;

    readonly Compilation baseCompilation = default!;

    public MethodGeneratorCoverageTests()
    {
        IEnumerable<PortableExecutableReference> references =
#if NET11_0_OR_GREATER
            Net110.References.All;
#elif NET10_0_OR_GREATER
            Net100.References.All;
#elif NET472_OR_GREATER
            Net472.References.All;
#else
            throw new InvalidOperationException("Unsupported target framework for generator tests.");
#endif
        var referenceList = references.ToList();
        void AddReferenceIfMissing(string assemblyName, string location)
        {
            if (!referenceList.Any(r => string.Equals(
                    Path.GetFileNameWithoutExtension(r.FilePath), assemblyName, StringComparison.OrdinalIgnoreCase))
                && !string.IsNullOrWhiteSpace(location))
            {
                referenceList.Add(MetadataReference.CreateFromFile(location));
            }
        }
        AddReferenceIfMissing("System.IO.Pipelines", typeof(PipeReader).Assembly.Location);
        AddReferenceIfMissing("Microsoft.Extensions.Logging.Abstractions",
            typeof(Microsoft.Extensions.Logging.ILogger).Assembly.Location);
        referenceList.Add(MetadataReference.CreateFromFile(typeof(IFingerprint).Assembly.Location));
#if !NET
        AddReferenceIfMissing("System.Memory", typeof(Memory<>).Assembly.Location);
        referenceList.Add(MetadataReference.CreateFromFile(typeof(ValueTask).Assembly.Location));
        referenceList.Add(MetadataReference.CreateFromFile(typeof(IAsyncEnumerable<>).Assembly.Location));
#endif
        baseCompilation = CSharpCompilation.Create("generatortest",
            references: referenceList,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    GeneratorDriver RunGenerators(
        string source,
        out Compilation outputCompilation,
        out ImmutableArray<Diagnostic> diagnostics,
        IEnumerable<(string path, string content)>? additionalFiles = null,
        LanguageVersion languageVersion = LanguageVersion.CSharp11,
        bool includeFungeAbstractionsReference = true,
        AnalyzerConfigOptionsProvider? analyzerConfigOptions = null,
        CancellationToken cancellationToken = default)
    {
        var parseOptions = new CSharpParseOptions(languageVersion);
        var driver = CSharpGeneratorDriver.Create(
            generators: [new MethodGenerator().AsSourceGenerator()],
            additionalTexts: additionalFiles?.Select(f =>
                (AdditionalText)new CoverageTestAdditionalText(f.path, f.content)) ?? [],
            driverOptions: new GeneratorDriverOptions(default, trackIncrementalGeneratorSteps: true))
            .WithUpdatedParseOptions(parseOptions);
        if (analyzerConfigOptions is not null)
            driver = driver.WithUpdatedAnalyzerConfigOptions(analyzerConfigOptions);
        var compilation = (includeFungeAbstractionsReference
                ? baseCompilation
                : baseCompilation.RemoveReferences(baseCompilation.References.Where(static reference =>
                    string.Equals(reference.Display, typeof(IFingerprint).Assembly.Location, StringComparison.OrdinalIgnoreCase))))
            .WithAssemblyName($"generatortest_{Interlocked.Increment(ref AssemblySequence)}")
            .AddSyntaxTrees(CSharpSyntaxTree.ParseText(source, parseOptions, path: "input.cs",
                encoding: Encoding.UTF8, cancellationToken: cancellationToken));
        return driver.RunGeneratorsAndUpdateCompilation(
            compilation, out outputCompilation, out diagnostics, cancellationToken);
    }

    static string GeneratedText(Compilation compilation)
        => string.Join("\n", compilation.SyntaxTrees.Select(static t => t.ToString()));

    static async Task<System.Reflection.Assembly> EmitAsync(Compilation compilation, CancellationToken cancellationToken)
    {
        using var ms = new MemoryStream();
        var result = compilation.Emit(ms, cancellationToken: cancellationToken);
        await Assert.That(result.Success).IsTrue().Because(string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        ms.Seek(0, SeekOrigin.Begin);
#if NET48
        return System.Reflection.Assembly.Load(ms.ToArray());
#else
        var ctx = new System.Runtime.Loader.AssemblyLoadContext(
            $"{nameof(MethodGeneratorCoverageTests)}_{compilation.AssemblyName}",
            isCollectible: true);
        return ctx.LoadFromStream(ms);
#endif
    }

    [Test]
    [Timeout(Timeout)]
    public async Task NoAttributedMethods_GeneratesNothing(CancellationToken cancellationToken)
    {
        RunGenerators("namespace TestProject; partial class TestClass { public void Run() { } }",
            out var comp, out var diag, cancellationToken: cancellationToken);
        await Assert.That(diag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        await Assert.That(GeneratedText(comp)).DoesNotContain("FungeRuntime");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task LanguageVersionTooLow_ReportsFG0005(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            namespace TestProject
            {
                partial class TestClass
                {
                    [GenerateFungeMethod(InlineSource = "@")]
                    partial void Run();
                }
            }
            """;
        RunGenerators(source, out _, out var diag,
            languageVersion: LanguageVersion.CSharp7_3, cancellationToken: cancellationToken);
        await Assert.That(diag).Contains(d => d.Id == "FG0005");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task LanguageVersionDefault_Generates(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            namespace TestProject;
            partial class TestClass
            {
                [GenerateFungeMethod(InlineSource = "@")]
                public static partial void Run();
            }
            """;
        RunGenerators(source, out var comp, out var diag,
            languageVersion: LanguageVersion.Default, cancellationToken: cancellationToken);
        await Assert.That(diag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        await Assert.That(GeneratedText(comp)).Contains("FungeRuntime");
        // Default is normalized to a concrete version by the parse
        // options; Latest exercises the symbolic-version arm.
        RunGenerators(source, out comp, out diag,
            languageVersion: LanguageVersion.Latest, cancellationToken: cancellationToken);
        await Assert.That(diag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        await Assert.That(GeneratedText(comp)).Contains("FungeRuntime");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task InvalidSourcePath_ReportsFG0001(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            namespace TestProject;
            partial class TestClass
            {
                [GenerateFungeMethod]
                public static partial void Run();

                [GenerateFungeMethod(InlineSource = "")]
                public static partial void RunEmpty();
            }
            """;
        RunGenerators(source, out _, out var diag, cancellationToken: cancellationToken);
        await Assert.That(diag.Count(d => d.Id == "FG0001")).IsEqualTo(2);
    }

    [Test]
    [Timeout(Timeout)]
    public async Task DuplicateParameters_ReportFG0006(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            using System.IO;
            using System.Threading;
            using Microsoft.Extensions.Logging;
            namespace TestProject;
            partial class TestClass
            {
                [GenerateFungeMethod(InlineSource = "@")]
                public static partial void DuplicateOutput(TextWriter a, TextWriter b);

                [GenerateFungeMethod(InlineSource = "@")]
                public static partial void DuplicateToken(CancellationToken a, CancellationToken b);

                [GenerateFungeMethod(InlineSource = "@")]
                public static partial void DuplicateLogger(ILogger a, ILogger b);

                [GenerateFungeMethod(InlineSource = "@")]
                public static partial void DuplicateArgs(string[] args1, string[] args2);

                [GenerateFungeMethod(InlineSource = "@")]
                public static partial void DuplicateEnvs(string[] envs1, string[] envs2);
            }
            """;
        RunGenerators(source, out _, out var diag, cancellationToken: cancellationToken);
        await Assert.That(diag.Count(d => d.Id == "FG0006")).IsEqualTo(5);
    }

    [Test]
    [Timeout(Timeout)]
    public async Task UnhandledParameters_ReportFG0003(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            using System.Collections.Generic;
            namespace TestProject;
            partial class TestClass
            {
                [GenerateFungeMethod(InlineSource = "@")]
                public static partial void IntParameter(int value);

                [GenerateFungeMethod(InlineSource = "@")]
                public static partial void StringArrayParameter(string[] values);

                [GenerateFungeMethod(InlineSource = "@")]
                public static partial void IntEnumerableParameter(IEnumerable<int> args);
            }
            """;
        RunGenerators(source, out _, out var diag, cancellationToken: cancellationToken);
        await Assert.That(diag.Count(d => d.Id == "FG0003")).IsEqualTo(3);
    }

    [Test]
    [Timeout(Timeout)]
    public async Task ArgsAndEnvsEnumerableString_Bind(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            using System.Collections.Generic;
            namespace TestProject;
            partial class TestClass
            {
                [GenerateFungeMethod(InlineSource = "0yn@")]
                public static partial void Run(IEnumerable<string> args, IEnumerable<string> envs);
            }
            """;
        RunGenerators(source, out var comp, out var diag, cancellationToken: cancellationToken);
        await Assert.That(diag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        await Assert.That(GeneratedText(comp)).Contains("args, envs");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task RequiredInput_ReportsFG0009(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            namespace TestProject;
            partial class TestClass
            {
                [GenerateFungeMethod(InlineSource = "~@")]
                public static partial void Run();
            }
            """;
        RunGenerators(source, out _, out var diag, cancellationToken: cancellationToken);
        await Assert.That(diag).Contains(d => d.Id == "FG0009");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task RequiredOutput_ReportsFG0008AsInfo(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            namespace TestProject;
            partial class TestClass
            {
                [GenerateFungeMethod(InlineSource = "89*,@")]
                public static partial void Run();
            }
            """;
        RunGenerators(source, out _, out var diag, cancellationToken: cancellationToken);
        var matches = diag.Where(d => d.Id == "FG0008").ToArray();
        await Assert.That(matches.Length).IsEqualTo(1);
        await Assert.That(matches[0].Severity).IsEqualTo(DiagnosticSeverity.Info);
        await Assert.That(diag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
    }

    [Test]
    [Timeout(Timeout)]
    public async Task UnusedInput_ReportsFG0010AsHidden(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            namespace TestProject;
            partial class TestClass
            {
                [GenerateFungeMethod(InlineSource = "@")]
                public static partial void Run(string input);
            }
            """;
        RunGenerators(source, out _, out var diag, cancellationToken: cancellationToken);
        var matches = diag.Where(d => d.Id == "FG0010").ToArray();
        await Assert.That(matches.Length).IsEqualTo(1);
        await Assert.That(matches[0].Severity).IsEqualTo(DiagnosticSeverity.Hidden);
        await Assert.That(diag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
    }

    [Test]
    [Timeout(Timeout)]
    public async Task FingerprintsProviderWithoutAbstractions_ReportsFG0012(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            namespace TestProject;
            partial class TestClass
            {
                public static object GetFingerprints() => new object();

                [GenerateFungeMethod(InlineSource = "@", FingerprintsProvider = "GetFingerprints")]
                public static partial void Run();
            }
            """;
        RunGenerators(source, out _, out var diag,
            includeFungeAbstractionsReference: false, cancellationToken: cancellationToken);
        await Assert.That(diag).Contains(d => d.Id == "FG0012");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task FingerprintsProviderInstanceMemberInStaticContext_ReportsFG0012(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            using System.Collections.Generic;
            namespace TestProject;
            partial class TestClass
            {
                public IEnumerable<IFingerprint> GetFingerprints() => System.Array.Empty<IFingerprint>();
                public IEnumerable<IFingerprint> Fingerprints => System.Array.Empty<IFingerprint>();

                [GenerateFungeMethod(InlineSource = "@", FingerprintsProvider = "GetFingerprints")]
                public static partial void RunMethod();

                [GenerateFungeMethod(InlineSource = "@", FingerprintsProvider = "Fingerprints")]
                public static partial void RunProperty();
            }
            """;
        RunGenerators(source, out _, out var diag, cancellationToken: cancellationToken);
        await Assert.That(diag.Count(d => d.Id == "FG0012")).IsEqualTo(2);
    }

    [Test]
    [Timeout(Timeout)]
    public async Task ContainingTypeShapes_GenerateAndRun(CancellationToken cancellationToken)
    {
        var source = """
            using Esolang.Funge;
            namespace TestProject
            {
            public partial struct StructProbe
            {
                [GenerateFungeMethod(InlineSource = "89*,@")]
                public partial string Run();
            }
            public partial record struct RecordStructProbe
            {
                [GenerateFungeMethod(InlineSource = "89*,@")]
                public partial string Run();
            }
            public partial record RecordProbe
            {
                [GenerateFungeMethod(InlineSource = "89*,@")]
                public partial string Run();
            }
            public static partial class GenericProbe<T>
            {
                [GenerateFungeMethod(InlineSource = "89*,@")]
                public static partial string Run();
            }
            public static partial class OuterProbe
            {
                public static partial class Inner
                {
                    [GenerateFungeMethod(InlineSource = "89*,@")]
                    public static partial string Run();
                }
            }
            public static partial class GenericMethodProbe
            {
                [GenerateFungeMethod(InlineSource = "89*,@")]
                public static partial string Run<T>();
            }
            }
            """;
        // net472 reference assemblies lack IsExternalInit (records).
        source += "\nnamespace System.Runtime.CompilerServices { internal static class IsExternalInit { } }";
#if NET
        // Default interface implementation is unsupported on net48.
        source += "\nnamespace TestProject { public partial interface IProbe { [Esolang.Funge.GenerateFungeMethod(InlineSource = \"89*,@\")] public partial string Run(); } public sealed class InterfaceProbe : IProbe { } }";
#endif
        RunGenerators(source, out var comp, out var diag, cancellationToken: cancellationToken);
        await Assert.That(diag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();

        var asm = await EmitAsync(comp, cancellationToken);
        await Assert.That(asm.GetType("TestProject.StructProbe")!.GetMethod("Run")!
            .Invoke(Activator.CreateInstance(asm.GetType("TestProject.StructProbe")!), null)).IsEqualTo("H");
        await Assert.That(asm.GetType("TestProject.RecordStructProbe")!.GetMethod("Run")!
            .Invoke(Activator.CreateInstance(asm.GetType("TestProject.RecordStructProbe")!), null)).IsEqualTo("H");
        await Assert.That(asm.GetType("TestProject.RecordProbe")!.GetMethod("Run")!
            .Invoke(Activator.CreateInstance(asm.GetType("TestProject.RecordProbe")!), null)).IsEqualTo("H");
#if NET
        await Assert.That(asm.GetType("TestProject.IProbe")!.GetMethod("Run")!
            .Invoke(Activator.CreateInstance(asm.GetType("TestProject.InterfaceProbe")!), null)).IsEqualTo("H");
#endif
        await Assert.That(asm.GetType("TestProject.GenericProbe`1")!.MakeGenericType(typeof(int))
            .GetMethod("Run")!.Invoke(null, null)).IsEqualTo("H");
        await Assert.That(asm.GetType("TestProject.OuterProbe+Inner")!.GetMethod("Run")!
            .Invoke(null, null)).IsEqualTo("H");
        await Assert.That(asm.GetType("TestProject.GenericMethodProbe")!.GetMethod("Run")!
            .MakeGenericMethod(typeof(int)).Invoke(null, null)).IsEqualTo("H");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task StaticFingerprintsProviderQualification(CancellationToken cancellationToken)
    {
        const string globalSource = """
            using Esolang.Funge;
            using System.Collections.Generic;
            public static partial class GlobalProbe
            {
                public static IEnumerable<IFingerprint> GetFingerprints() => System.Array.Empty<IFingerprint>();

                [GenerateFungeMethod(InlineSource = "@", FingerprintsProvider = "GetFingerprints")]
                public static partial void Run();
            }
            """;
        RunGenerators(globalSource, out var globalComp, out var globalDiag, cancellationToken: cancellationToken);
        await Assert.That(globalDiag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        await Assert.That(GeneratedText(globalComp)).Contains("global::GlobalProbe.GetFingerprints()");

        const string nestedSource = """
            using Esolang.Funge;
            using System.Collections.Generic;
            namespace TestProject;
            public static partial class OuterProbe
            {
                public static partial class Inner
                {
                    public static IEnumerable<IFingerprint> GetFingerprints() => System.Array.Empty<IFingerprint>();

                    [GenerateFungeMethod(InlineSource = "@", FingerprintsProvider = "GetFingerprints")]
                    public static partial void Run();
                }
            }
            public static partial class GenericProbe<T>
            {
                public static IEnumerable<IFingerprint> GetFingerprints() => System.Array.Empty<IFingerprint>();

                [GenerateFungeMethod(InlineSource = "@", FingerprintsProvider = "GetFingerprints")]
                public static partial void Run();
            }
            """;
        RunGenerators(nestedSource, out var nestedComp, out var nestedDiag, cancellationToken: cancellationToken);
        await Assert.That(nestedDiag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        await Assert.That(GeneratedText(nestedComp))
            .Contains("global::TestProject.OuterProbe.Inner.GetFingerprints()");
        await Assert.That(GeneratedText(nestedComp))
            .Contains("global::TestProject.GenericProbe<T>.GetFingerprints()");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task AccessibilityShapes_Generate(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            namespace TestProject;
            public partial class TestClass
            {
                [GenerateFungeMethod(InlineSource = "@")]
                public partial void RunPublic();

                [GenerateFungeMethod(InlineSource = "@")]
                protected partial void RunProtected();

                [GenerateFungeMethod(InlineSource = "@")]
                internal partial void RunInternal();

                [GenerateFungeMethod(InlineSource = "@")]
                private partial void RunPrivate();

                [GenerateFungeMethod(InlineSource = "@")]
                private protected partial void RunPrivateProtected();

                [GenerateFungeMethod(InlineSource = "@")]
                protected internal partial void RunProtectedInternal();
            }
            """;
        RunGenerators(source, out var comp, out var diag, cancellationToken: cancellationToken);
        await Assert.That(diag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        var generated = GeneratedText(comp);
        await Assert.That(generated).Contains("private partial void RunPrivate()");
        await Assert.That(generated).Contains("private protected partial void RunPrivateProtected()");
        await Assert.That(generated).Contains("protected internal partial void RunProtectedInternal()");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task PipeShapes_Generate(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            using System.IO.Pipelines;
            using System.Threading.Tasks;
            namespace TestProject;
            public static partial class TestClass
            {
                [GenerateFungeMethod(InlineSource = "~,@")]
                public static partial string RunPipeReader(PipeReader input);

                [GenerateFungeMethod(InlineSource = "89*,@")]
                public static partial void RunVoidPipeWriter(PipeWriter output);

                [GenerateFungeMethod(InlineSource = "89*,@")]
                public static partial Task RunTaskPipeWriter(PipeWriter output);

                [GenerateFungeMethod(InlineSource = "89*,@")]
                public static partial ValueTask RunValueTaskPipeWriter(PipeWriter output);
            }
            """;
        RunGenerators(source, out var comp, out var diag, cancellationToken: cancellationToken);
        await Assert.That(diag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        var generated = GeneratedText(comp);
        await Assert.That(generated).Contains("StreamReader(__fungePipeReader.AsStream())");
        await Assert.That(generated).Contains("__RunTaskWithPipeWriter");
        await Assert.That(generated).Contains("__RunValueTaskWithPipeWriter");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task TaskPipeWriter_OutputSurvivesAwait(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            using System.IO.Pipelines;
            using System.Threading.Tasks;
            namespace TestProject;
            public static partial class TestClass
            {
                [GenerateFungeMethod(InlineSource = "89*,@")]
                public static partial Task RunTask(PipeWriter output);

                [GenerateFungeMethod(InlineSource = "89*,@")]
                public static partial ValueTask RunValueTask(PipeWriter output);
            }
            """;
        RunGenerators(source, out var comp, out var diag, cancellationToken: cancellationToken);
        await Assert.That(diag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        var asm = await EmitAsync(comp, cancellationToken);
        var type = asm.GetType("TestProject.TestClass")!;

        var taskPipe = new Pipe();
        await (Task)type.GetMethod("RunTask")!.Invoke(null, [taskPipe.Writer])!;
        await taskPipe.Writer.CompleteAsync();
        using (var reader = new StreamReader(taskPipe.Reader.AsStream()))
            await Assert.That(await reader.ReadToEndAsync(cancellationToken)).IsEqualTo("H");

        var valueTaskPipe = new Pipe();
        await (ValueTask)type.GetMethod("RunValueTask")!.Invoke(null, [valueTaskPipe.Writer])!;
        await valueTaskPipe.Writer.CompleteAsync();
        using (var reader = new StreamReader(valueTaskPipe.Reader.AsStream()))
            await Assert.That(await reader.ReadToEndAsync(cancellationToken)).IsEqualTo("H");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task NullableShapes_GenerateAndRun(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            using System.Threading.Tasks;
            using Microsoft.Extensions.Logging;
            namespace TestProject;
            public static partial class TestClass
            {
                [GenerateFungeMethod(InlineSource = "89*,@")]
                public static partial string? RunNullable();

                [GenerateFungeMethod(InlineSource = "89*,@")]
                public static partial Task<string?> RunTaskNullable();

                [GenerateFungeMethod(InlineSource = "89*,@")]
                public static partial ValueTask<string?> RunValueTaskNullable();

                [GenerateFungeMethod(InlineSource = "@")]
                public static partial void RunNullableLogger(ILogger? logger);
            }
            """;
        RunGenerators(source, out var comp, out var diag, cancellationToken: cancellationToken);
        await Assert.That(diag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        var asm = await EmitAsync(comp, cancellationToken);
        var type = asm.GetType("TestProject.TestClass")!;
        await Assert.That(type.GetMethod("RunNullable")!.Invoke(null, null)).IsEqualTo("H");
        await Assert.That(await (Task<string?>)type.GetMethod("RunTaskNullable")!.Invoke(null, null)!)
            .IsEqualTo("H");
        await Assert.That(await (ValueTask<string?>)type.GetMethod("RunValueTaskNullable")!.Invoke(null, null)!)
            .IsEqualTo("H");
        type.GetMethod("RunNullableLogger")!.Invoke(null, [null]);
    }

    [Test]
    [Timeout(Timeout)]
    public async Task LoggerWithFingerprintsProvider_LogsLoadAndUnload(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            using Microsoft.Extensions.Logging;
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            namespace TestProject;
            public class FakeLogger : ILogger
            {
                public List<string> Logs = new List<string>();
                public IDisposable BeginScope<TState>(TState state) => null!;
                public bool IsEnabled(LogLevel logLevel) => true;
                public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
                    => Logs.Add(formatter(state, exception));
            }
            public partial class TestClass
            {
                public FakeLogger Logger = new FakeLogger();
                public static IEnumerable<IFingerprint> GetFingerprints()
                    => new IFingerprint[] { new PestFingerprint() };

                [GenerateFungeMethod(InlineSource = "\"TSEP\"4($$\"TSEP\"4)$$@", FingerprintsProvider = "GetFingerprints")]
                public partial void Run();

                sealed class PestFingerprint : IFingerprint
                {
                    public int Handprint => FingerprintHandprint.Compute("PEST");
                    public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions { get; }
                        = new Dictionary<char, FingerprintInstructionDefinition>();
                }
            }
            """;
        RunGenerators(source, out var comp, out var diag, cancellationToken: cancellationToken);
        await Assert.That(diag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        var asm = await EmitAsync(comp, cancellationToken);
        var type = asm.GetType("TestProject.TestClass")!;
        var instance = Activator.CreateInstance(type)!;
        type.GetMethod("Run")!.Invoke(instance, null);
        var logger = type.GetField("Logger")!.GetValue(instance)!;
        var logs = (List<string>)logger.GetType().GetField("Logs")!.GetValue(logger)!;
        await Assert.That(logs).Contains(log => log.Contains("loaded"));
        await Assert.That(logs).Contains(log => log.Contains("unloaded"));
    }

    [Test]
    [Timeout(Timeout)]
    public async Task FingerprintAsyncThrow_Propagates(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            namespace TestProject;
            public static partial class TestClass
            {
                public static IEnumerable<IFingerprint> GetFingerprints()
                    => new IFingerprint[] { new ThrowFingerprint() };

                [GenerateFungeMethod(InlineSource = "\"TSEP\"4($$A@", FingerprintsProvider = "GetFingerprints")]
                public static partial void Run();

                sealed class ThrowFingerprint : IFingerprint
                {
                    public int Handprint => FingerprintHandprint.Compute("PEST");
                    public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions { get; }
                        = new Dictionary<char, FingerprintInstructionDefinition>
                        {
                            ['A'] = new FingerprintInstructionDefinition(async ctx =>
                            {
                                await Task.Yield();
                                throw new InvalidOperationException("boom");
                            }),
                        };
                }
            }
            """;
        RunGenerators(source, out var comp, out var diag, cancellationToken: cancellationToken);
        await Assert.That(diag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        var asm = await EmitAsync(comp, cancellationToken);
        var ex = Assert.Throws<TargetInvocationException>(
            () => asm.GetType("TestProject.TestClass")!.GetMethod("Run")!.Invoke(null, null));
        await Assert.That(ex!.InnerException).IsTypeOf<InvalidOperationException>();
    }

    [Test]
    [Timeout(Timeout)]
    public async Task ProjectDirectory_MakesGeneratedFromRelative(CancellationToken cancellationToken)
    {
        var projectDirectory = Path.Combine(Path.GetTempPath(), "funge-proj");
        var insidePath = Path.Combine(projectDirectory, "inside.b98");
        const string source = """
            using Esolang.Funge;
            namespace TestProject;
            public static partial class TestClass
            {
                [GenerateFungeMethod(InsidePath)]
                public static partial void RunInside();

                [GenerateFungeMethod("outside.b98")]
                public static partial void RunOutside();

                const string InsidePath = "__INSIDE_PATH__";
            }
            """;
        var options = new TestAnalyzerConfigOptionsProvider(projectDirectory);
        RunGenerators(
            source.Replace("__INSIDE_PATH__", insidePath.Replace("\\", "\\\\")),
            out var comp, out var diag,
            additionalFiles: [(insidePath, "@"), ("outside.b98", "@")],
            analyzerConfigOptions: options,
            cancellationToken: cancellationToken);
        await Assert.That(diag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        var generated = GeneratedText(comp);
        await Assert.That(generated).Contains("// Generated from: inside.b98");
        await Assert.That(generated).Contains("// Generated from: outside.b98");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task GeneratedDeclarations_CarryGeneratedCodeAttribute(CancellationToken cancellationToken)
    {
        const string source = """
            using Esolang.Funge;
            using Microsoft.Extensions.Logging;
            using System.Collections.Generic;
            using System.IO.Pipelines;
            using System.Threading.Tasks;
            namespace TestProject;
            public static partial class TestClass
            {
                public static IEnumerable<IFingerprint> GetFingerprints()
                    => new IFingerprint[0];

                [GenerateFungeMethod(InlineSource = "@", FingerprintsProvider = "GetFingerprints")]
                public static partial void RunVoid(ILogger logger);

                [GenerateFungeMethod(InlineSource = "@")]
                public static partial string RunString();

                [GenerateFungeMethod(InlineSource = "@")]
                public static partial Task RunTaskPipeWriter(PipeWriter output);
            }
            """;
        RunGenerators(source, out var comp, out var diag, cancellationToken: cancellationToken);
        await Assert.That(diag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        // Several generated methods in one partial type must not
        // duplicate the attribute on the type or fail to compile.
        _ = await EmitAsync(comp, cancellationToken);

        var generated = GeneratedText(comp);
        var informationalVersion = typeof(MethodGenerator).Assembly
            .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        // Computed independently of the production normalization:
        // the assembly must carry a real informational version (not
        // the "0.0.0" fallback), stripped of "+<commit>" metadata.
        var expectedVersion = informationalVersion?.Split('+')[0].Trim();
        await Assert.That(string.IsNullOrEmpty(expectedVersion)).IsFalse();
        await Assert.That(expectedVersion).IsNotEqualTo("0.0.0");
        var expectedAttribute =
            $"[global::System.CodeDom.Compiler.GeneratedCodeAttribute(\"Esolang.Funge.Generator\", \"{expectedVersion}\")]";
        await Assert.That(MethodGenerator.GeneratedCodeAttributeSource).IsEqualTo(expectedAttribute);
        await Assert.That(generated).Contains(expectedAttribute);
        await Assert.That(expectedAttribute).DoesNotContain("+");

        var lines = generated.Split('\n').Select(static line => line.Trim()).ToArray();
        bool Attributed(string declaration)
            => lines.Zip(lines.Skip(1), static (previous, current) => (previous, current))
                .Any(pair => pair.current.Contains(declaration, StringComparison.Ordinal)
                    && pair.previous == expectedAttribute);
        string[] declarations =
        [
            "internal sealed class GenerateFungeMethodAttribute",
            "public static partial void RunVoid(",
            "public static partial string RunString()",
            "public static partial global::System.Threading.Tasks.Task RunTaskPipeWriter(",
            "async global::System.Threading.Tasks.Task __RunTaskWithPipeWriter()",
            "static class FungeRuntime",
            "internal static int RunSync(",
            "internal static string RunString(",
            "private static class Log",
            "private sealed class RuntimeRandomSource",
            "private sealed class RuntimeStackStack",
            "private sealed class RuntimeIp",
            "private class RuntimeFungeExecutionContext",
            "private sealed class RuntimeFungeInputExecutionContext",
            "private sealed class RuntimeFungeOutputExecutionContext",
            "private sealed class RuntimeFungeIoExecutionContext",
            "private static RuntimeFungeExecutionContext CreateRuntimeFungeExecutionContext(",
            "private static int RunCore(",
            "private static int Execute(",
            "void ExecuteInstruction(",
            "void NotifyInstructionPointerCloned(",
        ];
        foreach (var declaration in declarations)
            await Assert.That(Attributed(declaration)).IsTrue().Because(declaration);
        // The user's partial containing type is not attributed:
        // attributes on partial parts would merge onto user code and
        // duplicate across generated methods.
        await Assert.That(Attributed("partial class TestClass")).IsFalse();
    }

    [Test]
    public async Task NormalizeGeneratorVersion_StripsBuildMetadata()
    {
        await Assert.That(MethodGenerator.NormalizeGeneratorVersion(null)).IsEqualTo("0.0.0");
        await Assert.That(MethodGenerator.NormalizeGeneratorVersion("")).IsEqualTo("0.0.0");
        await Assert.That(MethodGenerator.NormalizeGeneratorVersion("  ")).IsEqualTo("0.0.0");
        await Assert.That(MethodGenerator.NormalizeGeneratorVersion("3.2.2")).IsEqualTo("3.2.2");
        await Assert.That(MethodGenerator.NormalizeGeneratorVersion("3.2.2+abc123")).IsEqualTo("3.2.2");
        await Assert.That(MethodGenerator.NormalizeGeneratorVersion(" 3.2.2+abc123 ")).IsEqualTo("3.2.2");
        await Assert.That(MethodGenerator.NormalizeGeneratorVersion("3.2.2-preview.1+abc123")).IsEqualTo("3.2.2-preview.1");
        await Assert.That(MethodGenerator.NormalizeGeneratorVersion("3.2.2 +abc123")).IsEqualTo("3.2.2");
        await Assert.That(MethodGenerator.NormalizeGeneratorVersion("+abc123")).IsEqualTo("0.0.0");
        // Plain version string out; escaping for generated source
        // is SymbolDisplay.FormatLiteral's job at the attribute site.
        await Assert.That(MethodGenerator.NormalizeGeneratorVersion("1.0\"x")).IsEqualTo("1.0\"x");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task GeneratedMethod_DefiningDeclarationAlreadyHasGeneratedCode_NotDuplicated(CancellationToken cancellationToken)
    {
        // Attributes merge across partial declarations and
        // GeneratedCodeAttribute is AllowMultiple=false, so a
        // defining declaration that already carries one (for
        // example it was generated by another tool) must not get
        // a second on the implementing declaration (CS0579).
        const string source = """
            using Esolang.Funge;
            namespace TestProject;
            public static partial class TestClass
            {
                [GenerateFungeMethod(InlineSource = "@")]
                [System.CodeDom.Compiler.GeneratedCode("OtherTool", "1.0")]
                public static partial string RunString();
            }
            """;
        RunGenerators(source, out var comp, out var diag, cancellationToken: cancellationToken);
        await Assert.That(diag.Where(d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
        _ = await EmitAsync(comp, cancellationToken);

        var lines = GeneratedText(comp).Split('\n').Select(static line => line.Trim()).ToArray();
        var declarationIndex = Array.FindIndex(lines, static line => line.Contains("public static partial string RunString()", StringComparison.Ordinal));
        await Assert.That(declarationIndex).IsGreaterThan(0);
        await Assert.That(lines[declarationIndex - 1]).IsNotEqualTo(MethodGenerator.GeneratedCodeAttributeSource);
    }

    sealed class TestAnalyzerConfigOptionsProvider(string projectDirectory) : AnalyzerConfigOptionsProvider
    {
        readonly AnalyzerConfigOptions options = new TestAnalyzerConfigOptions(projectDirectory);

        public override AnalyzerConfigOptions GlobalOptions => options;

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => options;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => options;

        sealed class TestAnalyzerConfigOptions(string projectDirectory) : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, out string value)
            {
                if (key == "build_property.MSBuildProjectDirectory")
                {
                    value = projectDirectory;
                    return true;
                }
                value = "";
                return false;
            }
        }
    }
}

file sealed class CoverageTestAdditionalText(string path, string content) : AdditionalText
{
    public override string Path { get; } = path;

    public override SourceText? GetText(CancellationToken cancellationToken = default)
        => SourceText.From(content, Encoding.UTF8);
}
