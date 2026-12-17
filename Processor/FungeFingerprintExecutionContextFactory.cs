using Esolang.Funge.Parser;

namespace Esolang.Funge.Processor;

/// <summary>
/// Represents a factory for creating instances of <see cref="FungeFingerprintExecutionContext"/> with the specified contexts and settings.
/// </summary>
/// <param name="ExecutionContext"></param>
/// <param name="InstructionPointerContext"></param>
/// <param name="StackContext"></param>
/// <param name="VectorContext"></param>
/// <param name="SpaceContext"></param>
/// <param name="StorageOffsetContext"></param>
/// <param name="RandomContext"></param>
/// <param name="PositionContext"></param>
/// <param name="SemanticsContext"></param>
/// <param name="ModeContext"></param>
/// <param name="DisabledOutput"></param>
/// <param name="DisabledInput"></param>
record FungeFingerprintExecutionContextFactory(IFungeExecutionContext ExecutionContext, IFungeInstructionPointerContext InstructionPointerContext, IFungeStackContext StackContext, IFungeVectorContext VectorContext, IFungeSpaceContext SpaceContext, IFungeStorageOffsetContext StorageOffsetContext, IFungeRandomContext RandomContext, IFungePositionContext PositionContext, IFungeSemanticsContext SemanticsContext, IFungeModeContext ModeContext, bool DisabledOutput = false, bool DisabledInput = false)
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FungeFingerprintExecutionContextFactory"/> class with the specified instruction pointer, space, random source, and optional output/input settings.
    /// </summary>
    /// <param name="ip"></param>
    /// <param name="space"></param>
    /// <param name="random"></param>
    /// <param name="disabledOutput"></param>
    /// <param name="disabledInput"></param>
    /// <param name="maxSpaceCells">Optional stored-cell limit enforced on fingerprint space writes.</param>
    /// <param name="onSpaceWrite">Optional callback recording fingerprint space writes for execution-state capture.</param>
    public FungeFingerprintExecutionContextFactory(InstructionPointer ip, FungeSpace space, FungeRandomSource random, bool disabledOutput = false, bool disabledInput = false, int? maxSpaceCells = null, Action<Esolang.Funge.Parser.FungeVector, int>? onSpaceWrite = null) : this(ip, ip, ip, ip, new FungeStackContext(space, maxSpaceCells: maxSpaceCells, budget: ip.OperationBudget, onWrite: onSpaceWrite), ip, random, ip, ip, ip, disabledOutput, disabledInput) { }

    /// <summary>
    /// Creates a new instance of <see cref="FungeFingerprintExecutionContext"/> with the specified function and the contexts/settings provided to this factory.
    /// </summary>
    /// <param name="function"></param>
    /// <returns></returns>
    public FungeFingerprintExecutionContext CreateContext(FingerprintInstructionDefinition function) => FungeFingerprintExecutionContext.Create(function, ExecutionContext, InstructionPointerContext, StackContext, VectorContext, SpaceContext, StorageOffsetContext, RandomContext, PositionContext, SemanticsContext, ModeContext, DisabledOutput, DisabledInput);
}
