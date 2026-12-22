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

    [FingerprintInstruction('C', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect, Description = "Clear screen (\\x1b[2J)")]
    static async ValueTask ClearScreen(IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (!TryGetOutput(ctx, out var output))
            return;
        await output.WriteStringAsync("\x1b[2J", cancellationToken);
    }

    [FingerprintInstruction('H', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect, Description = "Home cursor (\\x1b[H)")]
    static async ValueTask Home(IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (!TryGetOutput(ctx, out var output))
            return;
        await output.WriteStringAsync("\x1b[H", cancellationToken);
    }

    [FingerprintInstruction('G', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect,
        Description = "Go to position (pop c, pop r → \\x1b[r+1;c+1H)")]
    static async ValueTask GotoPosition(int c, int r, IFungeExecutionContext ctx, CancellationToken cancellationToken)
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
        await output.WriteStringAsync($"\x1b[{r + 1};{c + 1}H", cancellationToken);
    }

    [FingerprintInstruction('D', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect,
        Description = "Cursor down n rows (pop n; n>0 down, n<0 up)")]
    static async ValueTask CursorDown(int n, IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeOutputContext output)
        {
            ctx.Push(n);
            ctx.Reflect();
            return;
        }
        if (n > 0)
            await output.WriteStringAsync($"\x1b[{n}B", cancellationToken);
        else if (n < 0)
            await output.WriteStringAsync($"\x1b[{-n}A", cancellationToken);
    }

    [FingerprintInstruction('U', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect,
        Description = "Cursor up n rows (pop n; n>0 up, n<0 down)")]
    static async ValueTask CursorUp(int n, IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeOutputContext output)
        {
            ctx.Push(n);
            ctx.Reflect();
            return;
        }
        if (n > 0)
            await output.WriteStringAsync($"\x1b[{n}A", cancellationToken);
        else if (n < 0)
            await output.WriteStringAsync($"\x1b[{-n}B", cancellationToken);
    }

    [FingerprintInstruction('L', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect, Description = "Clear to end of line (\\x1b[K)")]
    static async ValueTask ClearToEndOfLine(IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (!TryGetOutput(ctx, out var output))
            return;
        await output.WriteStringAsync("\x1b[K", cancellationToken);
    }

    [FingerprintInstruction('S', Effects = FingerprintEffects.Output | FingerprintEffects.MayReflect, Description = "Clear to end of screen (\\x1b[J)")]
    static async ValueTask ClearToEndOfScreen(IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (!TryGetOutput(ctx, out var output))
            return;
        await output.WriteStringAsync("\x1b[J", cancellationToken);
    }
}
