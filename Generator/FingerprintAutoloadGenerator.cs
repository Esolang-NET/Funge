using Microsoft.CodeAnalysis;
using System.Text;

namespace Esolang.Funge.Generator;

/// <summary>
/// Compile-time fingerprint autoload. When the consuming project sets
/// the <c>FungeAutoload</c> MSBuild property to <c>true</c>, this
/// generator collects the <c>Esolang.Funge.FingerprintExportAttribute</c>
/// declarations from the compilation's own assembly (hand-written
/// ones; a declaration generated into the same compilation is not
/// visible to another generator) and its referenced assemblies
/// (declaration-based discovery only; undeclared types are
/// never scanned for) and generates
/// <c>Esolang.Funge.Fingerprints.Autoload.AutoLoadFingerprintCollection</c>
/// in the consuming assembly: an
/// <c>IReadOnlyList&lt;IFingerprint&gt;</c> + <c>IDisposable</c>
/// collection whose static <c>CreateAll()</c> /
/// <c>CreateSandboxSafe()</c> factories construct a fresh instance of
/// every discovered fingerprint on each call (no shared instances, so
/// fingerprint state cannot leak between executions), with
/// <c>CreateSandboxSafe()</c> excluding declarations marked
/// <c>RequiresHostAccess</c> (the built-in <c>DIRF</c>/<c>EVAR</c>/
/// <c>FILE</c>/<c>SOCK</c>/<c>TURT</c>). Names listed in the
/// <c>FungeAutoloadExclude</c> MSBuild property
/// (<c>&lt;FungeAutoloadExclude&gt;FILE;SOCK&lt;/FungeAutoloadExclude&gt;</c>,
/// semicolon- or comma-separated) are dropped from both factories.
/// The discovered set is reported as the Info diagnostic FG0024; a
/// duplicate handprint is the error FG0025, an unusable declaration
/// the error FG0026, and an exclude name that was not discovered the
/// warning FG0027, so a broken catalog fails the build instead of
/// the first execution.
/// </summary>
/// <remarks>
/// Autoload lives in this package behind the opt-in property rather
/// than in a separate analyzer package: referencing the generator for
/// <c>[GenerateFungeMethod]</c> or fingerprint instructions must not
/// silently add a public collection type (or register host-access
/// fingerprints that happen to be transitive dependencies) to every
/// consumer, and the fingerprint packages themselves reference this
/// generator as an analyzer. The property is the explicit opt-in
/// that a separate package reference would otherwise provide.
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class FingerprintAutoloadGenerator : IIncrementalGenerator
{
    const string AutoloadProperty = "build_property.FungeAutoload";
    const string ExcludeProperty = "build_property.FungeAutoloadExclude";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var options = context.AnalyzerConfigOptionsProvider.Select(static (provider, _) =>
        {
            provider.GlobalOptions.TryGetValue(AutoloadProperty, out var enabled);
            provider.GlobalOptions.TryGetValue(ExcludeProperty, out var exclude);
            return (Enabled: string.Equals(enabled?.Trim(), "true", StringComparison.OrdinalIgnoreCase),
                Exclude: exclude ?? string.Empty);
        });
        context.RegisterSourceOutput(
            context.CompilationProvider.Combine(options),
            static (spc, input) => Emit(spc, input.Left, input.Right.Enabled, input.Right.Exclude));
    }

    sealed record Export(
        INamedTypeSymbol Type, string Name, bool RequiresHostAccess, string AssemblyName);

    static void Emit(
        SourceProductionContext context, Compilation compilation, bool enabled, string exclude)
    {
        if (!enabled)
            return;
        if (compilation.GetTypeByMetadataName(
                FingerprintInstructionGenerator.FingerprintInterfaceMetadataName)
            is null)
        {
            // FungeAutoload=true without an Abstractions reference
            // (for example set solution-wide in Directory.Build.props):
            // the generated collection could not even name
            // IFingerprint, so diagnose instead of emitting broken
            // code.
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.AutoloadInvalidExport, Location.None,
                "(autoload)",
                FingerprintInstructionGenerator.FingerprintInterfaceMetadataName,
                "Esolang.Funge.Abstractions is not referenced, so no fingerprint can be autoloaded"));
            return;
        }

        var excluded = new HashSet<string>(
            exclude.Split([';', ','], StringSplitOptions.RemoveEmptyEntries)
                .Select(static name => name.Trim().ToUpperInvariant())
                .Where(static name => name.Length > 0),
            StringComparer.Ordinal);

        var exports = new List<Export>();
        var discoveredNames = new List<string>();
        var valid = true;
        foreach (var assembly in Assemblies(compilation))
        {
            foreach (var attribute in assembly.GetAttributes())
            {
                if (attribute.AttributeClass?.ToDisplayString()
                    != FingerprintInstructionGenerator.ExportAttributeMetadataName)
                    continue;
                // Exclusion applies before validation and the
                // duplicate check, so excluding a broken or duplicate
                // declaration is a working remedy (FG0025/FG0026 say
                // to exclude or fix it).
                var declaredName = attribute.ConstructorArguments.Length > 1
                    ? attribute.ConstructorArguments[1].Value as string
                    : null;
                if (!string.IsNullOrEmpty(declaredName))
                    discoveredNames.Add(declaredName!);
                if (declaredName is not null
                    && excluded.Contains(declaredName.ToUpperInvariant()))
                    continue;
                if (ReadExport(context, compilation, assembly, attribute) is { } export)
                    exports.Add(export);
                else
                    valid = false;
            }
        }

        foreach (var name in excluded.OrderBy(static n => n, StringComparer.Ordinal))
        {
            if (!discoveredNames.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.AutoloadExcludeUnknown, Location.None,
                    name,
                    discoveredNames.Count == 0
                        ? "(none)"
                        : string.Join(", ", discoveredNames
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .OrderBy(static n => n, StringComparer.Ordinal))));
            }
        }
        var included = exports
            .OrderBy(static e => e.Name, StringComparer.Ordinal)
            .ThenBy(static e => e.AssemblyName, StringComparer.Ordinal)
            .ThenBy(static e => e.Type.ToDisplayString(), StringComparer.Ordinal)
            .ToList();

        var byHandprint = new Dictionary<int, Export>();
        foreach (var export in included)
        {
            var handprint = ComputeHandprint(export.Name);
            if (byHandprint.TryGetValue(handprint, out var first))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.AutoloadDuplicateHandprint, Location.None,
                    $"0x{handprint:X8} ('{first.Name}' and '{export.Name}')",
                    $"{first.Type.ToDisplayString()} ({first.AssemblyName})",
                    $"{export.Type.ToDisplayString()} ({export.AssemblyName})"));
                valid = false;
            }
            else
            {
                byHandprint.Add(handprint, export);
            }
        }
        if (!valid)
            return;

        var hostAccess = included.Where(static e => e.RequiresHostAccess)
            .Select(static e => e.Name).ToList();
        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.AutoloadDiscovered, Location.None,
            included.Count == 0
                ? "(none)"
                : string.Join(", ", included.Select(static e => e.Name)),
            hostAccess.Count == 0 ? "(none)" : string.Join(", ", hostAccess)));

        context.AddSource(
            "AutoLoadFingerprintCollection.g.cs", RenderCollection(included));
    }

    static IEnumerable<IAssemblySymbol> Assemblies(Compilation compilation)
    {
        yield return compilation.Assembly;
        foreach (var assembly in compilation.SourceModule.ReferencedAssemblySymbols)
            yield return assembly;
    }

    static Export? ReadExport(
        SourceProductionContext context,
        Compilation compilation,
        IAssemblySymbol assembly,
        AttributeData attribute)
    {
        var typeArgument = attribute.ConstructorArguments.Length > 0
            ? attribute.ConstructorArguments[0].Value as ITypeSymbol
            : null;
        var type = typeArgument as INamedTypeSymbol;
        var name = attribute.ConstructorArguments.Length > 1
            ? attribute.ConstructorArguments[1].Value as string
            : null;
        var requiresHostAccess = attribute.NamedArguments.Any(static named =>
            named.Key == "RequiresHostAccess" && named.Value.Value is true);

        string? problem = null;
        if (typeArgument is not null and not INamedTypeSymbol)
            problem = "the declared type is not a named type";
        else if (type is null || type.TypeKind == TypeKind.Error)
            problem = "the declared type could not be resolved";
        else if (string.IsNullOrWhiteSpace(name) || name != name!.Trim())
            // A padded name could never be matched by
            // FungeAutoloadExclude, whose entries are trimmed.
            problem = "the declared name is null, empty, or padded with whitespace";
        else if (type.IsGenericType)
            // Covers open and constructed generics (typeof(Gen<int>))
            // and types nested in a generic type: the generated
            // factory constructs the bare type name, so any type
            // argument would be lost. Checked before the interface
            // test because an unbound generic type reports no
            // interfaces at all.
            problem = "the declared type is generic";
        else if (!type.AllInterfaces.Any(static i =>
            i.ToDisplayString() == FingerprintInstructionGenerator.FingerprintInterfaceMetadataName))
            problem = "the declared type does not implement Esolang.Funge.IFingerprint";
        else if (type.IsAbstract || type.IsStatic)
            problem = "the declared type is abstract or static";
        else if (!compilation.IsSymbolAccessibleWithin(type, compilation.Assembly))
            problem = "the declared type is not accessible from this assembly";
        else if (!type.InstanceConstructors.Any(ctor =>
            ctor.Parameters.All(static p => p.HasExplicitDefaultValue)
            && compilation.IsSymbolAccessibleWithin(ctor, compilation.Assembly)))
            problem = "the declared type has no accessible constructor with all-optional parameters";
        if (problem is not null)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.AutoloadInvalidExport, Location.None,
                name ?? "(unnamed)",
                type?.ToDisplayString() ?? "(unresolved type)",
                problem));
            return null;
        }
        return new Export(type!, name!, requiresHostAccess, assembly.Name);
    }

    // Same computation as FingerprintHandprint.Compute in
    // Abstractions, duplicated because the generator cannot reference
    // the runtime assembly it generates code against.
    static int ComputeHandprint(string name)
    {
        var result = 0;
        foreach (var c in name)
            result = (result << 8) | (c & 0xFF);
        return result;
    }

    static string RenderCollection(List<Export> included)
    {
        var all = included.Select(static e => Qualified(e.Type)).ToList();
        var sandboxSafe = included.Where(static e => !e.RequiresHostAccess)
            .Select(static e => Qualified(e.Type)).ToList();
        var sb = new StringBuilder();
        sb.AppendLine(MethodGenerator.CommentAutoGenerated);
        sb.AppendLine("#nullable enable");
        sb.AppendLine("namespace Esolang.Funge.Fingerprints.Autoload;");
        sb.AppendLine();
        sb.AppendLine("/// <summary>");
        sb.AppendLine("/// The fingerprints discovered by compile-time autoload from");
        sb.AppendLine("/// <c>FingerprintExport</c> declarations in this assembly and its");
        sb.AppendLine("/// references. Each factory call constructs fresh fingerprint");
        sb.AppendLine("/// instances, so state never leaks between executions; dispose");
        sb.AppendLine("/// the collection after execution to release any member that");
        sb.AppendLine("/// holds host resources (such as <c>FILE</c> or <c>SOCK</c>).");
        sb.AppendLine("/// </summary>");
        sb.AppendLine(MethodGenerator.GeneratedCodeAttributeSource);
        sb.AppendLine("public sealed class AutoLoadFingerprintCollection");
        sb.AppendLine("    : global::System.Collections.Generic.IReadOnlyList<global::Esolang.Funge.IFingerprint>,");
        sb.AppendLine("      global::System.IDisposable");
        sb.AppendLine("{");
        sb.AppendLine("    readonly global::Esolang.Funge.IFingerprint[] _items;");
        sb.AppendLine("    bool _disposed;");
        sb.AppendLine();
        sb.AppendLine("    AutoLoadFingerprintCollection(global::Esolang.Funge.IFingerprint[] items)");
        sb.AppendLine("        => _items = items;");
        sb.AppendLine();
        AppendFactory(sb, "CreateAll",
            "Creates fresh instances of every discovered fingerprint, including",
            "host-access fingerprints (such as <c>DIRF</c>, <c>EVAR</c>,",
            "<c>FILE</c>, <c>SOCK</c>, and <c>TURT</c>). Calling this factory",
            "is the explicit choice to enable host access.",
            all);
        AppendFactory(sb, "CreateSandboxSafe",
            "Creates fresh instances of the discovered fingerprints that do",
            "not declare host access, excluding <c>DIRF</c>, <c>EVAR</c>,",
            "<c>FILE</c>, <c>SOCK</c>, and <c>TURT</c> among the built-ins.",
            null,
            sandboxSafe);
        sb.AppendLine("    /// <inheritdoc/>");
        sb.AppendLine("    public int Count => _items.Length;");
        sb.AppendLine();
        sb.AppendLine("    /// <inheritdoc/>");
        sb.AppendLine("    public global::Esolang.Funge.IFingerprint this[int index] => _items[index];");
        sb.AppendLine();
        sb.AppendLine("    /// <inheritdoc/>");
        sb.AppendLine("    public global::System.Collections.Generic.IEnumerator<global::Esolang.Funge.IFingerprint> GetEnumerator()");
        sb.AppendLine("        => ((global::System.Collections.Generic.IEnumerable<global::Esolang.Funge.IFingerprint>)_items).GetEnumerator();");
        sb.AppendLine();
        sb.AppendLine("    /// <inheritdoc/>");
        sb.AppendLine("    global::System.Collections.IEnumerator global::System.Collections.IEnumerable.GetEnumerator()");
        sb.AppendLine("        => _items.GetEnumerator();");
        sb.AppendLine();
        sb.AppendLine("    /// <inheritdoc/>");
        sb.AppendLine("    public void Dispose()");
        sb.AppendLine("    {");
        sb.AppendLine("        if (_disposed)");
        sb.AppendLine("            return;");
        sb.AppendLine("        _disposed = true;");
        sb.AppendLine("        foreach (global::Esolang.Funge.IFingerprint item in _items)");
        sb.AppendLine("        {");
        sb.AppendLine("            if (item is global::System.IDisposable disposable)");
        sb.AppendLine("                disposable.Dispose();");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        return sb.ToString();
    }

    static void AppendFactory(
        StringBuilder sb, string method, string summary1, string summary2,
        string summary3, string? summary4, List<string> types)
    {
        sb.AppendLine("    /// <summary>");
        sb.AppendLine($"    /// {summary1}");
        sb.AppendLine($"    /// {summary2}");
        sb.AppendLine($"    /// {summary3}");
        if (summary4 is not null)
            sb.AppendLine($"    /// {summary4}");
        sb.AppendLine("    /// </summary>");
        sb.AppendLine($"    public static AutoLoadFingerprintCollection {method}()");
        sb.AppendLine("        => new(new global::Esolang.Funge.IFingerprint[]");
        sb.AppendLine("        {");
        foreach (var type in types)
            sb.AppendLine($"            new {type}(),");
        sb.AppendLine("        });");
        sb.AppendLine();
    }

    static string Qualified(INamedTypeSymbol type)
    {
        var parts = new List<string>();
        for (var current = type; current is not null; current = current.ContainingType)
            parts.Add(Identifiers.Escape(current.Name));
        parts.Reverse();
        return Identifiers.GlobalQualifier(type.ContainingNamespace)
            + string.Join(".", parts);
    }
}
