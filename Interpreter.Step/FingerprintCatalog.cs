using System.ComponentModel;
using System.Text.Json.Serialization;

namespace Esolang.Funge.Interpreter.Step;

// Catalog of the built-in fingerprints a host can enable, shared by
// the dotnet-funge `fingerprints` subcommand (all 37) and the MCP
// `funge_fingerprints` tool (the sandbox-safe 32 only; the excluded
// five are not even described there). Fingerprint-level name/summary
// live here because IFingerprint carries only Handprint and
// Instructions; per-instruction explanations come from each
// instruction's descriptor (FingerprintInstructionDescriptor.
// Description, declared via [FingerprintInstruction(Description = ...)]
// and carried through the generator), and the letter list is read
// from the live Instructions dictionary so it cannot go stale the
// way hand-written letter lists in help text did.

/// <summary>
/// Structured result of a fingerprint catalog query (CLI
/// <c>fingerprints --json</c> and MCP <c>funge_fingerprints</c>).
/// </summary>
/// <param name="Status"><c>completed</c> or <c>invalid_request</c>.</param>
/// <param name="Error">Error detail, or <see langword="null"/> on success.</param>
/// <param name="Fingerprints">The fingerprints the host can enable,
/// or the single requested one.</param>
public sealed record FungeFingerprintsResult(
    [property: JsonPropertyName("status")]
    [property: Description("Outcome of the query: completed, or invalid_request when the requested name is not a fingerprint this host can enable. Always check this field: outcomes are reported in this structured result and do not set the MCP result's isError flag.")]
    string Status,
    [property: JsonPropertyName("error")]
    [property: Description("Error detail, or null when status is completed.")]
    string? Error,
    [property: JsonPropertyName("fingerprints")]
    [property: Description("Fingerprints this host can enable (all of them, or the single requested one), each with its summary and per-instruction explanations.")]
    FungeFingerprintInfo[] Fingerprints);

/// <summary>One enable-able fingerprint and its instructions.</summary>
/// <param name="Name">Handprint name, for example <c>BOOL</c>; this is
/// the name passed to the MCP <c>fingerprints</c> parameter or the CLI
/// <c>--fingerprint-&lt;name&gt;</c> switch.</param>
/// <param name="Handprint">Handprint value as hex, for example <c>0x424F4F4C</c>.</param>
/// <param name="Summary">Short summary of the fingerprint.</param>
/// <param name="Instructions">Its instructions, by letter.</param>
public sealed record FungeFingerprintInfo(
    [property: JsonPropertyName("name")]
    [property: Description("Handprint name, for example BOOL. Pass this name in the fingerprints parameter of funge_run/funge_step to enable it (CLI: --fingerprint-<name>).")]
    string Name,
    [property: JsonPropertyName("handprint")]
    [property: Description("Handprint value as hex, for example 0x424F4F4C.")]
    string Handprint,
    [property: JsonPropertyName("summary")]
    [property: Description("Short summary of what the fingerprint provides.")]
    string Summary,
    [property: JsonPropertyName("instructions")]
    [property: Description("The fingerprint's instructions, ordered by letter, each with its explanation, declared operands (in pop order), and declared side effects.")]
    FungeFingerprintInstructionInfo[] Instructions);

/// <summary>One fingerprint instruction's explanation.</summary>
/// <param name="Letter">Instruction letter, <c>A</c>–<c>Z</c>.</param>
/// <param name="Description">Human-readable explanation including
/// stack usage, or <see langword="null"/> when none is declared.</param>
/// <param name="Operands">Declared operand shapes in pop order.</param>
/// <param name="Effects">Declared side effects.</param>
public sealed record FungeFingerprintInstructionInfo(
    [property: JsonPropertyName("letter")]
    [property: Description("Instruction letter, A-Z.")]
    string Letter,
    [property: JsonPropertyName("description")]
    [property: Description("Human-readable explanation of the instruction, including its stack usage, or null when none is declared.")]
    string? Description,
    [property: JsonPropertyName("operands")]
    [property: Description("Declared operand shapes in pop order (Cell, Vector, String0, CountedCells, WholeStack). Empty when the instruction pops no declared operands; a few instructions pop further data-dependent cells in their handler, as their description notes.")]
    string[] Operands,
    [property: JsonPropertyName("effects")]
    [property: Description("Declared side effects beyond popping operands and pushing the result (for example Output, SpaceRead, MayReflect). Empty when none are declared.")]
    string[] Effects);

