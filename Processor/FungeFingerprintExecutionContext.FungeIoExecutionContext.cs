
namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext
{
    sealed class FungeIoExecutionContext(FingerprintInstructionDefinition function, InstructionPointer ip, IFungeSpaceContext spaceContext, IFungeRandomContext randomContext)
        : FungeFingerprintExecutionContext(function, ip, spaceContext, randomContext), IFungeCancellableInputContext, IFungeCancellableOutputContext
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
        public Task<char> ReadCharAsync(CancellationToken cancellationToken)
            => InputContext.ReadCharAsync(cancellationToken);
        public Task<int> ReadIntAsync(CancellationToken cancellationToken)
            => InputContext.ReadIntAsync(cancellationToken);
        public Task<string?> ReadLineAsync(CancellationToken cancellationToken)
            => InputContext.ReadLineAsync(cancellationToken);
        public Task WriteCharAsync(char value, CancellationToken cancellationToken)
            => OutputContext.WriteCharAsync(value, cancellationToken);
        public Task WriteIntAsync(int value, CancellationToken cancellationToken)
            => OutputContext.WriteIntAsync(value, cancellationToken);
        public Task WriteLineAsync(string value, CancellationToken cancellationToken)
            => OutputContext.WriteLineAsync(value, cancellationToken);
        public Task WriteStringAsync(string value, CancellationToken cancellationToken)
            => OutputContext.WriteStringAsync(value, cancellationToken);
    }
}
