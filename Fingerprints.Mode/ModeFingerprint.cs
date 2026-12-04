using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Fingerprints.Mode;

/// <summary>
/// Provides the standard Funge-98 <c>MODE</c> fingerprint (handprint <c>0x4D4F4445</c>):
/// <c>H</c> (hovermode), <c>I</c> (invertmode), <c>Q</c> (queuemode), and <c>S</c> (switchmode).
/// </summary>
public sealed class ModeFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"MODE"</c>.
    /// </summary>
    public const string NAME = "MODE";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    IReadOnlyDictionary<char, FingerprintInstruction>? _instructions;

    /// <inheritdoc/>
    public IReadOnlyDictionary<char, FingerprintInstruction> Instructions
        => _instructions ??= new FingerprintBuilder()
            .Add('H', ToggleHoverMode)
            .Add('I', ToggleInvertMode)
            .Add('Q', ToggleQueueMode)
            .Add('S', ToggleSwitchMode)
            .BuildInstructions();

    static void ToggleHoverMode(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeModeContext mode)
        {
            ctx.Reflect();
            return;
        }

        mode.HoverMode = !mode.HoverMode;
    }

    static void ToggleInvertMode(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeModeContext mode)
        {
            ctx.Reflect();
            return;
        }

        mode.InvertMode = !mode.InvertMode;
    }

    static void ToggleQueueMode(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeModeContext mode)
        {
            ctx.Reflect();
            return;
        }

        mode.QueueMode = !mode.QueueMode;
    }

    static void ToggleSwitchMode(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeModeContext mode)
        {
            ctx.Reflect();
            return;
        }

        mode.SwitchMode = !mode.SwitchMode;
    }
}
