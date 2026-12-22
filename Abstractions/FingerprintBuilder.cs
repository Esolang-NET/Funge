using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;
using CancellableFingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.CancellationToken, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge;

/// <summary>
/// Provides a fluent API for building the <see cref="IFingerprint.Instructions"/> dictionary.
/// Prefer declaring handlers with
/// <see cref="FingerprintInstructionAttribute"/> on a
/// <c>sealed partial class</c> and letting the source generator build the
/// dictionary with descriptors; this builder remains for dynamic or
/// third-party registration. Handlers added without a descriptor are
/// wrapped with <see cref="FingerprintInstructionDescriptor.Unknown"/>
/// and are treated conservatively by hosts.
/// </summary>
public sealed class FingerprintBuilder
{
    readonly Dictionary<char, FingerprintInstructionDefinition> _instructions = [];

    /// <summary>Adds or replaces an instruction definition for the given letter.</summary>
    /// <param name="letter">An uppercase letter (<c>'A'</c>–<c>'Z'</c>).</param>
    /// <param name="instruction">The handler plus its descriptor.</param>
    /// <returns>This builder, for chaining.</returns>
    public FingerprintBuilder Add(char letter, FingerprintInstructionDefinition instruction)
    {
        _instructions[letter] = instruction;
        return this;
    }

    /// <summary>
    /// Adds or replaces an instruction handler with a declared descriptor
    /// for the given letter.
    /// </summary>
    /// <param name="letter">An uppercase letter (<c>'A'</c>–<c>'Z'</c>).</param>
    /// <param name="descriptor">Static metadata for the instruction.</param>
    /// <param name="instruction">The handler delegate.</param>
    /// <returns>This builder, for chaining.</returns>
    public FingerprintBuilder Add(
        char letter,
        FingerprintInstructionDescriptor descriptor,
        FingerprintInstruction instruction)
        => Add(letter, new FingerprintInstructionDefinition(
            instruction ?? throw new ArgumentNullException(nameof(instruction)),
            descriptor ?? throw new ArgumentNullException(nameof(descriptor))));

    /// <summary>
    /// Adds or replaces an instruction handler with a declared descriptor
    /// for the given letter.
    /// </summary>
    /// <param name="letter">An uppercase letter (<c>'A'</c>–<c>'Z'</c>).</param>
    /// <param name="descriptor">Static metadata for the instruction.</param>
    /// <param name="instruction">The handler delegate.</param>
    /// <returns>This builder, for chaining.</returns>
    public FingerprintBuilder Add(
        char letter,
        FingerprintInstructionDescriptor descriptor,
        Action<IFungeExecutionContext> instruction)
    {
        if (instruction is null) throw new ArgumentNullException(nameof(instruction));
        return Add(letter, descriptor, ctx =>
        {
            instruction(ctx);
            return default;
        });
    }

    /// <summary>
    /// Adds or replaces a cancellation-aware instruction handler with
    /// a declared descriptor for the given letter. The handler
    /// receives the execution's <see cref="CancellationToken"/> when
    /// the host dispatches it, so a wait that emits no I/O events can
    /// still stop on cancellation.
    /// </summary>
    /// <param name="letter">An uppercase letter (<c>'A'</c>–<c>'Z'</c>).</param>
    /// <param name="descriptor">Static metadata for the instruction.</param>
    /// <param name="instruction">The handler delegate.</param>
    /// <returns>This builder, for chaining.</returns>
    public FingerprintBuilder Add(
        char letter,
        FingerprintInstructionDescriptor descriptor,
        CancellableFingerprintInstruction instruction)
        => Add(letter, new FingerprintInstructionDefinition(
            instruction ?? throw new ArgumentNullException(nameof(instruction)),
            descriptor ?? throw new ArgumentNullException(nameof(descriptor))));

    /// <summary>
    /// Adds or replaces a cancellation-aware instruction handler with
    /// a declared descriptor for the given letter.
    /// </summary>
    /// <param name="letter">An uppercase letter (<c>'A'</c>–<c>'Z'</c>).</param>
    /// <param name="descriptor">Static metadata for the instruction.</param>
    /// <param name="instruction">The handler delegate.</param>
    /// <returns>This builder, for chaining.</returns>
    public FingerprintBuilder Add(
        char letter,
        FingerprintInstructionDescriptor descriptor,
        Action<IFungeExecutionContext, CancellationToken> instruction)
    {
        if (instruction is null) throw new ArgumentNullException(nameof(instruction));
        return Add(letter, descriptor, (ctx, cancellationToken) =>
        {
            instruction(ctx, cancellationToken);
            return default;
        });
    }

    /// <summary>
    /// Adds or replaces an instruction handler for the given letter.
    /// The descriptor is <see cref="FingerprintInstructionDescriptor.Unknown"/>.
    /// </summary>
    /// <param name="letter">An uppercase letter (<c>'A'</c>–<c>'Z'</c>).</param>
    /// <param name="instruction">The handler delegate.</param>
    /// <returns>This builder, for chaining.</returns>
    public FingerprintBuilder Add(char letter, FingerprintInstruction instruction)
        => Add(letter, new FingerprintInstructionDefinition(
            instruction ?? throw new ArgumentNullException(nameof(instruction))));

    /// <summary>
    /// Adds or replaces an instruction handler for the given letter.
    /// The descriptor is <see cref="FingerprintInstructionDescriptor.Unknown"/>.
    /// </summary>
    /// <param name="letter">An uppercase letter (<c>'A'</c>–<c>'Z'</c>).</param>
    /// <param name="instruction">The handler delegate.</param>
    /// <returns>This builder, for chaining.</returns>
    public FingerprintBuilder Add(char letter, Action<IFungeExecutionContext> instruction)
    {
        if (instruction is null) throw new ArgumentNullException(nameof(instruction));
        return Add(letter, ctx =>
        {
            instruction(ctx);
            return default;
        });
    }

    /// <summary>
    /// Adds or replaces a cancellation-aware instruction handler for
    /// the given letter. The descriptor is
    /// <see cref="FingerprintInstructionDescriptor.Unknown"/>.
    /// </summary>
    /// <param name="letter">An uppercase letter (<c>'A'</c>–<c>'Z'</c>).</param>
    /// <param name="instruction">The handler delegate.</param>
    /// <returns>This builder, for chaining.</returns>
    public FingerprintBuilder Add(
        char letter, CancellableFingerprintInstruction instruction)
        => Add(letter, new FingerprintInstructionDefinition(
            instruction ?? throw new ArgumentNullException(nameof(instruction))));

    /// <summary>
    /// Adds or replaces a cancellation-aware instruction handler for
    /// the given letter. The descriptor is
    /// <see cref="FingerprintInstructionDescriptor.Unknown"/>.
    /// </summary>
    /// <param name="letter">An uppercase letter (<c>'A'</c>–<c>'Z'</c>).</param>
    /// <param name="instruction">The handler delegate.</param>
    /// <returns>This builder, for chaining.</returns>
    public FingerprintBuilder Add(
        char letter,
        Action<IFungeExecutionContext, CancellationToken> instruction)
    {
        if (instruction is null) throw new ArgumentNullException(nameof(instruction));
        return Add(letter, (ctx, cancellationToken) =>
        {
            instruction(ctx, cancellationToken);
            return default;
        });
    }

    /// <summary>
    /// Returns the built instructions dictionary.
    /// The builder should not be modified after calling this method.
    /// </summary>
    public IReadOnlyDictionary<char, FingerprintInstructionDefinition> BuildInstructions() =>
        _instructions;
}
