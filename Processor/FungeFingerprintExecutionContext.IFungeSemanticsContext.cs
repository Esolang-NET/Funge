
namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext : IFungeSemanticsContext
{
    /// <inheritdoc/>
    public void PushSemantic(char letter, FingerprintInstructionDefinition instruction)
        => SemanticsContext.PushSemantic(letter, instruction);

    /// <inheritdoc/>
    public FingerprintInstructionDefinition? PopSemantic(char letter)
        => SemanticsContext.PopSemantic(letter);

    /// <inheritdoc/>
    public FingerprintInstructionDefinition? PeekSemantic(char letter)
        => SemanticsContext.PeekSemantic(letter);
}
