namespace Esolang.Funge.Fingerprints.Bool;

/// <summary>
/// Provides the standard Funge-98 <c>BOOL</c> fingerprint (handprint <c>0x424F4F4C</c>).
/// </summary>
public sealed partial class BoolFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"BOOL"</c>.
    /// </summary>
    public const string NAME = "BOOL";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    [FingerprintInstruction('A')]
    static int And(int b, int a) => a != 0 && b != 0 ? 1 : 0;

    [FingerprintInstruction('N')]
    static int Not(int a) => a == 0 ? 1 : 0;

    [FingerprintInstruction('O')]
    static int Or(int b, int a) => a != 0 || b != 0 ? 1 : 0;

    [FingerprintInstruction('X')]
    static int Xor(int b, int a) => (a != 0) ^ (b != 0) ? 1 : 0;
}
