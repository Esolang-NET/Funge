using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Esolang.Funge.Generator;

/// <summary>
/// Renders user-declared names into generated source. A user may name
/// a namespace segment, type, method, parameter, or type parameter
/// with a verbatim keyword (<c>@event</c>, <c>@class</c>, ...); the
/// symbol name is the bare word, so emitting it as-is would produce
/// uncompilable generated code. Contextual keywords are escaped too:
/// <c>@record</c> is always a valid identifier, while the bare word
/// is only valid in some positions.
/// </summary>
static class Identifiers
{
    // Idempotent: a name that already carries the verbatim prefix
    // (the shared signature binder returns escaped names in newer
    // versions) is returned unchanged instead of being escaped a
    // second time.
    public static string Escape(string name)
        => name.Length > 0 && name[0] == '@'
            ? name
            : SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None
                || SyntaxFacts.GetContextualKeywordKind(name) != SyntaxKind.None
                ? "@" + name
                : name;

    /// <summary>
    /// Whether a name handed over by the shared signature binder
    /// denotes the symbol named <paramref name="symbolName"/>
    /// (always the bare name). Older binder versions return the
    /// raw name and newer ones the verbatim-escaped form
    /// (<c>@event</c>), so both forms match.
    /// </summary>
    public static bool MatchesBinderName(string symbolName, string binderName)
        => string.Equals(symbolName, binderName, StringComparison.Ordinal)
            // Optional single verbatim prefix, matched directly
            // rather than via Escape so the check does not depend
            // on this generator's Roslyn keyword set agreeing with
            // the binder's.
            || (symbolName.Length > 0
                && binderName.Length == symbolName.Length + 1
                && binderName[0] == '@'
                && string.CompareOrdinal(
                    binderName, 1, symbolName, 0, symbolName.Length) == 0);

    /// <summary>
    /// The escaped dotted namespace, or <c>null</c> for the global
    /// namespace.
    /// </summary>
    public static string? EscapeNamespace(INamespaceSymbol? ns)
    {
        if (ns is null || ns.IsGlobalNamespace)
            return null;
        var parts = new List<string>();
        for (var current = ns; current is { IsGlobalNamespace: false }; current = current.ContainingNamespace)
            parts.Add(Escape(current.Name));
        parts.Reverse();
        return string.Join(".", parts);
    }

    /// <summary>
    /// The raw dotted namespace (no verbatim escaping), or
    /// <c>null</c> for the global namespace. For hint names, which
    /// are file names and reject <c>@</c>; note
    /// <c>INamespaceSymbol.ToDisplayString()</c> escapes keyword
    /// segments, so it cannot be used for that.
    /// </summary>
    public static string? RawNamespace(INamespaceSymbol? ns)
    {
        if (ns is null || ns.IsGlobalNamespace)
            return null;
        var parts = new List<string>();
        for (var current = ns; current is { IsGlobalNamespace: false }; current = current.ContainingNamespace)
            parts.Add(current.Name);
        parts.Reverse();
        return string.Join(".", parts);
    }

    /// <summary>
    /// A <c>global::</c> qualifier prefix for a type in
    /// <paramref name="ns"/>: <c>global::</c> itself for the global
    /// namespace, otherwise <c>global::Ns.</c> with escaped segments.
    /// </summary>
    public static string GlobalQualifier(INamespaceSymbol? ns)
        => EscapeNamespace(ns) is { } escaped ? $"global::{escaped}." : "global::";

    /// <summary>
    /// Returns <paramref name="baseName"/>, or the same name with
    /// trailing underscores appended until it is not in
    /// <paramref name="taken"/>; the result is added to
    /// <paramref name="taken"/>. Generated locals use this so a user
    /// parameter (or member) that happens to carry the generated
    /// name does not collide with the generated declaration, while
    /// the common case keeps the readable base name.
    /// </summary>
    public static string Fresh(string baseName, ISet<string> taken)
    {
        var name = baseName;
        while (!taken.Add(name))
            name += "_";
        return name;
    }
}
