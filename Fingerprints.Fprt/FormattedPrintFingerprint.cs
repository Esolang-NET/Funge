using System.Globalization;
using System.Text.RegularExpressions;

namespace Esolang.Funge.Fingerprints.Fprt;

/// <summary>
/// Provides the standard Funge-98 <c>FPRT</c> fingerprint (handprint <c>0x46505254</c>).
/// </summary>
public sealed partial class FormattedPrintFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"FPRT"</c>.
    /// </summary>
    public const string NAME = "FPRT";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    // The format string is program-controlled, so an unbounded width or
    // precision would allocate a giant string inside one instruction
    // (e.g. %1000000000d) before any host output limit could apply.
    // Formats beyond these caps reflect instead. The caps are far above
    // any practical formatted output (and above the MCP output cap).
    const int MaxFormatWidth = 100_000;
    const int MaxFormatPrecision = 1_000;

#if NET7_0_OR_GREATER
    [GeneratedRegex(@"%[^%]*[diouxXeEfgGsq]")]
    private static partial Regex FormatSpecifierRegex();
#else
    static Regex FormatSpecifierRegex() => new(@"%[^%]*[diouxXeEfgGsq]");
#endif

    static void Push0gnirts(IFungeExecutionContext ctx, string value)
    {
        ctx.Push(0);
        for (var i = 0; i < value.Length; i++)
            ctx.Push(value[i]);
    }

    static bool TryGetSingleSpecifier(string fmt, out Match match)
    {
        var matches = FormatSpecifierRegex().Matches(fmt);
        if (matches.Count != 1)
        {
            match = default!;
            return false;
        }

        match = matches[0];
        return true;
    }

    static string? FormatInteger(string fmt, int value)
    {
        if (!TryGetSingleSpecifier(fmt, out var m))
            return null;

        var spec = m.Value;
        var lastChar = spec[^1];
        var innerFmt = spec[1..^1]; // e.g. "05", ".3", etc.

        var result = lastChar switch
        {
            'd' or 'i' => ParsedFormat(innerFmt, value) is { } parsed ? parsed : null,
            'o' => Convert.ToString(value, 8),
            'u' => unchecked((uint)value).ToString(CultureInfo.InvariantCulture),
            'x' => value.ToString("x", CultureInfo.InvariantCulture),
            'X' => value.ToString("X", CultureInfo.InvariantCulture),
            _ => value.ToString(CultureInfo.InvariantCulture),
        };

        return result is null ? null : fmt.Replace(spec, result);
    }

    static string? ParsedFormat(string innerFmt, int value)
    {
        // Parse width and sign from innerFmt like "5", "-10", "+5", "05"
        if (string.IsNullOrEmpty(innerFmt))
            return value.ToString(CultureInfo.InvariantCulture);

        var zeroPad = innerFmt.Contains('0');
        var leftAlign = innerFmt.Contains('-');
        var widthStr = innerFmt.TrimStart('+', '-', '0', ' ');
        if (!int.TryParse(widthStr, out var width))
            return value.ToString(CultureInfo.InvariantCulture);
        if (width > MaxFormatWidth)
            return null;

        var s = value.ToString(CultureInfo.InvariantCulture);
        if (zeroPad && width > s.Length)
            s = s.PadLeft(width, '0');
        else if (leftAlign)
            s = s.PadRight(width);
        else if (width > 0)
            s = s.PadLeft(width);
        return s;
    }

    static string? FormatFloat(string fmt, float value)
    {
        if (!TryGetSingleSpecifier(fmt, out var m))
            return null;

        var spec = m.Value;
        var lastChar = spec[^1];
        var innerFmt = spec[1..^1];

        var precision = 6;
        if (innerFmt.Contains('.'))
        {
            var dotIdx = innerFmt.IndexOf('.');
            if (int.TryParse(innerFmt[(dotIdx + 1)..], out var p))
                precision = p;
        }
        if (precision is < 0 or > MaxFormatPrecision)
            return null;

        var result = lastChar switch
        {
            'e' => value.ToString($"e{precision}", CultureInfo.InvariantCulture),
            'E' => value.ToString($"E{precision}", CultureInfo.InvariantCulture),
            'g' or 'G' => value.ToString($"G{precision}", CultureInfo.InvariantCulture),
            _ => value.ToString($"F{precision}", CultureInfo.InvariantCulture),
        };
        return fmt.Replace(spec, result);
    }

    static string? FormatDouble(string fmt, double value)
    {
        if (!TryGetSingleSpecifier(fmt, out var m))
            return null;

        var spec = m.Value;
        var lastChar = spec[^1];
        var innerFmt = spec[1..^1];

        var precision = 6;
        if (innerFmt.Contains('.'))
        {
            var dotIdx = innerFmt.IndexOf('.');
            if (int.TryParse(innerFmt[(dotIdx + 1)..], out var p))
                precision = p;
        }
        if (precision is < 0 or > MaxFormatPrecision)
            return null;

        var result = lastChar switch
        {
            'e' => value.ToString($"e{precision}", CultureInfo.InvariantCulture),
            'E' => value.ToString($"E{precision}", CultureInfo.InvariantCulture),
            'g' or 'G' => value.ToString($"G{precision}", CultureInfo.InvariantCulture),
            _ => value.ToString($"F{precision}", CultureInfo.InvariantCulture),
        };
        return fmt.Replace(spec, result);
    }

    static string? FormatLong(string fmt, long value)
    {
        if (!TryGetSingleSpecifier(fmt, out var m))
            return null;

        var spec = m.Value;
        return fmt.Replace(spec, value.ToString(CultureInfo.InvariantCulture));
    }

    static string? FormatStringValue(string fmt, string value)
    {
        if (!TryGetSingleSpecifier(fmt, out var m))
            return null;

        var spec = m.Value;
        return fmt.Replace(spec, value);
    }

    static float Int32ToSingle(int bits) =>
