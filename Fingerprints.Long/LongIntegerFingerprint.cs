using System.Globalization;

namespace Esolang.Funge.Fingerprints.Long;

/// <summary>
/// Provides the standard Funge-98 <c>LONG</c> fingerprint (handprint <c>0x4C4F4E47</c>).
/// </summary>
public sealed partial class LongIntegerFingerprint(string? name = null) : IFingerprint
{
    const int LongBitWidth = sizeof(long) * 8;
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"LONG"</c>.
    /// </summary>
    public const string NAME = "LONG";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    // A long operand is two cells: the low cell is popped first, then the
    // high cell. Results are pushed high cell first, then low cell.
    static long ToLong(int low, int high)
        => ((long)high << 32) | unchecked((uint)low);

    static void PushLong(IFungeExecutionContext ctx, long value)
    {
        ctx.Push(unchecked((int)(value >> 32)));
        ctx.Push(unchecked((int)value));
    }

    static int NormalizeShiftCount(int count)
        => (int)(Math.Abs((long)count) % LongBitWidth);

    [FingerprintInstruction('A', Description = "Add two long integers.")]
    static void Add(int rightLow, int rightHigh, int leftLow, int leftHigh, IFungeExecutionContext ctx)
        => PushLong(ctx, unchecked(ToLong(leftLow, leftHigh) + ToLong(rightLow, rightHigh)));

    [FingerprintInstruction('B', Description = "Absolute value.")]
    static void AbsoluteValue(int low, int high, IFungeExecutionContext ctx)
    {
        var value = ToLong(low, high);
        PushLong(ctx, value == long.MinValue ? value : Math.Abs(value));
    }

    [FingerprintInstruction('D', Description = "Divide two long integers. Division by zero yields zero.")]
    static void Divide(int divisorLow, int divisorHigh, int dividendLow, int dividendHigh, IFungeExecutionContext ctx)
    {
        var divisor = ToLong(divisorLow, divisorHigh);
        var dividend = ToLong(dividendLow, dividendHigh);
        PushLong(ctx, divisor == 0 ? 0 : dividend / divisor);
    }

    [FingerprintInstruction('E', Description = "Sign-extend a single cell to a long integer.")]
    static void SignExtend(int value, IFungeExecutionContext ctx)
        => PushLong(ctx, value);

    [FingerprintInstruction('L', Description = "Arithmetic left shift. Negative counts shift right.")]
    static void ShiftLeft(int count, int low, int high, IFungeExecutionContext ctx)
    {
        var value = ToLong(low, high);
        var shift = NormalizeShiftCount(count);
        PushLong(ctx, count < 0 ? value >> shift : value << shift);
    }

    [FingerprintInstruction('M', Description = "Multiply two long integers.")]
    static void Multiply(int rightLow, int rightHigh, int leftLow, int leftHigh, IFungeExecutionContext ctx)
        => PushLong(ctx, unchecked(ToLong(leftLow, leftHigh) * ToLong(rightLow, rightHigh)));

    [FingerprintInstruction('N', Description = "Negate.")]
    static void Negate(int low, int high, IFungeExecutionContext ctx)
        => PushLong(ctx, unchecked(-ToLong(low, high)));

    [FingerprintInstruction('O', Description = "Modulo. Division by zero yields zero.")]
    static void Modulo(int divisorLow, int divisorHigh, int dividendLow, int dividendHigh, IFungeExecutionContext ctx)
    {
        var divisor = ToLong(divisorLow, divisorHigh);
        var dividend = ToLong(dividendLow, dividendHigh);
        PushLong(ctx, divisor == 0 ? 0 : dividend % divisor);
    }

    [FingerprintInstruction('P', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect,
        Description = "Print a long integer followed by a space.")]
    static async ValueTask Print(int low, int high, IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeOutputContext output)
        {
            // The operands were popped before the capability check could
            // run; push them back so the reflect leaves the stack untouched.
            ctx.Push(high);
            ctx.Push(low);
            ctx.Reflect();
            return;
        }

        await output.WriteStringAsync($"{ToLong(low, high).ToString(CultureInfo.InvariantCulture)} ", cancellationToken);
    }

    [FingerprintInstruction('R', Description = "Arithmetic right shift. Negative counts shift left.")]
    static void ShiftRight(int count, int low, int high, IFungeExecutionContext ctx)
    {
        var value = ToLong(low, high);
        var shift = NormalizeShiftCount(count);
        PushLong(ctx, count < 0 ? value << shift : value >> shift);
    }

    [FingerprintInstruction('S', Description = "Subtract two long integers.")]
    static void Subtract(int rightLow, int rightHigh, int leftLow, int leftHigh, IFungeExecutionContext ctx)
        => PushLong(ctx, unchecked(ToLong(leftLow, leftHigh) - ToLong(rightLow, rightHigh)));

    [FingerprintInstruction('Z', Effects = FingerprintEffects.MayReflect, Description = "Parse a 0gnirts decimal integer into a long integer.")]
    static void AsciiToLong(string value, IFungeExecutionContext ctx)
    {
        if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
        {
            ctx.Reflect();
            return;
        }

        PushLong(ctx, result);
    }
}
