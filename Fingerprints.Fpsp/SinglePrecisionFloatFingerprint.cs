using System.Globalization;

namespace Esolang.Funge.Fingerprints.Fpsp;

/// <summary>
/// Provides the standard Funge-98 <c>FPSP</c> fingerprint (handprint <c>0x46505350</c>).
/// </summary>
public sealed partial class SinglePrecisionFloatFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"FPSP"</c>.
    /// </summary>
    public const string NAME = "FPSP";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    static float F(int bits) => FloatHelper.FromBits(bits);
    static int Bits(float value) => FloatHelper.ToBits(value);

    [FingerprintInstruction('A')]
    static int Add(int y, int x) => Bits(F(x) + F(y));

    [FingerprintInstruction('B')]
    static int Sin(int x) => Bits(FloatHelper.Sin(F(x)));

    [FingerprintInstruction('C')]
    static int Cos(int x) => Bits(FloatHelper.Cos(F(x)));

    [FingerprintInstruction('D')]
    static int Divide(int y, int x) => Bits(F(x) / F(y));

    [FingerprintInstruction('E')]
    static int Asin(int x) => Bits(FloatHelper.Asin(F(x)));

    [FingerprintInstruction('F')]
    static int FromInt(int x) => Bits((float)x);

    [FingerprintInstruction('G')]
    static int Atan(int x) => Bits(FloatHelper.Atan(F(x)));

    [FingerprintInstruction('H')]
    static int Acos(int x) => Bits(FloatHelper.Acos(F(x)));

    [FingerprintInstruction('I')]
    static int Truncate(int x) => (int)(double)FloatHelper.Truncate(F(x));

    [FingerprintInstruction('K')]
    static int Ln(int x) => Bits(FloatHelper.Log(F(x)));

    [FingerprintInstruction('L')]
    static int Log10(int x) => Bits(FloatHelper.Log10(F(x)));

    [FingerprintInstruction('M')]
    static int Multiply(int y, int x) => Bits(F(x) * F(y));

    [FingerprintInstruction('N')]
    static int Negate(int x) => Bits(-F(x));

    [FingerprintInstruction('P', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect)]
    static async ValueTask Print(int x, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeOutputContext output)
        {
            // The capability check preceded the pop before migration;
            // restore the operand so reflecting leaves the stack unchanged.
            ctx.Push(x);
            ctx.Reflect();
            return;
        }

        await output.WriteStringAsync(F(x).ToString(CultureInfo.InvariantCulture));
    }

    [FingerprintInstruction('Q')]
    static int Sqrt(int x) => Bits(FloatHelper.Sqrt(F(x)));

    [FingerprintInstruction('S')]
    static int Subtract(int y, int x) => Bits(F(x) - F(y));

    [FingerprintInstruction('T')]
    static int Tan(int x) => Bits(FloatHelper.Tan(F(x)));

    [FingerprintInstruction('V')]
    static int Abs(int x) => Bits(FloatHelper.Abs(F(x)));

    [FingerprintInstruction('X')]
    static int Exp(int x) => Bits(FloatHelper.Exp(F(x)));

    [FingerprintInstruction('Y')]
    // Y: x_fp y_fp — (y^x)_fp: x on top
    static int Pow(int x, int y) => Bits(FloatHelper.Pow(F(y), F(x)));
}
