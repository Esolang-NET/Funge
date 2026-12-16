
namespace Esolang.Funge.Fingerprints.Mode;

/// <summary>
/// Provides the standard Funge-98 <c>MODE</c> fingerprint (handprint <c>0x4D4F4445</c>):
/// <c>H</c> (hovermode), <c>I</c> (invertmode), <c>Q</c> (queuemode), and <c>S</c> (switchmode).
/// </summary>
public sealed partial class ModeFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"MODE"</c>.
    /// </summary>
    public const string NAME = "MODE";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    [FingerprintInstruction('H', Effects = FingerprintEffects.Mode | FingerprintEffects.MayReflect)]
    static void ToggleHoverMode(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeModeContext mode)
        {
            ctx.Reflect();
            return;
        }

        mode.HoverMode = !mode.HoverMode;
    }

    [FingerprintInstruction('I', Effects = FingerprintEffects.Mode | FingerprintEffects.MayReflect)]
    static void ToggleInvertMode(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeModeContext mode)
        {
            ctx.Reflect();
            return;
        }

        mode.InvertMode = !mode.InvertMode;
    }

    [FingerprintInstruction('Q', Effects = FingerprintEffects.Mode | FingerprintEffects.MayReflect)]
    static void ToggleQueueMode(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeModeContext mode)
        {
            ctx.Reflect();
            return;
        }

        mode.QueueMode = !mode.QueueMode;
    }

    [FingerprintInstruction('S', Effects = FingerprintEffects.Mode | FingerprintEffects.MayReflect)]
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
