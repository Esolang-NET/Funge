
namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext
{
    sealed class FungeOutputExecutionContext(FingerprintInstructionDefinition function, InstructionPointer ip, IFungeSpaceContext spaceContext, IFungeRandomContext randomContext)
        : FungeFingerprintExecutionContext(function, ip, spaceContext, randomContext), IFungeOutputContext
    {
        // Created on first use: instructions that never write output
        // should not pay for the helper object.
        FungeOutputContext? outputContext;
        FungeOutputContext OutputContext => outputContext ??= new FungeOutputContext(this);
        public Task WriteCharAsync(char value) => OutputContext.WriteCharAsync(value);
        public Task WriteIntAsync(int value) => OutputContext.WriteIntAsync(value);
        public Task WriteLineAsync(string value) => OutputContext.WriteLineAsync(value);
        public Task WriteStringAsync(string value) => OutputContext.WriteStringAsync(value);
    }
}
