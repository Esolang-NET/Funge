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

    [FingerprintInstruction('A')]
    static void Add(int upper2, int lower2, int upper1, int lower1, IFungeExecutionContext ctx)
        => PushDouble(ctx, ToDouble(upper1, lower1) + ToDouble(upper2, lower2));

    [FingerprintInstruction('B')]
    static void Sin(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Sin(ToDouble(upper, lower)));

    [FingerprintInstruction('C')]
    static void Cos(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Cos(ToDouble(upper, lower)));

    [FingerprintInstruction('D')]
    static void Divide(int upper2, int lower2, int upper1, int lower1, IFungeExecutionContext ctx)
        => PushDouble(ctx, ToDouble(upper1, lower1) / ToDouble(upper2, lower2));

    [FingerprintInstruction('E')]
    static void Asin(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Asin(ToDouble(upper, lower)));

    [FingerprintInstruction('F')]
    static void FromInt(int value, IFungeExecutionContext ctx)
        => PushDouble(ctx, (double)value);

    [FingerprintInstruction('G')]
    static void Atan(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Atan(ToDouble(upper, lower)));

    [FingerprintInstruction('H')]
    static void Acos(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Acos(ToDouble(upper, lower)));

    [FingerprintInstruction('I')]
    static int Truncate(int upper, int lower)
        => (int)Math.Truncate(ToDouble(upper, lower));

    [FingerprintInstruction('K')]
    static void Ln(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Log(ToDouble(upper, lower)));

    [FingerprintInstruction('L')]
    static void Log10(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Log10(ToDouble(upper, lower)));

    [FingerprintInstruction('M')]
    static void Multiply(int upper2, int lower2, int upper1, int lower1, IFungeExecutionContext ctx)
        => PushDouble(ctx, ToDouble(upper1, lower1) * ToDouble(upper2, lower2));

    [FingerprintInstruction('N')]
    static void Negate(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, -ToDouble(upper, lower));

    [FingerprintInstruction('P', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect)]
    static async ValueTask Print(int upper, int lower, IFungeExecutionContext ctx)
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

        await output.WriteStringAsync(ToDouble(upper, lower).ToString(CultureInfo.InvariantCulture));
    }

    [FingerprintInstruction('Q')]
    static void Sqrt(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Sqrt(ToDouble(upper, lower)));

    [FingerprintInstruction('S')]
    static void Subtract(int upper2, int lower2, int upper1, int lower1, IFungeExecutionContext ctx)
        => PushDouble(ctx, ToDouble(upper1, lower1) - ToDouble(upper2, lower2));

    [FingerprintInstruction('T')]
    static void Tan(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Tan(ToDouble(upper, lower)));

    [FingerprintInstruction('V')]
    static void Abs(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Abs(ToDouble(upper, lower)));

    [FingerprintInstruction('X')]
    static void Exp(int upper, int lower, IFungeExecutionContext ctx)
        => PushDouble(ctx, Math.Exp(ToDouble(upper, lower)));

    [FingerprintInstruction('Y')]
    static void Pow(int xUpper, int xLower, int yUpper, int yLower, IFungeExecutionContext ctx)
        // Y: x y — (y^x): x on top
        => PushDouble(ctx, Math.Pow(ToDouble(yUpper, yLower), ToDouble(xUpper, xLower)));
}
