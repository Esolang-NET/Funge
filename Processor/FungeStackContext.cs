using Esolang.Funge.Parser;
using System.Runtime.CompilerServices;

namespace Esolang.Funge.Processor;

sealed class FungeStackContext(
    FungeSpace space,
    int dimensions = 3,
    int? maxSpaceCells = null,
    InstructionOperationBudget? budget = null,
    Action<FungeVector, int>? onWrite = null) : IFungeSpaceContext
{
    public int Dimensions
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => dimensions;
    }

    public int GetCell(int x, int y, int z)
    {
        budget?.Charge();
        return space[new FungeVector(x, y, z)];
    }

    public void SetCell(int x, int y, int z, int value)
    {
        budget?.Charge();
        var pos = new FungeVector(x, y, z);
        // Storing a new non-space cell grows the sparse space; overwriting
        // or clearing an existing cell does not.
        if (maxSpaceCells is { } max && value != ' ' && space[pos] == ' ' && space.CellCount >= max)
            throw new FungeResourceLimitException(nameof(FungeProcessorOptions.MaxSpaceCells), max);
        space[pos] = value;
        onWrite?.Invoke(pos, value);
    }
}
