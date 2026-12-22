using System.Globalization;

namespace Esolang.Funge.Fingerprints.Cpli;

/// <summary>
/// Provides the standard Funge-98 <c>CPLI</c> fingerprint (handprint <c>0x43504C49</c>).
/// </summary>
public sealed partial class ComplexIntegerFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"CPLI"</c>.
    /// </summary>
    public const string NAME = "CPLI";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    // Stack layout: real (lower), imag (upper).
    // For binary ops the pop order is imag2, real2, imag1, real1.
    static void PushComplex(IFungeExecutionContext ctx, int real, int imag)
    {
        ctx.Push(real);
        ctx.Push(imag);
    }

    [FingerprintInstruction('A', Description = "Add: (a+bi)+(c+di) → push (a+c), (b+d)")]
    static void Add(int imag2, int real2, int imag1, int real1, IFungeExecutionContext ctx)
        => PushComplex(ctx, unchecked(real1 + real2), unchecked(imag1 + imag2));

    [FingerprintInstruction('D', Effects = FingerprintEffects.MayReflect, Description = "Divide (truncated): (a+bi)/(c+di); reflect if c==0 and d==0")]
    static void Divide(int imag2, int real2, int imag1, int real1, IFungeExecutionContext ctx)
    {
        if (real2 == 0 && imag2 == 0)
        {
            ctx.Reflect();
            return;
        }

        var denom = real2 * real2 + imag2 * imag2;
        var realPart = (int)Math.Truncate((double)(real1 * real2 + imag1 * imag2) / denom);
        var imagPart = (int)Math.Truncate((double)(imag1 * real2 - real1 * imag2) / denom);
        PushComplex(ctx, realPart, imagPart);
    }

    [FingerprintInstruction('M', Description = "Multiply: (a+bi)*(c+di) → push (ac-bd), (ad+bc)")]
    static void Multiply(int imag2, int real2, int imag1, int real1, IFungeExecutionContext ctx)
        // (a+bi)*(c+di) = (ac-bd) + (ad+bc)i
        => PushComplex(
            ctx,
            unchecked(real1 * real2 - imag1 * imag2),
            unchecked(real1 * imag2 + imag1 * real2));

    [FingerprintInstruction('O', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect,
        Description = "Output: pop b(imag), pop a(real) → print \"a+bi\"; reflect if no IFungeOutputContext")]
    static async ValueTask Output(int imag, int real, IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeOutputContext output)
        {
            // The adapter already popped the operands; push them back so
            // reflecting preserves the stack, as the pre-migration
            // handler checked the capability before popping.
            ctx.Push(real);
            ctx.Push(imag);
            ctx.Reflect();
            return;
        }

        await output.WriteStringAsync(string.Format(CultureInfo.InvariantCulture, "{0}+{1}i", real, imag), cancellationToken);
    }

    [FingerprintInstruction('S', Description = "Subtract: (a+bi)-(c+di) → push (a-c), (b-d)")]
    static void Subtract(int imag2, int real2, int imag1, int real1, IFungeExecutionContext ctx)
        => PushComplex(ctx, unchecked(real1 - real2), unchecked(imag1 - imag2));

    [FingerprintInstruction('V', Description = "Magnitude: pop b, pop a → push (int)sqrt(a²+b²)")]
    static int Magnitude(int imag, int real)
        => (int)Math.Sqrt((double)real * real + (double)imag * imag);
}
