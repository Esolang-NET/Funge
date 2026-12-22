
namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext
{
    sealed class FungeCoreExecutionContext(FingerprintInstructionDefinition function, InstructionPointer ip, IFungeSpaceContext spaceContext, IFungeRandomContext randomContext)
        : FungeFingerprintExecutionContext(function, ip, spaceContext, randomContext);
}
