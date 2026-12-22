namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext : IFungeModeContext
{
    /// <inheritdoc/>
    public bool HoverMode
    {
        get => Ip.HoverMode;
        set => Ip.HoverMode = value;
    }

    /// <inheritdoc/>
    public bool InvertMode
    {
        get => Ip.InvertMode;
        set => Ip.InvertMode = value;
    }

    /// <inheritdoc/>
    public bool QueueMode
    {
        get => Ip.QueueMode;
        set => Ip.QueueMode = value;
    }

    /// <inheritdoc/>
    public bool SwitchMode
    {
        get => Ip.SwitchMode;
        set => Ip.SwitchMode = value;
    }
}
