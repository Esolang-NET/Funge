
namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext
{
    sealed class FungeInputExecutionContext(FingerprintInstructionDefinition function, InstructionPointer ip, IFungeSpaceContext spaceContext, IFungeRandomContext randomContext)
        : FungeFingerprintExecutionContext(function, ip, spaceContext, randomContext), IFungeCancellableInputContext
    {
        // Created on first use: instructions that never read input
        // should not pay for the helper object.
        FungeInputContext? inputContext;
        FungeInputContext InputContext => inputContext ??= new FungeInputContext(this);
        public Task<char> ReadCharAsync() => InputContext.ReadCharAsync();

        public Task<int> ReadIntAsync() => InputContext.ReadIntAsync();

        public Task<string?> ReadLineAsync() => InputContext.ReadLineAsync();
        public Task<char> ReadCharAsync(CancellationToken cancellationToken)
            => InputContext.ReadCharAsync(cancellationToken);
        public Task<int> ReadIntAsync(CancellationToken cancellationToken)
            => InputContext.ReadIntAsync(cancellationToken);
        public Task<string?> ReadLineAsync(CancellationToken cancellationToken)
            => InputContext.ReadLineAsync(cancellationToken);
    }
}
