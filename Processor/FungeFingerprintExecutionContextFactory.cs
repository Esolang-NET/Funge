using Esolang.Funge.Parser;

namespace Esolang.Funge.Processor;

/// <summary>
/// Represents a factory for creating instances of <see cref="FungeFingerprintExecutionContext"/> for one instruction pointer.
/// The space context is built once here and shared by every context
/// the factory creates; the instruction pointer itself supplies the
/// remaining capabilities.
/// </summary>
/// <param name="ip">The instruction pointer whose contexts are exposed to fingerprint instructions.</param>
/// <param name="space">The funge-space being executed.</param>
/// <param name="random">The shared random source.</param>
/// <param name="disabledOutput">Whether the fingerprint output context is withheld from created contexts.</param>
/// <param name="disabledInput">Whether the fingerprint input context is withheld from created contexts.</param>
/// <param name="maxSpaceCells">Optional stored-cell limit enforced on fingerprint space writes.</param>
/// <param name="onSpaceWrite">Optional callback recording fingerprint space writes for execution-state capture.</param>
sealed class FungeFingerprintExecutionContextFactory(
    InstructionPointer ip,
    FungeSpace space,
    FungeRandomSource random,
    bool disabledOutput = false,
    bool disabledInput = false,
    int? maxSpaceCells = null,
    Action<FungeVector, int>? onSpaceWrite = null)
{
    readonly FungeStackContext spaceContext = new(
        space, maxSpaceCells: maxSpaceCells, budget: ip.OperationBudget, onWrite: onSpaceWrite);

    /// <summary>
    /// Creates a new instance of the <see cref="FungeFingerprintExecutionContext"/> class for the specified function.
    /// </summary>
    /// <param name="function">The fingerprint instruction definition to execute.</param>
    /// <returns>A context exposing the capabilities this factory was configured with.</returns>
    public FungeFingerprintExecutionContext CreateContext(FingerprintInstructionDefinition function)
        => FungeFingerprintExecutionContext.Create(
            function, ip, spaceContext, random, disabledOutput, disabledInput);
}
