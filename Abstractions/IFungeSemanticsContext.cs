using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge;

/// <summary>
/// Provides access to the current instruction pointer's per-letter fingerprint semantics stacks.
/// </summary>
public interface IFungeSemanticsContext
{
    /// <summary>Pushes an instruction handler onto the semantics stack for <paramref name="letter"/>.</summary>
    /// <param name="letter">An uppercase letter (<c>'A'</c>–<c>'Z'</c>).</param>
    /// <param name="instruction">The instruction handler delegate to push.</param>
    void PushSemantic(char letter, FingerprintInstruction instruction);

    /// <summary>
    /// Pops the top instruction handler from the semantics stack for <paramref name="letter"/>,
    /// or returns <see langword="null"/> if the stack is empty.
    /// </summary>
    /// <param name="letter">An uppercase letter (<c>'A'</c>–<c>'Z'</c>).</param>
    FingerprintInstruction? PopSemantic(char letter);

    /// <summary>
    /// Returns the top instruction handler on the semantics stack for <paramref name="letter"/>
    /// without removing it, or <see langword="null"/> if the stack is empty.
    /// </summary>
    /// <param name="letter">An uppercase letter (<c>'A'</c>–<c>'Z'</c>).</param>
    FingerprintInstruction? PeekSemantic(char letter);
}
