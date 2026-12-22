namespace Esolang.Funge.Fingerprints.Strn;

/// <summary>
/// Provides the standard Funge-98 <c>STRN</c> fingerprint (handprint <c>0x5354524E</c>).
/// </summary>
public sealed partial class StringFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"STRN"</c>.
    /// </summary>
    public const string NAME = "STRN";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    static void Push0gnirts(IFungeExecutionContext ctx, string value)
    {
        ctx.Push(0);
        for (var i = 0; i < value.Length; i++)
            ctx.Push(value[i]);
    }

    // The generated adapter pops the declared operands before the handler
    // runs, while the pre-migration handlers checked capabilities first
    // and reflected without popping. Pushing the operands back before
    // reflecting preserves that stack state (in normal stack mode) when a
    // capability is missing.
    static void PushBackAndReflect(IFungeExecutionContext ctx, string value)
    {
        Push0gnirts(ctx, value);
        ctx.Reflect();
    }

    [FingerprintInstruction('A', Description = "Append two 0gnirts values.")]
    static string Append(string upper, string lower) => upper + lower;

    [FingerprintInstruction('C', Description = "Compare two 0gnirts values lexically and push the signed difference.")]
    static int Compare(string upper, string lower) => CompareStrings(upper, lower);

    static int CompareStrings(string upper, string lower)
    {
        var max = Math.Max(upper.Length, lower.Length);
        for (var i = 0; i <= max; i++)
        {
            var upperChar = i < upper.Length ? upper[i] : '\0';
            var lowerChar = i < lower.Length ? lower[i] : '\0';
            var diff = upperChar - lowerChar;
            if (diff != 0)
                return diff;
        }

        return 0;
    }

    [FingerprintInstruction('D', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect, Description = "Output a 0gnirts value.")]
    static async ValueTask Display(string value, IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeOutputContext output)
        {
            PushBackAndReflect(ctx, value);
            return;
        }

        await output.WriteStringAsync(value, cancellationToken);
    }

    [FingerprintInstruction('F', Description = "Search for one 0gnirts inside another and push the matching suffix, or an empty 0gnirts.")]
    static string Search(string upper, string lower)
    {
        var index = upper.IndexOf(lower, StringComparison.Ordinal);
        return index >= 0 ? upper[index..] : string.Empty;
    }

    static bool TryGetSpaceOffsetContexts(
        IFungeExecutionContext ctx,
        out IFungeSpaceContext space,
        out IFungeStorageOffsetContext offset)
    {
        if (ctx is not IFungeSpaceContext foundSpace
            || ctx is not IFungeStorageOffsetContext foundOffset)
        {
            space = null!;
            offset = null!;
            return false;
        }

        space = foundSpace;
        offset = foundOffset;
        return true;
    }

    [FingerprintInstruction('G', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect,
        Description = "Read a null-terminated string from funge-space at Va + storage offset.")]
    static void Get(VectorOperand vector, IFungeExecutionContext ctx)
    {
        if (!TryGetSpaceOffsetContexts(ctx, out var space, out var offset))
        {
            // The adapter already required the vector capability (as the
            // pre-migration handler did before popping), so it is present.
            ((IFungeVectorContext)ctx).PushVector(vector.X, vector.Y, vector.Z);
            ctx.Reflect();
            return;
        }

        var (x, y, z) = (vector.X, vector.Y, vector.Z);
        var (offsetX, offsetY, offsetZ) = offset.StorageOffset;
        List<char> chars = [];
        while (true)
        {
            var value = space.GetCell(x + offsetX, y + offsetY, z + offsetZ);
            if (value == 0)
                break;

            chars.Add((char)value);
            x++;
        }

        Push0gnirts(ctx, new string([.. chars]));
    }

    [FingerprintInstruction('I', Effects = FingerprintEffects.InputLine | FingerprintEffects.MayReflect,
        Description = "Read one input line as a 0gnirts value.")]
    static async ValueTask Input(IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeInputContext input)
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

        Push0gnirts(ctx, line);
    }

    [FingerprintInstruction('L', Effects = FingerprintEffects.MayReflect, Description = "Push the leftmost n characters of a 0gnirts value.")]
    static void Left(int n, string s, IFungeExecutionContext ctx)
    {
        if (n < 0)
        {
            ctx.Reflect();
            return;
        }

        Push0gnirts(ctx, s[..Math.Min(n, s.Length)]);
    }

    [FingerprintInstruction('M', Effects = FingerprintEffects.MayReflect, Description = "Push a substring window from a 0gnirts value.")]
    static void Slice(int count, int start, string s, IFungeExecutionContext ctx)
    {
        if (start < 0 || count < 0 || start > s.Length)
        {
            ctx.Reflect();
            return;
        }

        var actualCount = Math.Min(count, s.Length - start);
        Push0gnirts(ctx, s.Substring(start, actualCount));
    }

    [FingerprintInstruction('N', Description = "Duplicate a 0gnirts and push its length.")]
    static void Length(string s, IFungeExecutionContext ctx)
    {
        Push0gnirts(ctx, s);
        ctx.Push(s.Length);
    }

    [FingerprintInstruction('P', Effects = FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "Write a 0gnirts to funge-space at Va + storage offset, including the terminator.")]
    static void Put(VectorOperand vector, string s, IFungeExecutionContext ctx)
    {
        if (!TryGetSpaceOffsetContexts(ctx, out var space, out var offset))
        {
            Push0gnirts(ctx, s);
            ((IFungeVectorContext)ctx).PushVector(vector.X, vector.Y, vector.Z);
            ctx.Reflect();
            return;
        }

        var (x, y, z) = (vector.X, vector.Y, vector.Z);
        var (offsetX, offsetY, offsetZ) = offset.StorageOffset;
        for (var i = 0; i < s.Length; i++)
            space.SetCell(x + offsetX + i, y + offsetY, z + offsetZ, s[i]);
        space.SetCell(x + offsetX + s.Length, y + offsetY, z + offsetZ, 0);
    }

    [FingerprintInstruction('R', Effects = FingerprintEffects.MayReflect, Description = "Push the rightmost n characters of a 0gnirts value.")]
    static void Right(int n, string s, IFungeExecutionContext ctx)
    {
        if (n < 0)
        {
            ctx.Reflect();
            return;
        }

        var count = Math.Min(n, s.Length);
        Push0gnirts(ctx, s[^count..]);
    }

    [FingerprintInstruction('S', Description = "Convert an integer to its decimal 0gnirts representation.")]
    static string NumberToString(int n)
        => n.ToString(System.Globalization.CultureInfo.InvariantCulture);

    [FingerprintInstruction('V', Description = "Parse a 0gnirts using atoi-style rules and push the integer value.")]
    static int StringToNumber(string s) => ParseAtoiLike(s);

    static int ParseAtoiLike(string s)
    {
        var i = 0;
        while (i < s.Length && char.IsWhiteSpace(s[i]))
            i++;

        var sign = 1;
        if (i < s.Length && (s[i] == '+' || s[i] == '-'))
        {
            sign = s[i] == '-' ? -1 : 1;
            i++;
        }

        long value = 0;
        var foundDigit = false;
        while (i < s.Length && char.IsDigit(s[i]))
        {
            foundDigit = true;
            // Saturation below bounds value, so this cannot overflow long.
            value = value * 10 + (s[i] - '0');
            if (sign > 0 && value >= int.MaxValue)
                return int.MaxValue;
            if (sign < 0 && -value <= int.MinValue)
                return int.MinValue;
            i++;
        }

        if (!foundDigit)
            return 0;

        // Saturation in the digit loop already bounds the magnitude.
        return (int)(value * sign);
    }
}
