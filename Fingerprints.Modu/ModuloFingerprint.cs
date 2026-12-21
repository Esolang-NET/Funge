namespace Esolang.Funge.Fingerprints.Modu;

/// <summary>
/// Provides the standard Funge-98 <c>MODU</c> fingerprint (handprint <c>0x4D4F4455</c>).
/// </summary>
public sealed partial class ModuloFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"MODU"</c>.
    /// </summary>
    public const string NAME = "MODU";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    [FingerprintInstruction('M', Description = "Signed-result modulo. Result has the same sign as the divisor.")]
    static int SignedResultModulo(int b, int a)
    {
        if (b == 0)
            return 0;
        var r = a % b;
        return (r != 0 && (r ^ b) < 0) ? r + b : r;
    }

    [FingerprintInstruction('R', Description = "C-language remainder. Result has the same sign as the dividend.")]
    static int Remainder(int b, int a) => b == 0 ? 0 : a % b;

    [FingerprintInstruction('U', Description = "Unsigned-result modulo. Result is always non-negative.")]
    static int UnsignedResultModulo(int b, int a)
    {
        if (b == 0)
            return 0;
        var r = a % b;
        return r < 0 ? r + Math.Abs(b) : r;
    }
}
