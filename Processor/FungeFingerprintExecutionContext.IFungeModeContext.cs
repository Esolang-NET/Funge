namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext : IFungeModeContext
{
    /// <inheritdoc/>
    public bool HoverMode
    {
        get => ((IFungeModeContext)Ip).HoverMode;
        set => ((IFungeModeContext)Ip).HoverMode = value;
    }

    /// <inheritdoc/>
    public bool InvertMode
    {
        get => ((IFungeModeContext)Ip).InvertMode;
        set => ((IFungeModeContext)Ip).InvertMode = value;
    }

    /// <inheritdoc/>
    public bool QueueMode
    {
        get => ((IFungeModeContext)Ip).QueueMode;
        set => ((IFungeModeContext)Ip).QueueMode = value;
    }

    /// <inheritdoc/>
    public bool SwitchMode
    {
        get => ((IFungeModeContext)Ip).SwitchMode;
        set => ((IFungeModeContext)Ip).SwitchMode = value;
    }
}
