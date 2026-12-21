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

    static async ValueTask WriteInBase(IFungeOutputContext output, int value, int numberBase)
        => await output.WriteStringAsync((Convert.ToString(value, numberBase) ?? "0").ToUpperInvariant());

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
    static async ValueTask OutputTopOfStackInBinary(int value, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeOutputContext output)
        {
            PushBackAndReflect(ctx, value);
            return;
        }

        await WriteInBase(output, value, 2);
    }

    /// <summary>
    /// H	(n -- )	Output top of stack in hex
    /// </summary>
    [FingerprintInstruction('H', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect,
        Description = "Output the top stack value in hexadecimal.")]
    static async ValueTask OutputTopOfStackInHex(int value, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeOutputContext output)
        {
            PushBackAndReflect(ctx, value);
            return;
        }

        await WriteInBase(output, value, 16);
    }

    /// <summary>
    /// I	(b -- n)	Read input in specified base
    /// </summary>
    [FingerprintInstruction('I', Effects = FingerprintEffects.InputLine | FingerprintEffects.MayReflect,
        Description = "Read one input line using the specified base and push the parsed value.")]
    static async ValueTask ReadInputInSpecifiedBase(int baseVal, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeInputContext input)
        {
            PushBackAndReflect(ctx, baseVal);
            return;
        }

        var line = await input.ReadLineAsync();
        if (line is null)
        {
            ctx.Reflect();
            return;
        }

        try
        {
            ctx.Push(Convert.ToInt32(line.Trim(), baseVal));
        }
        catch
        {
            ctx.Push(0);
        }
    }

    /// <summary>
    /// N	(n b -- )	Output n in base b
    /// </summary>
    [FingerprintInstruction('N', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect, Description = "Output n in base b.")]
    static async ValueTask OutputNInBaseB(int numberBase, int number, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeOutputContext output)
        {
            ctx.Push(number);
            PushBackAndReflect(ctx, numberBase);
            return;
        }

        await WriteInBase(output, number, numberBase);
    }

    /// <summary>
    /// O	(n -- )	Output top of stack in octal
    /// </summary>
    [FingerprintInstruction('O', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect, Description = "Output the top stack value in octal.")]
    static async ValueTask OutputTopOfStackInOctal(int value, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeOutputContext output)
        {
            PushBackAndReflect(ctx, value);
            return;
        }

        await WriteInBase(output, value, 8);
    }
}
