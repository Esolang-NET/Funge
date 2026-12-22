using System.Globalization;

namespace Esolang.Funge.Fingerprints.Fpdp;

/// <summary>
/// Provides the standard Funge-98 <c>FPDP</c> fingerprint (handprint <c>0x46504450</c>).
/// </summary>
public sealed partial class DoublePrecisionFloatFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"FPDP"</c>.
    /// </summary>
    public const string NAME = "FPDP";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    // Two cells: push lower 32 bits first, upper 32 bits second.
    // Pop order is upper first, then lower.
    static double ToDouble(int upper, int lower)
    {
        var bits = ((long)upper << 32) | unchecked((uint)lower);
        return BitConverter.Int64BitsToDouble(bits);
    }

    static void PushDouble(IFungeExecutionContext ctx, double value)
    {
        var bits = BitConverter.DoubleToInt64Bits(value);
        ctx.Push(unchecked((int)(bits & 0xFFFFFFFFL)));
        ctx.Push(unchecked((int)(bits >> 32)));
    }

    [FingerprintInstruction('A', Description = "x y → (x+y) — Add (double precision)")]
    static void Add(int upper2, int lower2, int upper1, int lower1, IFungeExecutionContext ctx)
        => PushDouble(ctx, ToDouble(upper1, lower1) + ToDouble(upper2, lower2));

    [FingerprintInstruction('B', Description = "x → sin(x) — Sine (double precision)")]
    static void Sin(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Sin(ToDouble(upper, lower)));

    [FingerprintInstruction('C', Description = "x → cos(x) — Cosine (double precision)")]
    static void Cos(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Cos(ToDouble(upper, lower)));

    [FingerprintInstruction('D', Description = "x y → (x/y) — Divide (double precision)")]
    static void Divide(int upper2, int lower2, int upper1, int lower1, IFungeExecutionContext ctx)
        => PushDouble(ctx, ToDouble(upper1, lower1) / ToDouble(upper2, lower2));

    [FingerprintInstruction('E', Description = "x → asin(x) — Arc sine (double precision)")]
    static void Asin(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Asin(ToDouble(upper, lower)));

    [FingerprintInstruction('F', Description = "n → (double)n — Integer to double")]
    static void FromInt(int value, IFungeExecutionContext ctx)
        => PushDouble(ctx, (double)value);

    [FingerprintInstruction('G', Description = "x → atan(x) — Arc tangent (double precision)")]
    static void Atan(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Atan(ToDouble(upper, lower)));

    [FingerprintInstruction('H', Description = "x → acos(x) — Arc cosine (double precision)")]
    static void Acos(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Acos(ToDouble(upper, lower)));

    [FingerprintInstruction('I', Description = "x → (int)trunc(x) — Double to int")]
    static int Truncate(int upper, int lower)
        => (int)Math.Truncate(ToDouble(upper, lower));

    [FingerprintInstruction('K', Description = "x → ln(x) — Natural log (double precision)")]
    static void Ln(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Log(ToDouble(upper, lower)));

    [FingerprintInstruction('L', Description = "x → log10(x) — Base-10 log (double precision)")]
    static void Log10(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Log10(ToDouble(upper, lower)));

    [FingerprintInstruction('M', Description = "x y → (x*y) — Multiply (double precision)")]
    static void Multiply(int upper2, int lower2, int upper1, int lower1, IFungeExecutionContext ctx)
        => PushDouble(ctx, ToDouble(upper1, lower1) * ToDouble(upper2, lower2));

    [FingerprintInstruction('N', Description = "x → (-x) — Negate (double precision)")]
    static void Negate(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, -ToDouble(upper, lower));

    [FingerprintInstruction('P', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect,
        Description = "Pops x (two cells: upper first, then lower) and prints it; reflects if no output context is available (double precision).")]
    static async ValueTask Print(int upper, int lower, IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeOutputContext output)
        {
            // The adapter already popped the operands; push them back so
            // reflecting preserves the stack, as the pre-migration
            // handler checked the capability before popping.
            ctx.Push(lower);
            ctx.Push(upper);
            ctx.Reflect();
            return;
        }

        await output.WriteStringAsync(ToDouble(upper, lower).ToString(CultureInfo.InvariantCulture), cancellationToken);
    }

    [FingerprintInstruction('Q', Description = "x → sqrt(x) — Square root (double precision)")]
    static void Sqrt(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Sqrt(ToDouble(upper, lower)));

    [FingerprintInstruction('S', Description = "x y → (x-y) — Subtract (double precision)")]
    static void Subtract(int upper2, int lower2, int upper1, int lower1, IFungeExecutionContext ctx)
        => PushDouble(ctx, ToDouble(upper1, lower1) - ToDouble(upper2, lower2));

    [FingerprintInstruction('T', Description = "x → tan(x) — Tangent (double precision)")]
    static void Tan(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Tan(ToDouble(upper, lower)));

    [FingerprintInstruction('V', Description = "x → abs(x) — Absolute value (double precision)")]
    static void Abs(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Abs(ToDouble(upper, lower)));

    [FingerprintInstruction('X', Description = "x → exp(x) — Exponential (double precision)")]
    static void Exp(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Exp(ToDouble(upper, lower)));

    [FingerprintInstruction('Y', Description = "x y → (y^x) — Power (x on top) (double precision)")]
    static void Pow(int xUpper, int xLower, int yUpper, int yLower, IFungeExecutionContext ctx)
        // Y: x y — (y^x): x on top
        => PushDouble(ctx, Math.Pow(ToDouble(yUpper, yLower), ToDouble(xUpper, xLower)));
}
