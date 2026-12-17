using Esolang.Processor;

namespace Esolang.Funge.Processor;

/// <summary>
/// Represents the execution context for a Funge program, providing access to the instruction pointer, stack, vector, space, storage offset, and random contexts.
/// </summary>
/// <param name="Function">The fingerprint instruction definition being executed (handler plus descriptor).</param>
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
abstract partial class FungeFingerprintExecutionContext(
    FingerprintInstructionDefinition Function,
    IFungeExecutionContext ExecutionContext,
    IFungeInstructionPointerContext InstructionPointerContext,
    IFungeStackContext StackContext,
    IFungeVectorContext VectorContext,
    IFungeSpaceContext SpaceContext,
    IFungeStorageOffsetContext StorageOffsetContext,
    IFungeRandomContext RandomContext,
    IFungePositionContext PositionContext,
    IFungeSemanticsContext SemanticsContext,
    IFungeModeContext ModeContext
)
{

    public static FungeFingerprintExecutionContext Create(
        FingerprintInstructionDefinition function,
        IFungeExecutionContext executionContext,
        IFungeInstructionPointerContext instructionPointerContext,
        IFungeStackContext stackContext,
        IFungeVectorContext vectorContext,
        IFungeSpaceContext spaceContext,
        IFungeStorageOffsetContext storageOffsetContext,
        IFungeRandomContext randomContext,
        IFungePositionContext positionContext,
        IFungeSemanticsContext semanticsContext,
        IFungeModeContext modeContext,
        bool disabledOutput = false, bool disabledInput = false
    )
        => (disabledOutput, disabledInput) switch
        {
            (false, false) => new FungeIoExecutionContext(function, executionContext, instructionPointerContext, stackContext, vectorContext, spaceContext, storageOffsetContext, randomContext, positionContext, semanticsContext, modeContext),
            (_, false) => new FungeInputExecutionContext(function, executionContext, instructionPointerContext, stackContext, vectorContext, spaceContext, storageOffsetContext, randomContext, positionContext, semanticsContext, modeContext),
            (false, _) => new FungeOutputExecutionContext(function, executionContext, instructionPointerContext, stackContext, vectorContext, spaceContext, storageOffsetContext, randomContext, positionContext, semanticsContext, modeContext),
            _ => new FungeCoreExecutionContext(function, executionContext, instructionPointerContext, stackContext, vectorContext, spaceContext, storageOffsetContext, randomContext, positionContext, semanticsContext, modeContext)
        };

    readonly List<TaskCompletionSource<IOEvent>> ioEventRequestWaiters = [new TaskCompletionSource<IOEvent>(TaskCreationOptions.RunContinuationsAsynchronously)];
    readonly List<TaskCompletionSource> ioEventResponseWaiters = [];

    public FungeFingerprintExecutionContextAsyncEnumerator GetAsyncEnumerator(CancellationToken cancellationToken = default)
         => new(Function, ioEventRequestWaiters, ioEventResponseWaiters, this, cancellationToken);
}
