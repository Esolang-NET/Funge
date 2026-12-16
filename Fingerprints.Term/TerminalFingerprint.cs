namespace Esolang.Funge.Fingerprints.Term;

/// <summary>
/// Provides the standard Funge-98 <c>TERM</c> fingerprint (handprint <c>0x5445524D</c>).
/// </summary>
public sealed partial class TerminalFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"TERM"</c>.
    /// </summary>
    public const string NAME = "TERM";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    static bool TryGetOutput(IFungeExecutionContext ctx, out IFungeOutputContext output)
    {
        if (ctx is not IFungeOutputContext found)
        {
            output = null!;
            ctx.Reflect();
            return false;
        }

        output = found;
        return true;
    }

    [FingerprintInstruction('C', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect)]
    static async ValueTask ClearScreen(IFungeExecutionContext ctx)
    {
        if (!TryGetOutput(ctx, out var output))
            return;
        await output.WriteStringAsync("\x1b[2J");
    }

    [FingerprintInstruction('H', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect)]
    static async ValueTask Home(IFungeExecutionContext ctx)
    {
        if (!TryGetOutput(ctx, out var output))
            return;
        await output.WriteStringAsync("\x1b[H");
    }

    [FingerprintInstruction('G', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect)]
    static async ValueTask GotoPosition(int c, int r, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeOutputContext output)
        {
            // Restore the popped operands so reflecting leaves the
            // stack unchanged.
            ctx.Push(r);
            ctx.Push(c);
            ctx.Reflect();
            return;
        }
        await output.WriteStringAsync($"\x1b[{r + 1};{c + 1}H");
    }

    [FingerprintInstruction('D', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect)]
    static async ValueTask CursorDown(int n, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeOutputContext output)
        {
            ctx.Push(n);
            ctx.Reflect();
            return;
        }
        if (n > 0)
            await output.WriteStringAsync($"\x1b[{n}B");
        else if (n < 0)
            await output.WriteStringAsync($"\x1b[{-n}A");
    }

    [FingerprintInstruction('U', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect)]
    static async ValueTask CursorUp(int n, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeOutputContext output)
        {
            ctx.Push(n);
            ctx.Reflect();
            return;
        }
        if (n > 0)
            await output.WriteStringAsync($"\x1b[{n}A");
        else if (n < 0)
            await output.WriteStringAsync($"\x1b[{-n}B");
    }

    [FingerprintInstruction('L', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect)]
    static async ValueTask ClearToEndOfLine(IFungeExecutionContext ctx)
    {
        if (!TryGetOutput(ctx, out var output))
            return;
        await output.WriteStringAsync("\x1b[K");
    }

    [FingerprintInstruction('S', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect)]
    static async ValueTask ClearToEndOfScreen(IFungeExecutionContext ctx)
    {
        if (!TryGetOutput(ctx, out var output))
            return;
        await output.WriteStringAsync("\x1b[J");
    }
}
