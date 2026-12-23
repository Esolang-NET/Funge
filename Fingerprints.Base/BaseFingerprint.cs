namespace Esolang.Funge.Fingerprints.Base;

/// <summary>
/// Provides the standard Funge-98 <c>BASE</c> fingerprint (handprint <c>0x42415345</c>).
/// </summary>
public sealed partial class BaseFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"BASE"</c>.
    /// </summary>
    public const string NAME = "BASE";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    // The BASE specification covers bases 2 through 36 (digits
    // above 9 are A-Z) and reflects outside that range.
    static bool IsValidBase(int numberBase) => numberBase is >= 2 and <= 36;

    static async ValueTask WriteInBase(
        IFungeOutputContext output, int value, int numberBase,
        CancellationToken cancellationToken)
        => await output.WriteStringAsync(
            FormatInBase(value, numberBase), cancellationToken);

    static string FormatInBase(int value, int numberBase)
    {
        // Bases 2/8/10/16 keep the established Convert form
        // (two's complement for negative values in 2/8/16); other
        // bases use sign-magnitude with A-Z digits.
        if (numberBase is 2 or 8 or 10 or 16)
            return (Convert.ToString(value, numberBase) ?? "0").ToUpperInvariant();

        const string digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        var magnitude = Math.Abs((long)value);
        var chars = new List<char>();
        do
        {
            chars.Add(digits[(int)(magnitude % numberBase)]);
            magnitude /= numberBase;
        } while (magnitude > 0);
        if (value < 0)
            chars.Add('-');
        chars.Reverse();
        return new string([.. chars]);
    }

    static bool TryParseInBase(string text, int numberBase, out int value)
    {
        if (numberBase is 2 or 8 or 10 or 16)
        {
            try
            {
                value = Convert.ToInt32(text, numberBase);
                return true;
            }
            catch
            {
                value = 0;
                return false;
            }
        }

        value = 0;
        var index = 0;
        var negative = false;
        if (index < text.Length && text[index] is '+' or '-')
        {
            negative = text[index] == '-';
            index++;
        }
        if (index == text.Length)
            return false;

        long magnitude = 0;
        for (; index < text.Length; index++)
        {
            var digit = text[index] switch
            {
                >= '0' and <= '9' => text[index] - '0',
                >= 'A' and <= 'Z' => text[index] - 'A' + 10,
                >= 'a' and <= 'z' => text[index] - 'a' + 10,
                _ => -1,
            };
            if (digit < 0 || digit >= numberBase)
                return false;
            magnitude = magnitude * numberBase + digit;
            if (magnitude > (negative ? 2147483648L : int.MaxValue))
                return false;
        }
        value = negative ? (int)-magnitude : (int)magnitude;
        return true;
    }

    // The generated adapter pops the declared operands before the handler
    // runs, while the pre-migration handlers checked the input/output
    // capability first and reflected without popping. Pushing the operands
    // back before reflecting preserves that stack state (in normal stack
    // mode) when the capability is missing.
    static void PushBackAndReflect(IFungeExecutionContext ctx, int value)
    {
        ctx.Push(value);
        ctx.Reflect();
    }

    /// <summary>
    /// B	(n -- )	Output top of stack in binary
    /// </summary>
    [FingerprintInstruction('B', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect, Description = "Output the top stack value in binary.")]
    static async ValueTask OutputTopOfStackInBinary(int value, IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeOutputContext output)
        {
            PushBackAndReflect(ctx, value);
            return;
        }

        await WriteInBase(output, value, 2, cancellationToken);
    }

    /// <summary>
    /// H	(n -- )	Output top of stack in hex
    /// </summary>
    [FingerprintInstruction('H', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect,
        Description = "Output the top stack value in hexadecimal.")]
    static async ValueTask OutputTopOfStackInHex(int value, IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeOutputContext output)
        {
            PushBackAndReflect(ctx, value);
            return;
        }

        await WriteInBase(output, value, 16, cancellationToken);
    }

    /// <summary>
    /// I	(b -- n)	Read input in specified base
    /// </summary>
    [FingerprintInstruction('I', Effects = FingerprintEffects.InputLine | FingerprintEffects.MayReflect,
        Description = "Read one input line using the specified base (2-36) and push the parsed value; reflects on an invalid base or EOF.")]
    static async ValueTask ReadInputInSpecifiedBase(int baseVal, IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeInputContext input)
        {
            PushBackAndReflect(ctx, baseVal);
            return;
        }

        if (!IsValidBase(baseVal))
        {
            ctx.Reflect();
            return;
        }

        var line = await input.ReadLineAsync(cancellationToken);
        if (line is null)
        {
            ctx.Reflect();
            return;
        }

        ctx.Push(TryParseInBase(line.Trim(), baseVal, out var value) ? value : 0);
    }

    /// <summary>
    /// N	(n b -- )	Output n in base b
    /// </summary>
    [FingerprintInstruction('N', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect, Description = "Output n in base b (2-36); reflects on an invalid base.")]
    static async ValueTask OutputNInBaseB(int numberBase, int number, IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeOutputContext output)
        {
            ctx.Push(number);
            PushBackAndReflect(ctx, numberBase);
            return;
        }

        if (!IsValidBase(numberBase))
        {
            ctx.Reflect();
            return;
        }

        await WriteInBase(output, number, numberBase, cancellationToken);
    }

    /// <summary>
    /// O	(n -- )	Output top of stack in octal
    /// </summary>
    [FingerprintInstruction('O', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect, Description = "Output the top stack value in octal.")]
    static async ValueTask OutputTopOfStackInOctal(int value, IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeOutputContext output)
        {
            PushBackAndReflect(ctx, value);
            return;
        }

        await WriteInBase(output, value, 8, cancellationToken);
    }
}
