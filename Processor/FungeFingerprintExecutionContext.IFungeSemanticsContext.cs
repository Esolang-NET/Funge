
namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext : IFungeSemanticsContext
{
    /// <inheritdoc/>
    public void PushSemantic(char letter, FingerprintInstructionDefinition instruction)
        => ((IFungeSemanticsContext)Ip).PushSemantic(letter, instruction);

    /// <inheritdoc/>
    public FingerprintInstructionDefinition? PopSemantic(char letter)
        => ((IFungeSemanticsContext)Ip).PopSemantic(letter);

    /// <inheritdoc/>
    public FingerprintInstructionDefinition? PeekSemantic(char letter)
        => ((IFungeSemanticsContext)Ip).PeekSemantic(letter);
}