static class FingerprintCatalog
{
    // Name -> summary, in presentation order (NULL first, then
    // alphabetical; the same order as FingerprintFactory.AllNames).
    // Summaries follow the fingerprint package descriptions.
    internal static readonly (string Name, string Summary)[] Entries =
    [
        ("NULL", "All 26 instructions reflect."),
        ("3DSP", "3D space manipulation."),
        ("ARRY", "Funge-space backed array functions."),
        ("BASE", "Base conversion functions."),
        ("BOOL", "Boolean logic functions."),
        ("CPLI", "Complex integer arithmetic."),
        ("DATE", "Gregorian calendar functions."),
        ("DIRF", "Directory functions."),
        ("EVAR", "Environment variable instructions."),
        ("FILE", "File I/O operations."),
        ("FING", "Operate on single fingerprint semantics."),
        ("FIXP", "Fixed-point math helpers."),
        ("FPDP", "Double precision floating point (two cells per double)."),
        ("FPRT", "Formatted print instructions."),
        ("FPSP", "Single precision floating point (one cell per float)."),
        ("FRTH", "Common Forth-style stack helpers."),
        ("HRTI", "High-resolution timer instructions."),
        ("ICAL", "INTERCAL-like functions."),
        ("IMTH", "Integer math helpers."),
        ("INDV", "Indirect vector and cell access."),
        ("JSTR", "Jesse van Herk's string extensions."),
        ("LONG", "2-cell signed integer helpers."),
        ("MODE", "Standard execution modes (hover/invert/queue/switch)."),
        ("MODU", "Specialized modulo arithmetic."),
        ("ORTH", "Orthogonal easement library instructions."),
        ("RAND", "Shared random-number helpers."),
        ("REFC", "Referenced cells."),
        ("ROMA", "Roman numeral values."),
        ("SETS", "Set operations."),
        ("SOCK", "TCP/IP socket instructions."),
        ("STCK", "Stack manipulation helpers."),
        ("STRN", "String manipulation."),
        ("SUBR", "Subroutine call/return/jump instructions."),
        ("TERM", "Terminal ANSI escape instructions."),
        ("TIME", "System time and date."),
        ("TOYS", "Funge-98 standard toys."),
        ("TURT", "Simple turtle graphics library with SVG output."),
    ];

    // Builds the catalog restricted to allowedNames (the host's
    // enable-able set), optionally narrowed to one fingerprint.
    // A requested name outside the allowed set is invalid_request
    // and describes nothing, so a restricted host never leaks the
    // excluded fingerprints' explanations.
    internal static FungeFingerprintsResult Build(
        IReadOnlyCollection<string> allowedNames, string? name)
    {
        var selected = Entries
            .Where(entry => allowedNames.Contains(entry.Name))
            .ToList();
        if (name is not null)
        {
            var normalized = name.Trim().ToUpperInvariant();
            selected = [.. selected.Where(entry => entry.Name == normalized)];
            if (selected.Count == 0)
            {
                return new FungeFingerprintsResult(
                    "invalid_request",
                    $"unknown fingerprint '{name}'. Allowed: " +
                        $"{string.Join(", ", Entries.Where(e => allowedNames.Contains(e.Name)).Select(e => e.Name))}.",
                    []);
            }
        }
        var infos = new List<FungeFingerprintInfo>();
        foreach (var (entryName, summary) in selected)
        {
            var fingerprint = FingerprintFactory.Create(entryName)!;
            try
            {
                infos.Add(BuildInfo(entryName, summary, fingerprint));
            }
            finally
            {
                (fingerprint as IDisposable)?.Dispose();
            }
        }
        return new FungeFingerprintsResult("completed", null, [.. infos]);
    }

    internal static FungeFingerprintInfo BuildInfo(
        string name, string summary, IFingerprint fingerprint)
        => new(
            name,
            $"0x{fingerprint.Handprint:X8}",
            summary,
            [.. fingerprint.Instructions
                .OrderBy(static pair => pair.Key)
                .Select(static pair => new FungeFingerprintInstructionInfo(
                    pair.Key.ToString(),
                    pair.Value.Descriptor.Description,
                    [.. pair.Value.Descriptor.Operands.Select(static o => o.Kind.ToString())],
                    EffectNames(pair.Value.Descriptor.Effects)))]);

    static string[] EffectNames(FingerprintEffects effects)
        => effects == FingerprintEffects.None
            ? []
            : [.. Enum.GetValues<FingerprintEffects>()
                .Where(flag => flag != FingerprintEffects.None
                    && flag != FingerprintEffects.All
                    && effects.HasFlag(flag))
                .Select(static flag => flag.ToString())];
}
