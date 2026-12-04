using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Processor;

sealed partial class InstructionPointer : IFungeSemanticsContext
{
    /// <inheritdoc/>
    void IFungeSemanticsContext.PushSemantic(char letter, FingerprintInstruction instruction)
    {
        if (!Semantics.TryGetValue(letter, out var stack))
            Semantics[letter] = stack = new Stack<FingerprintInstruction>();
        stack.Push(instruction);
    }

    /// <inheritdoc/>
    FingerprintInstruction? IFungeSemanticsContext.PopSemantic(char letter)
        => Semantics.TryGetValue(letter, out var stack) && stack.Count > 0 ? stack.Pop() : null;

    /// <inheritdoc/>
    FingerprintInstruction? IFungeSemanticsContext.PeekSemantic(char letter)
        => Semantics.TryGetValue(letter, out var stack) && stack.Count > 0 ? stack.Peek() : null;
}
