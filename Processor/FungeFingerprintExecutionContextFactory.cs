using Esolang.Funge.Parser;

namespace Esolang.Funge.Processor;

/// <summary>
/// Represents a factory for creating instances of <see cref="FungeFingerprintExecutionContext"/> with the specified contexts and settings.
/// </summary>
/// <param name="ExecutionContext">The core execution context (stack and reflection) for the current instruction pointer.</param>
/// <param name="InstructionPointerContext">The instruction-pointer context (identity and lifecycle) for the current instruction pointer.</param>
/// <param name="StackContext">The stack context exposing the current top-stack depth.</param>
/// <param name="VectorContext">The vector context for popping and pushing three-cell vectors.</param>
/// <param name="SpaceContext">The funge-space context for reading and writing cells.</param>
/// <param name="StorageOffsetContext">The storage-offset context for the current instruction pointer.</param>
/// <param name="RandomContext">The shared random-number context.</param>
/// <param name="PositionContext">The position context for the current instruction pointer.</param>
/// <param name="SemanticsContext">The semantics-stack context for loading, unloading, and moving fingerprint semantics.</param>
/// <param name="ModeContext">The execution-mode context (hover/invert/queue/switch modes).</param>
/// <param name="DisabledOutput">Whether the fingerprint output context is withheld from created contexts.</param>
/// <param name="DisabledInput">Whether the fingerprint input context is withheld from created contexts.</param>
record FungeFingerprintExecutionContextFactory(IFungeExecutionContext ExecutionContext, IFungeInstructionPointerContext InstructionPointerContext, IFungeStackContext StackContext, IFungeVectorContext VectorContext, IFungeSpaceContext SpaceContext, IFungeStorageOffsetContext StorageOffsetContext, IFungeRandomContext RandomContext, IFungePositionContext PositionContext, IFungeSemanticsContext SemanticsContext, IFungeModeContext ModeContext, bool DisabledOutput = false, bool DisabledInput = false)
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FungeFingerprintExecutionContextFactory"/> class with the specified instruction pointer, space, random source, and optional output/input settings.
    /// </summary>
    /// <param name="ip">The instruction pointer whose contexts are exposed to fingerprint instructions.</param>
    /// <param name="space">The funge-space being executed.</param>
    /// <param name="random">The shared random source.</param>
    /// <param name="disabledOutput">Whether the fingerprint output context is withheld from created contexts.</param>
    /// <param name="disabledInput">Whether the fingerprint input context is withheld from created contexts.</param>
    /// <param name="maxSpaceCells">Optional stored-cell limit enforced on fingerprint space writes.</param>
    /// <param name="onSpaceWrite">Optional callback recording fingerprint space writes for execution-state capture.</param>
    public FungeFingerprintExecutionContextFactory(InstructionPointer ip, FungeSpace space, FungeRandomSource random, bool disabledOutput = false, bool disabledInput = false, int? maxSpaceCells = null, Action<Esolang.Funge.Parser.FungeVector, int>? onSpaceWrite = null) : this(ip, ip, ip, ip, new FungeStackContext(space, maxSpaceCells: maxSpaceCells, budget: ip.OperationBudget, onWrite: onSpaceWrite), ip, random, ip, ip, ip, disabledOutput, disabledInput) { }

    /// <summary>
    /// Creates a new instance of <see cref="FungeFingerprintExecutionContext"/> with the specified function and the contexts/settings provided to this factory.
    /// </summary>
    /// <param name="function">The fingerprint instruction definition to execute.</param>
    /// <returns>A context exposing the capabilities this factory was configured with.</returns>
    public FungeFingerprintExecutionContext CreateContext(FingerprintInstructionDefinition function) => FungeFingerprintExecutionContext.Create(function, ExecutionContext, InstructionPointerContext, StackContext, VectorContext, SpaceContext, StorageOffsetContext, RandomContext, PositionContext, SemanticsContext, ModeContext, DisabledOutput, DisabledInput);
}
