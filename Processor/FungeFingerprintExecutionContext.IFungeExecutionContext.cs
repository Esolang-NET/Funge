namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext : IFungeExecutionContext
{
    /// <inheritdoc/>
    public void Push(int value) => ((IFungeExecutionContext)Ip).Push(value);

    /// <inheritdoc/>
    public int Pop() => ((IFungeExecutionContext)Ip).Pop();

    /// <inheritdoc/>
    public int Peek() => ((IFungeExecutionContext)Ip).Peek();

    /// <inheritdoc/>
    public void Reflect() => ((IFungeExecutionContext)Ip).Reflect();
}
