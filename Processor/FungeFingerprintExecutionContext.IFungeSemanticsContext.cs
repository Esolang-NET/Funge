using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext : IFungeSemanticsContext
{
    /// <inheritdoc/>
    public void PushSemantic(char letter, FingerprintInstruction instruction)
        => SemanticsContext.PushSemantic(letter, instruction);

    /// <inheritdoc/>
    public FingerprintInstruction? PopSemantic(char letter)
        => SemanticsContext.PopSemantic(letter);

    /// <inheritdoc/>
    public FingerprintInstruction? PeekSemantic(char letter)
        => SemanticsContext.PeekSemantic(letter);
}
