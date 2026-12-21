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

    [FingerprintInstruction('C', Description = "Push 100")]
    static int C() => 100;

    [FingerprintInstruction('D', Description = "Push 500")]
    static int D() => 500;

    [FingerprintInstruction('I', Description = "Push 1")]
    static int I() => 1;

    [FingerprintInstruction('L', Description = "Push 50")]
    static int L() => 50;

    [FingerprintInstruction('M', Description = "Push 1000")]
    static int M() => 1000;

    [FingerprintInstruction('V', Description = "Push 5")]
    static int V() => 5;

    [FingerprintInstruction('X', Description = "Push 10")]
    static int X() => 10;
}
