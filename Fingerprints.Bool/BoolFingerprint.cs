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

    [FingerprintInstruction('A', Description = "Logical AND. Pops b, pops a. If both a and b are non-zero, pushes 1, else 0.")]
    static int And(int b, int a) => a != 0 && b != 0 ? 1 : 0;

    [FingerprintInstruction('N', Description = "Logical NOT. Pops a. If a is zero, pushes 1, else 0.")]
    static int Not(int a) => a == 0 ? 1 : 0;

    [FingerprintInstruction('O', Description = "Logical OR. Pops b, pops a. If either a or b is non-zero, pushes 1, else 0.")]
    static int Or(int b, int a) => a != 0 || b != 0 ? 1 : 0;

    [FingerprintInstruction('X', Description = "Logical XOR. Pops b, pops a. If exactly one of a and b is non-zero, pushes 1, else 0.")]
    static int Xor(int b, int a) => (a != 0) ^ (b != 0) ? 1 : 0;
}
