namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext : IFungePositionContext
{
    /// <inheritdoc/>
    public (int X, int Y, int Z) Position
    {
        get => PositionContext.Position;
        set => PositionContext.Position = value;
    }

    /// <inheritdoc/>
    public (int X, int Y, int Z) Delta
    {
        get => PositionContext.Delta;
        set => PositionContext.Delta = value;
    }

    /// <inheritdoc/>
    public void SuppressAdvance() => PositionContext.SuppressAdvance();
}
