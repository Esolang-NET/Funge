namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext : IFungeVectorContext
{

    /// <inheritdoc/>
    public (int X, int Y, int Z) PopVector() => ((IFungeVectorContext)Ip).PopVector();

    /// <inheritdoc/>
    public void PushVector(int x, int y, int z) => ((IFungeVectorContext)Ip).PushVector(x, y, z);

}
