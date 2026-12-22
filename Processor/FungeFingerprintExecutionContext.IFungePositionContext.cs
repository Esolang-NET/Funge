namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext : IFungePositionContext
{
    /// <inheritdoc/>
    public (int X, int Y, int Z) Position
    {
        get => ((IFungePositionContext)Ip).Position;
        set => ((IFungePositionContext)Ip).Position = value;
    }

    /// <inheritdoc/>
    public (int X, int Y, int Z) Delta
    {
        get => ((IFungePositionContext)Ip).Delta;
        set => ((IFungePositionContext)Ip).Delta = value;
    }

    /// <inheritdoc/>
    public void SuppressAdvance() => ((IFungePositionContext)Ip).SuppressAdvance();
}
