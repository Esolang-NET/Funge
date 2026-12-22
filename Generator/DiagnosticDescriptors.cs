using Microsoft.CodeAnalysis;

namespace Esolang.Funge.Generator;

/// <summary>
/// Provides diagnostic definitions reported during source generation.
/// </summary>
public static class DiagnosticDescriptors
{
    const string Category = "Funge";

    /// <summary>
    /// FG0001: Invalid source path parameter.
    /// </summary>
    public static readonly DiagnosticDescriptor InvalidSourcePathParameter = new(
        id: "FG0001",
        title: "Invalid source path parameter",
        messageFormat: "The source path parameter of the attribute on the method '{0}' must not be null or empty",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// FG0002: Unsupported return type.
    /// </summary>
    public static readonly DiagnosticDescriptor InvalidReturnType = new(
        id: "FG0002",
        title: "Unsupported return type",
        messageFormat: "The method return type '{0}' is not supported for Funge code generation",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// FG0003: Unsupported parameter type.
    /// </summary>
    public static readonly DiagnosticDescriptor InvalidParameter = new(
        id: "FG0003",
        title: "Unsupported parameter type",
        messageFormat: "The parameter '{0}' of the method has an unsupported type",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// FG0004: Source file not found.
    /// </summary>
    public static readonly DiagnosticDescriptor SourceFileNotFound = new(
        id: "FG0004",
        title: "Funge source file not found",
        messageFormat: "The Funge source file '{0}' could not be found in AdditionalFiles",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// FG0005: Consumer language version is below C# 9.0.
    /// </summary>
    public static readonly DiagnosticDescriptor LanguageVersionTooLow = new(
        id: "FG0005",
        title: "Language version too low",
        messageFormat: "Funge source generation requires C# 9.0 or later (current: {0})",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>
    /// FG0006: Duplicate parameter type.
    /// </summary>
    public static readonly DiagnosticDescriptor DuplicateParameter = new(
        id: "FG0006",
        title: "Duplicate parameter type",
        messageFormat: "The parameter type '{0}' appears more than once in method '{1}'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// FG0007: Return type and output parameter conflict.
    /// </summary>
    public static readonly DiagnosticDescriptor ReturnOutputConflict = new(
        id: "FG0007",
        title: "Return type and output parameter conflict",
        messageFormat: "Method '{0}' has both return-based output and an output parameter (TextWriter/PipeWriter); use one or the other",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// FG0008: Output interface required.
    /// </summary>
    public static readonly DiagnosticDescriptor RequiredOutputInterface = new(
        id: "FG0008",
        title: "Output interface required",
        messageFormat: "Method '{0}' uses Funge output instructions but has no output (return string/IEnumerable<byte> or a TextWriter/PipeWriter parameter)",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Info,
        isEnabledByDefault: true);

    /// <summary>
    /// FG0009: Input interface required.
    /// </summary>
    public static readonly DiagnosticDescriptor RequiredInputInterface = new(
        id: "FG0009",
        title: "Input interface required",
        messageFormat: "Method '{0}' uses Funge input instructions but has no input (string, string?, TextReader, or PipeReader parameter)",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Info,
        isEnabledByDefault: true);

    /// <summary>
    /// FG0010: Unused input interface.
    /// </summary>
    public static readonly DiagnosticDescriptor UnusedInputInterface = new(
        id: "FG0010",
        title: "Unused input interface",
        messageFormat: "Method '{0}' has an input parameter but the Funge source does not use any input instructions",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Hidden,
        isEnabledByDefault: true);

    /// <summary>
    /// FG0011: Method must be partial.
    /// </summary>
    public static readonly DiagnosticDescriptor MethodMustBePartial = new(
        id: "FG0011",
        title: "Method must be partial",
        messageFormat: "The method '{0}' must be declared as 'partial'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// FG0012: Invalid fingerprints provider.
    /// </summary>
    public static readonly DiagnosticDescriptor InvalidFingerprintsProvider = new(
        id: "FG0012",
        title: "Invalid fingerprints provider",
        messageFormat: "The member '{0}' specified as FingerprintsProvider was not found or is not a valid method or property on type '{1}'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>FG0013: Fingerprint instruction letter is not A-Z.</summary>
    public static readonly DiagnosticDescriptor FingerprintInvalidLetter = new(
        id: "FG0013", title: "Invalid fingerprint instruction letter",
        messageFormat: "The fingerprint instruction method '{0}' declares letter '{1}', which is not in 'A'-'Z'",
        category: Category, defaultSeverity: DiagnosticSeverity.Error, isEnabledByDefault: true);

    /// <summary>FG0014: Duplicate fingerprint instruction letter.</summary>
    public static readonly DiagnosticDescriptor FingerprintDuplicateLetter = new(
        id: "FG0014", title: "Duplicate fingerprint instruction letter",
        messageFormat: "The fingerprint instruction method '{0}' duplicates letter '{1}' already declared in the same fingerprint class",
        category: Category, defaultSeverity: DiagnosticSeverity.Error, isEnabledByDefault: true);

    /// <summary>FG0015: Unsupported fingerprint instruction signature.</summary>
    public static readonly DiagnosticDescriptor FingerprintUnsupportedSignature = new(
        id: "FG0015", title: "Unsupported fingerprint instruction signature",
        messageFormat: "The fingerprint instruction method '{0}' uses unsupported type '{1}'",
        category: Category, defaultSeverity: DiagnosticSeverity.Error, isEnabledByDefault: true);

    /// <summary>FG0016: Fingerprint class must be partial.</summary>
    public static readonly DiagnosticDescriptor FingerprintTypeNotPartial = new(
        id: "FG0016", title: "Fingerprint class must be partial",
        messageFormat: "The fingerprint class '{0}' must be declared partial (standard form: sealed partial class) so the generator can emit Instructions",
        category: Category, defaultSeverity: DiagnosticSeverity.Error, isEnabledByDefault: true);

    /// <summary>FG0017: Fingerprint class must not be nested.</summary>
    public static readonly DiagnosticDescriptor FingerprintTypeNested = new(
        id: "FG0017", title: "Fingerprint class must not be nested",
        messageFormat: "The fingerprint class '{0}' must not be nested",
        category: Category, defaultSeverity: DiagnosticSeverity.Error, isEnabledByDefault: true);

    /// <summary>
    /// FG0018: Fingerprints provider required.
    /// </summary>
    public static readonly DiagnosticDescriptor RequiredFingerprintsProvider = new(
        id: "FG0018",
        title: "Fingerprints provider required",
        messageFormat: "Method '{0}' uses fingerprint load/unload instructions ('(' or ')') but no FingerprintsProvider is specified; without a provider the generated runtime reports load/unload success without registering any semantics and 'A'-'Z' always reflect",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>
    /// FG0019: Ambiguous Funge source file.
    /// </summary>
    public static readonly DiagnosticDescriptor AmbiguousSourceFile = new(
        id: "FG0019",
        title: "Ambiguous Funge source file",
        messageFormat: "The Funge source path '{0}' does not uniquely match an AdditionalFiles path (candidates: {1}); the first candidate is used, so specify a more specific path or set FungeLogicalPath to disambiguate",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>
    /// FG0020: Unused output interface.
    /// </summary>
    public static readonly DiagnosticDescriptor UnusedOutputInterface = new(
        id: "FG0020",
        title: "Unused output interface",
        messageFormat: "Method '{0}' has an output (return string/IEnumerable<byte> or a TextWriter/PipeWriter parameter) but the Funge source does not use any output instructions",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Hidden,
        isEnabledByDefault: true);

    /// <summary>
    /// FG0021: Unused system-info (args/envs) parameter.
    /// </summary>
    public static readonly DiagnosticDescriptor UnusedSysInfoParameter = new(
        id: "FG0021",
        title: "Unused args/envs parameter",
        messageFormat: "Method '{0}' has an args/envs parameter '{1}' but the Funge source does not use the system-info instruction 'y'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Hidden,
        isEnabledByDefault: true);

    /// <summary>
    /// FG0022: Unused fingerprints provider.
    /// </summary>
    public static readonly DiagnosticDescriptor UnusedFingerprintsProvider = new(
        id: "FG0022",
        title: "Unused fingerprints provider",
        messageFormat: "Method '{0}' specifies a FingerprintsProvider but the Funge source does not use any fingerprint load/unload instructions ('(' or ')')",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Hidden,
        isEnabledByDefault: true);

    /// <summary>FG0023: Fingerprint instruction has no description.</summary>
    public static readonly DiagnosticDescriptor FingerprintMissingDescription = new(
        id: "FG0023", title: "Fingerprint instruction has no description",
        messageFormat: "The fingerprint instruction method '{0}' (letter '{1}') declares no Description; hosts presenting the fingerprint will have no explanation to show for this instruction",
        category: Category, defaultSeverity: DiagnosticSeverity.Info, isEnabledByDefault: true);

    /// <summary>FG0024: Fingerprints discovered by autoload.</summary>
    public static readonly DiagnosticDescriptor AutoloadDiscovered = new(
        id: "FG0024", title: "Fingerprints discovered by autoload",
        messageFormat: "Fingerprint autoload registers {0} (CreateSandboxSafe excludes host-access fingerprints: {1}); set FungeAutoloadExclude to drop names, or FungeAutoload to false to disable autoload",
        category: Category, defaultSeverity: DiagnosticSeverity.Info, isEnabledByDefault: true);

    /// <summary>FG0025: Duplicate fingerprint handprint in autoload.</summary>
    public static readonly DiagnosticDescriptor AutoloadDuplicateHandprint = new(
        id: "FG0025", title: "Duplicate fingerprint handprint in autoload",
        messageFormat: "Fingerprint autoload found duplicate handprint '{0}' declared by both '{1}' and '{2}'; exclude the name with FungeAutoloadExclude (which drops both when they share a name) or remove one declaration",
        category: Category, defaultSeverity: DiagnosticSeverity.Error, isEnabledByDefault: true);

    /// <summary>FG0026: Invalid fingerprint export declaration.</summary>
    public static readonly DiagnosticDescriptor AutoloadInvalidExport = new(
        id: "FG0026", title: "Invalid fingerprint export declaration",
        messageFormat: "The FingerprintExport declaration '{0}' ({1}) cannot be autoloaded: {2}",
        category: Category, defaultSeverity: DiagnosticSeverity.Error, isEnabledByDefault: true);

    /// <summary>FG0027: FungeAutoloadExclude names an undiscovered fingerprint.</summary>
    public static readonly DiagnosticDescriptor AutoloadExcludeUnknown = new(
        id: "FG0027", title: "FungeAutoloadExclude names an undiscovered fingerprint",
        messageFormat: "FungeAutoloadExclude names '{0}', which fingerprint autoload did not discover; check the spelling (discovered: {1})",
        category: Category, defaultSeverity: DiagnosticSeverity.Warning, isEnabledByDefault: true);
}
