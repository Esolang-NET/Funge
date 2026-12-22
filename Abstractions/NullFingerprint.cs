
using Esolang.Funge;

// NULL participates in autoload discovery like the 36 packaged
// fingerprints, so an autoload consumer that references every
// fingerprint package gets the same set as
// StandardFingerprints.CreateAll() / CreateSandboxSafe() (NULL
// included). Abstractions does not reference the generator, so this
// one declaration is written by hand instead of generated from the
// NAME constant.
[assembly: FingerprintExport(typeof(NullFingerprint), NullFingerprint.NAME)]

namespace Esolang.Funge;

/// <summary>
/// Provides the standard Funge-98 <c>NULL</c> fingerprint (handprint <c>0x4E554C4C</c>).
/// All 26 instructions (<c>A</c>–<c>Z</c>) reflect the instruction pointer.
/// </summary>
/// <remarks>
/// <para>
/// The NULL fingerprint is defined in the Funge-98 specification as a fingerprint where
/// every instruction causes the IP to reflect. This is the canonical "no-op" fingerprint
/// used to verify that fingerprint loading and unloading work correctly.
/// </para>
/// <para>Use <see cref="Instance"/> to avoid allocating a new instance per use.</para>
/// </remarks>
/// <param name="name">Optional name for the fingerprint; defaults to <c>"NULL"</c>.</param>
public sealed partial class NullFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the NULL fingerprint, which is <c>"NULL"</c>.
    /// </summary>
    public const string NAME = "NULL";
    static readonly FingerprintInstructionDescriptor ReflectDescriptor =
        new([], FingerprintEffects.MayReflect,
            "Reflects the instruction pointer. Every NULL instruction (A-Z) reflects.");

    /// <summary>Gets the singleton instance of <see cref="NullFingerprint"/>.</summary>
    public static readonly NullFingerprint Instance = new();

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    /// <inheritdoc/>
    public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions { get; } = MakeBuilder().BuildInstructions();

    internal static IEnumerable<char> Keys => Enumerable.Range('A', 'Z' - 'A' + 1).Select(c => (char)c);
    static FingerprintBuilder MakeBuilder() => Keys.Aggregate(new FingerprintBuilder(), AddInstruction);
    static FingerprintBuilder AddInstruction(FingerprintBuilder builder, char c)
    {
        builder.Add(c, ReflectDescriptor, Value);
        return builder;
    }
    static void Value(IFungeExecutionContext ctx) => ctx.Reflect();
}
