using System.Globalization;

namespace Esolang.Funge.Fingerprints.Imth;

/// <summary>
/// Provides the standard Funge-98 <c>IMTH</c> fingerprint (handprint <c>0x494D5448</c>).
/// </summary>
public sealed partial class IntegerMathFingerprint(string? name = null) : IFingerprint
{
    const int CellBitWidth = sizeof(int) * 8;
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"IMTH"</c>.
    /// </summary>
    public const string NAME = "IMTH";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    // A negative count reflects in the generated adapter after popping only
    // the count, matching the pre-migration handler; a zero count averages
    // to 0 without popping anything further.
    [FingerprintInstruction('A', Description = "Average the top n values, treating missing stack entries as 0.")]
    static int Average(CountedCells values)
        => values.Cells.Count == 0 ? 0 : SumValues(values.Cells) / values.Cells.Count;

    [FingerprintInstruction('B', Description = "Absolute value.")]
    static int AbsoluteValue(int value)
        => value == int.MinValue ? value : Math.Abs(value);

    [FingerprintInstruction('C', Description = "Multiply by 100.")]
    static int MultiplyByHundred(int value) => Multiply(value, 100);

    [FingerprintInstruction('D', Description = "Decrement toward zero.")]
    static int DecrementTowardsZero(int value)
        => value switch
        {
            > 0 => value - 1,
            < 0 => value + 1,
            _ => 0,
        };

    [FingerprintInstruction('E', Description = "Multiply by 10000.")]
    static int MultiplyByTenThousand(int value) => Multiply(value, 10000);

    [FingerprintInstruction('F', Effects = FingerprintEffects.MayReflect, Description = "Factorial. Reflects on negative input.")]
    static void Factorial(int value, IFungeExecutionContext ctx)
    {
        if (value < 0)
        {
            ctx.Reflect();
            return;
        }

        var result = 1;
        while (value > 0)
        {
            result = unchecked(result * value);
            value--;
        }

        ctx.Push(result);
    }

    [FingerprintInstruction('G', Description = "Sign function (-1, 0, 1).")]
    static int Sign(int value)
        => value switch
        {
            > 0 => 1,
            < 0 => -1,
            _ => 0,
        };

    [FingerprintInstruction('H', Description = "Multiply by 1000.")]
    static int MultiplyByThousand(int value) => Multiply(value, 1000);

    [FingerprintInstruction('I', Description = "Increment away from zero.")]
    static int IncrementAwayFromZero(int value)
        => value switch
        {
            > 0 => value + 1,
            < 0 => value - 1,
            _ => 0,
        };

    [FingerprintInstruction('L', Description = "Arithmetic left shift. Negative counts reverse the shift direction.")]
    static int ShiftLeft(int count, int value)
    {
        var shift = NormalizeShiftCount(count);
        return count < 0 ? value >> shift : value << shift;
    }

    // A non-positive count reflects: negative in the generated adapter
    // (after popping only the count), zero here.
    [FingerprintInstruction('N', Description = "Minimum of the top n values. Reflects when n <= 0.")]
    static void Minimum(CountedCells values, IFungeExecutionContext ctx)
        => MinMax(values, ctx, isMaximum: false);

    [FingerprintInstruction('R', Description = "Arithmetic right shift. Negative counts reverse the shift direction.")]
    static int ShiftRight(int count, int value)
    {
        var shift = NormalizeShiftCount(count);
        return count < 0 ? value << shift : value >> shift;
    }

    [FingerprintInstruction('S', Description = "Sum the top n values, treating missing stack entries as 0.")]
    static int Sum(CountedCells values) => SumValues(values.Cells);

    [FingerprintInstruction('T', Description = "Multiply by 10.")]
    static int MultiplyByTen(int value) => Multiply(value, 10);

    [FingerprintInstruction('U', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect,
        Description = "Print the top value as an unsigned decimal integer followed by a space.")]
    static async ValueTask UnsignedPrint(int value, IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeOutputContext output)
        {
            // The capability check preceded the pop before migration;
            // restore the operand so reflecting leaves the stack unchanged.
            ctx.Push(value);
            ctx.Reflect();
            return;
        }

        await output.WriteStringAsync($"{unchecked((uint)value).ToString(CultureInfo.InvariantCulture)} ", cancellationToken);
    }

    [FingerprintInstruction('X', Description = "Maximum of the top n values. Reflects when n <= 0.")]
    static void Maximum(CountedCells values, IFungeExecutionContext ctx)
        => MinMax(values, ctx, isMaximum: true);

    [FingerprintInstruction('Z', Description = "Negate.")]
    static int Negate(int value) => unchecked(-value);

    static int Multiply(int value, int factor)
        => unchecked(value * factor);

    static int SumValues(IReadOnlyList<int> values)
    {
        var sum = 0;
        foreach (var value in values)
            sum = unchecked(sum + value);

        return sum;
    }

    static void MinMax(CountedCells values, IFungeExecutionContext ctx, bool isMaximum)
    {
        if (values.Cells.Count == 0)
        {
            ctx.Reflect();
            return;
        }

        var result = values.Cells[0];
        for (var i = 1; i < values.Cells.Count; i++)
        {
            var value = values.Cells[i];
            result = isMaximum ? Math.Max(result, value) : Math.Min(result, value);
        }

        ctx.Push(result);
    }

    static int NormalizeShiftCount(int count)
        => (int)(Math.Abs((long)count) % CellBitWidth);
}
