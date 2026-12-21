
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

    [FingerprintInstruction('H', Effects = FingerprintEffects.Mode | FingerprintEffects.MayReflect,
        Description = "Hovermode — Toggles hovermode. When active, cardinal direction instructions (>, <, ^, v, h, l, _, |, m) add their unit vector to the IP's delta instead of replacing it.")]
    static void ToggleHoverMode(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeModeContext mode)
        {
            ctx.Reflect();
            return;
        }

        mode.HoverMode = !mode.HoverMode;
    }

    [FingerprintInstruction('I', Effects = FingerprintEffects.Mode | FingerprintEffects.MayReflect,
        Description = "Invertmode — Toggles invertmode. When active, values pushed onto the TOSS are inserted at the bottom of the stack instead of the top.")]
    static void ToggleInvertMode(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeModeContext mode)
        {
            ctx.Reflect();
            return;
        }

        mode.InvertMode = !mode.InvertMode;
    }

    [FingerprintInstruction('Q', Effects = FingerprintEffects.Mode | FingerprintEffects.MayReflect,
        Description = "Queuemode — Toggles queuemode. When active, values popped from the TOSS are removed from the bottom of the stack instead of the top.")]
    static void ToggleQueueMode(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeModeContext mode)
        {
            ctx.Reflect();
            return;
        }

        mode.QueueMode = !mode.QueueMode;
    }

    [FingerprintInstruction('S', Effects = FingerprintEffects.Mode | FingerprintEffects.MayReflect,
        Description = "Switchmode — Toggles switchmode. When active, executing [, ], {, }, (, or ) replaces the cell in funge-space with its matching opposite bracket ([↔], {↔}, (↔)).")]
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
