namespace Esolang.Funge.Processor;

sealed partial class InstructionPointer : IFungeModeContext
{
    /// <inheritdoc/>
    bool IFungeModeContext.HoverMode
    {
        get => HoverMode;
        set => HoverMode = value;
    }

    /// <inheritdoc/>
    bool IFungeModeContext.InvertMode
    {
        get => InvertMode;
        set => InvertMode = value;
    }

    /// <inheritdoc/>
    bool IFungeModeContext.QueueMode
    {
        get => QueueMode;
        set => QueueMode = value;
    }

    /// <inheritdoc/>
    bool IFungeModeContext.SwitchMode
    {
        get => SwitchMode;
        set => SwitchMode = value;
    }
}
