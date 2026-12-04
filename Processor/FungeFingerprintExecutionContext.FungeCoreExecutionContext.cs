using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext
{
    sealed class FungeCoreExecutionContext(FingerprintInstruction function, IFungeExecutionContext executionContext, IFungeInstructionPointerContext instructionPointerContext, IFungeStackContext stackContext, IFungeVectorContext vectorContext, IFungeSpaceContext spaceContext, IFungeStorageOffsetContext storageOffsetContext, IFungeRandomContext randomContext, IFungePositionContext positionContext, IFungeSemanticsContext semanticsContext, IFungeModeContext modeContext)
        : FungeFingerprintExecutionContext(function, executionContext, instructionPointerContext, stackContext, vectorContext, spaceContext, storageOffsetContext, randomContext, positionContext, semanticsContext, modeContext);
}
