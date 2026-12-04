using Esolang.Funge.Parser;

namespace Esolang.Funge.Processor;

sealed partial class InstructionPointer : IFungePositionContext
{
    /// <inheritdoc/>
    (int X, int Y, int Z) IFungePositionContext.Position
    {
        get => (Position.X, Position.Y, Position.Z);
        set => Position = new FungeVector(value.X, value.Y, value.Z);
    }

    /// <inheritdoc/>
    (int X, int Y, int Z) IFungePositionContext.Delta
    {
        get => (Delta.X, Delta.Y, Delta.Z);
        set => Delta = new FungeVector(value.X, value.Y, value.Z);
    }

    /// <inheritdoc/>
    void IFungePositionContext.SuppressAdvance() => SuppressAdvanceRequested = true;
}
