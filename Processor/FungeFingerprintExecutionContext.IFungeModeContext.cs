namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext : IFungeModeContext
{
    /// <inheritdoc/>
    public bool HoverMode
    {
        get => ModeContext.HoverMode;
        set => ModeContext.HoverMode = value;
    }

    /// <inheritdoc/>
    public bool InvertMode
    {
        get => ModeContext.InvertMode;
        set => ModeContext.InvertMode = value;
    }

    /// <inheritdoc/>
    public bool QueueMode
    {
        get => ModeContext.QueueMode;
        set => ModeContext.QueueMode = value;
    }

    /// <inheritdoc/>
    public bool SwitchMode
    {
        get => ModeContext.SwitchMode;
        set => ModeContext.SwitchMode = value;
    }
}
