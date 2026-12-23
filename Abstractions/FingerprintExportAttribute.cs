namespace Esolang.Funge;

/// <summary>
/// Declares, on the assembly that defines a fingerprint, that the
/// fingerprint participates in compile-time autoload discovery: a
/// consumer that enables autoload (the <c>FungeAutoload</c> MSBuild
/// property of <c>Esolang.Funge.Generator</c>) collects every
/// <see cref="FingerprintExportAttribute"/> from its referenced
/// assemblies (and its own) and generates an
/// <c>AutoLoadFingerprintCollection</c> whose <c>CreateAll()</c> /
/// <c>CreateSandboxSafe()</c> factories construct fresh instances of
/// the declared types. Discovery is declaration-based only: types in
/// assemblies without this attribute are never scanned for.
/// </summary>
/// <remarks>
/// <para>
/// Fingerprint authors normally do not write this attribute by hand:
/// when a public, non-generic fingerprint class implementing
/// <see cref="IFingerprint"/> declares a public constant
/// <c>NAME</c> directly on the type (a non-empty, unpadded string;
/// for example <c>public const string NAME = "ARRY";</c>), the
/// fingerprint instruction generator emits the
/// assembly attribute automatically, marking the host-access
/// fingerprints (<c>DIRF</c>, <c>EVAR</c>, <c>FILE</c>, <c>SOCK</c>,
/// <c>TURT</c>) with <see cref="RequiresHostAccess"/>. Writing the
/// attribute by hand is the route for a fingerprint without a
/// <c>NAME</c> constant, or without any
/// <c>[FingerprintInstruction]</c> method for the generator to see
/// (as the built-in <c>FING</c> and <c>NULL</c> do). A hand-written
/// declaration for a type suppresses the generated one for that
/// type, so combining both never duplicates the declaration; the
/// hand-written form is also how a fingerprint defined in the
/// consuming assembly itself joins that assembly's autoload,
/// because generators do not see each other's output within one
/// compilation (the generated declaration takes effect for
/// downstream consumers of the fingerprint assembly).
/// </para>
/// <para>
/// The declared type must implement <see cref="IFingerprint"/>, be
/// accessible to the consuming assembly, and have an accessible
/// constructor whose parameters are all optional (the standard
/// <c>(string? name = null)</c> shape qualifies), because autoload
/// constructs it with no arguments under its default name. Renamed
/// instances (for example <c>new FileFingerprint("FLE2")</c>) are
/// outside autoload; register those manually alongside it.
/// </para>
/// </remarks>
/// <param name="fingerprintType">The fingerprint type to construct.</param>
/// <param name="name">The fingerprint name (for example <c>"ARRY"</c>); its handprint is <see cref="FingerprintHandprint.Compute(string)"/> of this name, and two declarations with the same handprint are a compile-time error in an autoload consumer.</param>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
public sealed class FingerprintExportAttribute(Type fingerprintType, string name) : Attribute
{
    /// <summary>Gets the declared fingerprint type.</summary>
    public Type FingerprintType { get; } = fingerprintType;

    /// <summary>Gets the declared fingerprint name, for example <c>"ARRY"</c>.</summary>
    public string Name { get; } = name;

    /// <summary>
    /// Gets or sets whether the fingerprint performs host access
    /// (filesystem, environment, or network I/O, as <c>DIRF</c>,
    /// <c>EVAR</c>, <c>FILE</c>, <c>SOCK</c>, and <c>TURT</c> do).
    /// Autoload's <c>CreateSandboxSafe()</c> excludes declarations
    /// with this set, so enabling host access through autoload is
    /// always the explicit <c>CreateAll()</c> choice. The generator
    /// sets this automatically for the five built-in names above;
    /// a hand-written declaration for a host-access fingerprint
    /// must set it itself.
    /// </summary>
    public bool RequiresHostAccess { get; set; }
}