#if NETSTANDARD2_0
        BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);
#else
        BitConverter.Int32BitsToSingle(bits);
#endif

    // The format string is popped first (0gnirts), then the value.
    // The formatted result is pushed back as a 0gnirts; an invalid
    // format reflects after all operands have been popped.
    [FingerprintInstruction('D', Effects = FingerprintEffects.MayReflect, Description = "Pop format_s, pop x_fp(FPDP two cells) → format as double")]
    static void FormatDouble(string fmt, int upper, int lower, IFungeExecutionContext ctx)
    {
        // FPDP: pop upper then lower
        var bits = ((long)upper << 32) | unchecked((uint)lower);
        var value = BitConverter.Int64BitsToDouble(bits);
        if (FormatDouble(fmt, value) is not { } formatted)
        {
            ctx.Reflect();
            return;
        }
        Push0gnirts(ctx, formatted);
    }

    [FingerprintInstruction('F', Effects = FingerprintEffects.MayReflect, Description = "Pop format_s, pop x_fp(FPSP one cell) → format as single float")]
    static void FormatFloat(string fmt, int bits, IFungeExecutionContext ctx)
    {
        var value = Int32ToSingle(bits);
        if (FormatFloat(fmt, value) is not { } formatted)
        {
            ctx.Reflect();
            return;
        }
        Push0gnirts(ctx, formatted);
    }

    [FingerprintInstruction('I', Effects = FingerprintEffects.MayReflect, Description = "Pop format_s, pop n(int) → format integer")]
    static void FormatInteger(string fmt, int value, IFungeExecutionContext ctx)
    {
        if (FormatInteger(fmt, value) is not { } formatted)
        {
            ctx.Reflect();
            return;
        }
        Push0gnirts(ctx, formatted);
    }

    [FingerprintInstruction('L', Effects = FingerprintEffects.MayReflect,
        Description = "Pop format_s, pop x_L(LONG two cells: high then low) → format as long")]
    static void FormatLong(string fmt, int high, int low, IFungeExecutionContext ctx)
    {
        // LONG: pop high then low
        var value = ((long)high << 32) | unchecked((uint)low);
        if (FormatLong(fmt, value) is not { } formatted)
        {
            ctx.Reflect();
            return;
        }

        Push0gnirts(ctx, formatted);
    }

    [FingerprintInstruction('S', Effects = FingerprintEffects.MayReflect, Description = "Pop format_s, pop str_s → format string")]
    static void FormatString(string fmt, string value, IFungeExecutionContext ctx)
    {
        if (FormatStringValue(fmt, value) is not { } formatted)
        {
            ctx.Reflect();
            return;
        }

        Push0gnirts(ctx, formatted);
    }
}
