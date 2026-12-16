namespace Esolang.Funge.Fingerprints.Roma;

/// <summary>
/// Provides the standard Funge-98 <c>ROMA</c> fingerprint (handprint <c>0x524F4D41</c>).
/// </summary>
public sealed partial class RomanFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"ROMA"</c>.
    /// </summary>
    public const string NAME = "ROMA";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    [FingerprintInstruction('C')]
    static int C() => 100;

    [FingerprintInstruction('D')]
    static int D() => 500;

    [FingerprintInstruction('I')]
    static int I() => 1;

    [FingerprintInstruction('L')]
    static int L() => 50;

    [FingerprintInstruction('M')]
    static int M() => 1000;

    [FingerprintInstruction('V')]
    static int V() => 5;

    [FingerprintInstruction('X')]
    static int X() => 10;
}
