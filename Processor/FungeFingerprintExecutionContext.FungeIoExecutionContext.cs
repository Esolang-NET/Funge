
namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext
{
    sealed class FungeIoExecutionContext(FingerprintInstructionDefinition function, InstructionPointer ip, IFungeSpaceContext spaceContext, IFungeRandomContext randomContext)
        : FungeFingerprintExecutionContext(function, ip, spaceContext, randomContext), IFungeInputContext, IFungeOutputContext
    {
        // Created on first use: instructions that do no I/O should
        // not pay for the helper objects.
        FungeInputContext? inputContext;
        FungeOutputContext? outputContext;
        FungeInputContext InputContext => inputContext ??= new FungeInputContext(this);
        FungeOutputContext OutputContext => outputContext ??= new FungeOutputContext(this);

        public Task<char> ReadCharAsync() => InputContext.ReadCharAsync();

        public Task<int> ReadIntAsync() => InputContext.ReadIntAsync();

        public Task<string?> ReadLineAsync() => InputContext.ReadLineAsync();
        public Task WriteCharAsync(char value) => OutputContext.WriteCharAsync(value);
        public Task WriteIntAsync(int value) => OutputContext.WriteIntAsync(value);
        public Task WriteLineAsync(string value) => OutputContext.WriteLineAsync(value);
        public Task WriteStringAsync(string value) => OutputContext.WriteStringAsync(value);
    }
}
