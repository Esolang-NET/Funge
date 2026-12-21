namespace Esolang.Funge.Fingerprints.Fixp;

/// <summary>
/// Provides the standard Funge-98 <c>FIXP</c> fingerprint (handprint <c>0x46495850</c>).
/// </summary>
public sealed partial class FixedPointFingerprint(string? name = null) : IFingerprint
{
    const int Scale = 10000;
    const double DegreesPerRadian = 180.0 / Math.PI;
    const double RadiansPerDegree = Math.PI / 180.0;

    readonly object _randomLock = new();
    readonly Random _random = new();
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"FIXP"</c>.
    /// </summary>
    public const string NAME = "FIXP";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    [FingerprintInstruction('A', Description = "Bitwise AND.")]
    static int BitwiseAnd(int right, int left) => left & right;

    [FingerprintInstruction('B', Effects = FingerprintEffects.MayReflect, Description = "Arc cosine: input/output use scale 10000, output in degrees.")]
    static void ArcCosine(int value, IFungeExecutionContext ctx)
    {
        if (!TryGetUnitInput(ctx, value, out var normalized))
            return;

        TryPushRounded(ctx, Math.Acos(normalized) * DegreesPerRadian * Scale);
    }

    [FingerprintInstruction('C', Effects = FingerprintEffects.MayReflect, Description = "Cosine: input in scaled degrees, output scaled by 10000.")]
    static void Cosine(int value, IFungeExecutionContext ctx)
        => TryPushRounded(ctx, Math.Cos(ToRadians(value)) * Scale);

    [FingerprintInstruction('D', Effects = FingerprintEffects.Random,
        Description = "Random integer in [0,n) for positive n, [n,0) for negative n, or 0 for n = 0.")]
    void RandomInteger(int value, IFungeExecutionContext ctx)
    {
        if (value == 0)
        {
            ctx.Push(0);
            return;
        }

        lock (_randomLock)
        {
            ctx.Push(value > 0 ? _random.Next(value) : value + _random.Next(-value));
        }
    }

    [FingerprintInstruction('I', Effects = FingerprintEffects.MayReflect, Description = "Sine: input in scaled degrees, output scaled by 10000.")]
    static void Sine(int value, IFungeExecutionContext ctx)
        => TryPushRounded(ctx, Math.Sin(ToRadians(value)) * Scale);

    [FingerprintInstruction('J', Effects = FingerprintEffects.MayReflect, Description = "Arc sine: input/output use scale 10000, output in degrees.")]
    static void ArcSine(int value, IFungeExecutionContext ctx)
    {
        if (!TryGetUnitInput(ctx, value, out var normalized))
            return;

        TryPushRounded(ctx, Math.Asin(normalized) * DegreesPerRadian * Scale);
    }

    [FingerprintInstruction('N', Description = "Negate.")]
    static int Negate(int value) => unchecked(-value);

    [FingerprintInstruction('O', Description = "Bitwise OR.")]
    static int BitwiseOr(int right, int left) => left | right;

    [FingerprintInstruction('P', Effects = FingerprintEffects.MayReflect, Description = "Multiply by pi, truncating any fractional part.")]
    static void MultiplyByPi(int value, IFungeExecutionContext ctx)
        => TryPushTruncated(ctx, Math.PI * value);

    [FingerprintInstruction('Q', Effects = FingerprintEffects.MayReflect, Description = "Integer square root, truncating any fractional part.")]
    static void SquareRoot(int value, IFungeExecutionContext ctx)
    {
        if (value < 0)
        {
            ctx.Reflect();
            return;
        }

        TryPushTruncated(ctx, Math.Sqrt(value));
    }

    [FingerprintInstruction('R', Effects = FingerprintEffects.MayReflect,
        Description = "Integer power with negative exponents collapsing to 0 except for bases 1 and -1.")]
    static void Power(int exponent, int basis, IFungeExecutionContext ctx)
    {
        if (basis == 0 && exponent <= 0)
        {
            ctx.Reflect();
            return;
        }

        if (exponent < 0)
        {
            ctx.Push(basis switch
            {
                1 => 1,
                -1 => (exponent & 1) == 0 ? 1 : -1,
                _ => 0,
            });
            return;
        }

        var result = 1;
        var power = basis;
        var remaining = exponent;
        while (remaining > 0)
        {
            if ((remaining & 1) != 0)
                result = unchecked(result * power);

            remaining >>= 1;
            if (remaining != 0)
                power = unchecked(power * power);
        }

        ctx.Push(result);
    }

    [FingerprintInstruction('S', Description = "Sign (-1, 0, 1).")]
    static int Sign(int value) => value switch
    {
        > 0 => 1,
        < 0 => -1,
        _ => 0,
    };

    [FingerprintInstruction('T', Effects = FingerprintEffects.MayReflect, Description = "Tangent: input in scaled degrees, output scaled by 10000.")]
    static void Tangent(int value, IFungeExecutionContext ctx)
    {
        var radians = ToRadians(value);
        if (Math.Abs(Math.Cos(radians)) < 1e-12)
        {
            ctx.Reflect();
            return;
        }

        TryPushRounded(ctx, Math.Tan(radians) * Scale);
    }

    [FingerprintInstruction('U', Effects = FingerprintEffects.MayReflect, Description = "Arc tangent: input/output use scale 10000, output in degrees.")]
    static void ArcTangent(int value, IFungeExecutionContext ctx)
        => TryPushRounded(ctx, Math.Atan(value / (double)Scale) * DegreesPerRadian * Scale);

    [FingerprintInstruction('V', Description = "Absolute value.")]
    static int AbsoluteValue(int value)
        => value == int.MinValue ? value : Math.Abs(value);

    [FingerprintInstruction('X', Description = "Bitwise XOR.")]
    static int BitwiseExclusiveOr(int right, int left) => left ^ right;

    static double ToRadians(int scaledDegrees)
        => scaledDegrees / (double)Scale * RadiansPerDegree;

    static bool TryGetUnitInput(IFungeExecutionContext ctx, int value, out double normalized)
    {
        if (value is < -Scale or > Scale)
        {
            normalized = 0;
            ctx.Reflect();
            return false;
        }

        normalized = value / (double)Scale;
        return true;
    }

    static void TryPushRounded(IFungeExecutionContext ctx, double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value < int.MinValue || value > int.MaxValue)
        {
            ctx.Reflect();
            return;
        }

        ctx.Push((int)Math.Round(value, MidpointRounding.AwayFromZero));
    }

    static void TryPushTruncated(IFungeExecutionContext ctx, double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value < int.MinValue || value > int.MaxValue)
        {
            ctx.Reflect();
            return;
        }

        ctx.Push((int)Math.Truncate(value));
    }
}
