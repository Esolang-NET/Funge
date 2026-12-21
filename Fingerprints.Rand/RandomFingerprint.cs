namespace Esolang.Funge.Fingerprints.Rand;

/// <summary>
/// Provides the standard Funge-98 <c>RAND</c> fingerprint (handprint <c>0x52414E44</c>).
/// </summary>
public sealed partial class RandomFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"RAND"</c>.
    /// </summary>
    public const string NAME = "RAND";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    [FingerprintInstruction('I', Effects = FingerprintEffects.Random | FingerprintEffects.MayReflect,
        Description = "Push a random integer in [0, n), treating n as an unsigned cell.")]
    static void IntegerRandom(int bound, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeRandomContext random)
        {
            // Push the operand back so the reflect leaves the stack untouched.
            ctx.Push(bound);
            ctx.Reflect();
            return;
        }

        var upperBound = unchecked((uint)bound);
        if (upperBound == 0)
        {
            ctx.Reflect();
            return;
        }

        ctx.Push(unchecked((int)random.NextUInt32(upperBound)));
    }

    [FingerprintInstruction('M', Description = "Push int.MaxValue.")]
    static int MaximumInteger() => int.MaxValue;

    [FingerprintInstruction('R', Effects = FingerprintEffects.Random | FingerprintEffects.MayReflect,
        Description = "Push an FPSP random float in [0, 1) encoded in a single cell.")]
    static void FloatRandom(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeRandomContext random)
        {
            ctx.Reflect();
            return;
        }

        ctx.Push(BitConverter.ToInt32(BitConverter.GetBytes(random.NextSingle()), 0));
    }

    [FingerprintInstruction('S', Effects = FingerprintEffects.Random | FingerprintEffects.MayReflect,
        Description = "Reseed the shared random-number source from the popped cell.")]
    static void Seed(int seed, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeRandomContext random)
        {
            ctx.Push(seed);
            ctx.Reflect();
            return;
        }

        random.Reseed(unchecked((uint)seed));
    }

    [FingerprintInstruction('T', Effects = FingerprintEffects.Random | FingerprintEffects.Clock | FingerprintEffects.MayReflect,
        Description = "Reseed the shared random-number source from time / implementation-defined entropy.")]
    static void TimeSeed(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeRandomContext random)
        {
            ctx.Reflect();
            return;
        }

        random.Reseed();
    }
}
