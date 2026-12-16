
namespace Esolang.Funge.Processor;

sealed partial class InstructionPointer : IFungeSemanticsContext
{
    /// <inheritdoc/>
    void IFungeSemanticsContext.PushSemantic(char letter, FingerprintInstructionDefinition instruction)
    {
        if (!Semantics.TryGetValue(letter, out var stack))
            Semantics[letter] = stack = new Stack<FingerprintInstructionDefinition>();
        stack.Push(instruction);
    }

    /// <inheritdoc/>
    FingerprintInstructionDefinition? IFungeSemanticsContext.PopSemantic(char letter)
        => Semantics.TryGetValue(letter, out var stack) && stack.Count > 0 ? stack.Pop() : (FingerprintInstructionDefinition?)null;

    /// <inheritdoc/>
    FingerprintInstructionDefinition? IFungeSemanticsContext.PeekSemantic(char letter)
        => Semantics.TryGetValue(letter, out var stack) && stack.Count > 0 ? stack.Peek() : (FingerprintInstructionDefinition?)null;
}
