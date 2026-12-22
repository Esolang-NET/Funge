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

    [FingerprintInstruction('A', Description = "x y → (x+y) — Add")]
    static int Add(int y, int x) => Bits(F(x) + F(y));

    [FingerprintInstruction('B', Description = "x → sin(x) — Sine")]
    static int Sin(int x) => Bits(FloatHelper.Sin(F(x)));

    [FingerprintInstruction('C', Description = "x → cos(x) — Cosine")]
    static int Cos(int x) => Bits(FloatHelper.Cos(F(x)));

    [FingerprintInstruction('D', Description = "x y → (x/y) — Divide")]
    static int Divide(int y, int x) => Bits(F(x) / F(y));

    [FingerprintInstruction('E', Description = "x → asin(x) — Arc sine")]
    static int Asin(int x) => Bits(FloatHelper.Asin(F(x)));

    [FingerprintInstruction('F', Description = "n → (float)n — Integer to float")]
    static int FromInt(int x) => Bits((float)x);

    [FingerprintInstruction('G', Description = "x → atan(x) — Arc tangent")]
    static int Atan(int x) => Bits(FloatHelper.Atan(F(x)));

    [FingerprintInstruction('H', Description = "x → acos(x) — Arc cosine")]
    static int Acos(int x) => Bits(FloatHelper.Acos(F(x)));

    [FingerprintInstruction('I', Description = "x → (int)trunc(x) — Float to int")]
    static int Truncate(int x) => (int)(double)FloatHelper.Truncate(F(x));

    [FingerprintInstruction('K', Description = "x → ln(x) — Natural log")]
    static int Ln(int x) => Bits(FloatHelper.Log(F(x)));

    [FingerprintInstruction('L', Description = "x → log10(x) — Base-10 log")]
    static int Log10(int x) => Bits(FloatHelper.Log10(F(x)));

    [FingerprintInstruction('M', Description = "x y → (x*y) — Multiply")]
    static int Multiply(int y, int x) => Bits(F(x) * F(y));

    [FingerprintInstruction('N', Description = "x → (-x) — Negate")]
    static int Negate(int x) => Bits(-F(x));

    [FingerprintInstruction('P', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect,
        Description = "Pops x and prints it; reflects if no output context is available (single precision).")]
    static async ValueTask Print(int x, IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeOutputContext output)
        {
            // The capability check preceded the pop before migration;
            // restore the operand so reflecting leaves the stack unchanged.
            ctx.Push(x);
            ctx.Reflect();
            return;
        }

        await output.WriteStringAsync(F(x).ToString(CultureInfo.InvariantCulture), cancellationToken);
    }

    [FingerprintInstruction('Q', Description = "x → sqrt(x) — Square root")]
    static int Sqrt(int x) => Bits(FloatHelper.Sqrt(F(x)));

    [FingerprintInstruction('S', Description = "x y → (x-y) — Subtract")]
    static int Subtract(int y, int x) => Bits(F(x) - F(y));

    [FingerprintInstruction('T', Description = "x → tan(x) — Tangent")]
    static int Tan(int x) => Bits(FloatHelper.Tan(F(x)));

    [FingerprintInstruction('V', Description = "x → abs(x) — Absolute value")]
    static int Abs(int x) => Bits(FloatHelper.Abs(F(x)));

    [FingerprintInstruction('X', Description = "x → exp(x) — Exponential")]
    static int Exp(int x) => Bits(FloatHelper.Exp(F(x)));

    [FingerprintInstruction('Y', Description = "x y → (y^x) — Power (x on top)")]
    // Y: x_fp y_fp — (y^x)_fp: x on top
    static int Pow(int x, int y) => Bits(FloatHelper.Pow(F(y), F(x)));
}
