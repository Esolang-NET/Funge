namespace Esolang.Funge;

/// <summary>
/// Side effects a fingerprint instruction may perform, declared ahead of
/// execution so a host can gate, schedule, or present the instruction
/// without running its handler. Flags describe what <em>may</em> happen;
/// an instruction that declares an effect does not necessarily perform it
/// on every execution (for example when it reflects instead).
/// </summary>
[Flags]
public enum FingerprintEffects
{
    /// <summary>No declared side effects beyond stack operands/results.</summary>
    None = 0,
    /// <summary>Reads a character from input.</summary>
    InputChar = 1 << 0,
    /// <summary>Reads an integer from input.</summary>
    InputInt = 1 << 1,
    /// <summary>Reads a line from input.</summary>
    InputLine = 1 << 2,
    /// <summary>Writes to output.</summary>
    Output = 1 << 3,
    /// <summary>Touches the file system or directories.</summary>
    FileSystem = 1 << 4,
    /// <summary>Touches the network.</summary>
    Network = 1 << 5,
    /// <summary>Reads or writes environment variables or process state.</summary>
    Environment = 1 << 6,
    /// <summary>Reads funge-space cells.</summary>
    SpaceRead = 1 << 7,
    /// <summary>Writes funge-space cells.</summary>
    SpaceWrite = 1 << 8,
    /// <summary>Moves or redirects the instruction pointer.</summary>
    IpControl = 1 << 9,
    /// <summary>Manipulates per-letter semantics stacks.</summary>
    Semantics = 1 << 10,
    /// <summary>Changes execution modes (hover/invert/queue/switch).</summary>
    Mode = 1 << 11,
    /// <summary>Uses randomness.</summary>
    Random = 1 << 12,
    /// <summary>Reads the clock or a timer.</summary>
    Clock = 1 << 13,
    /// <summary>May block synchronously (for example socket accept).</summary>
    Blocking = 1 << 14,
    /// <summary>May reflect the instruction pointer.</summary>
    MayReflect = 1 << 15,
    /// <summary>Every effect; the conservative value for unknown instructions.</summary>
    All = InputChar | InputInt | InputLine | Output | FileSystem | Network
        | Environment | SpaceRead | SpaceWrite | IpControl | Semantics | Mode
        | Random | Clock | Blocking | MayReflect,
}

/// <summary>The shape of one operand popped by a fingerprint instruction.</summary>
public enum FingerprintOperandKind
{
    /// <summary>Operand shape is not declared; treat conservatively.</summary>
    Unknown = 0,
    /// <summary>One cell.</summary>
    Cell,
    /// <summary>One vector (three cells: z, then y, then x are popped).</summary>
    Vector,
    /// <summary>A 0-terminated string (0gnirts), popped until a zero cell.</summary>
    String0,
    /// <summary>
    /// A count cell followed by that many cells. The count is the first
    /// cell popped for this operand.
    /// </summary>
    CountedCells,
    /// <summary>The whole top-of-stack-stack.</summary>
    WholeStack,
}

/// <summary>One declared operand of a fingerprint instruction, in pop order.</summary>
public readonly struct FingerprintOperand : IEquatable<FingerprintOperand>
{
    /// <summary>Creates an operand descriptor.</summary>
    /// <param name="kind">The operand shape.</param>
    public FingerprintOperand(FingerprintOperandKind kind) => Kind = kind;

    /// <summary>Gets the operand shape.</summary>
    public FingerprintOperandKind Kind { get; }

    /// <summary>One cell operand.</summary>
    public static FingerprintOperand Cell => new(FingerprintOperandKind.Cell);
    /// <summary>One vector operand.</summary>
    public static FingerprintOperand Vector => new(FingerprintOperandKind.Vector);
    /// <summary>One 0-terminated string operand.</summary>
    public static FingerprintOperand String0 => new(FingerprintOperandKind.String0);
    /// <summary>One count-prefixed cells operand.</summary>
    public static FingerprintOperand CountedCells => new(FingerprintOperandKind.CountedCells);
    /// <summary>One whole-stack operand.</summary>
    public static FingerprintOperand WholeStack => new(FingerprintOperandKind.WholeStack);

    /// <inheritdoc/>
    public bool Equals(FingerprintOperand other) => Kind == other.Kind;
    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is FingerprintOperand other && Equals(other);
    /// <inheritdoc/>
    public override int GetHashCode() => (int)Kind;
    /// <summary>Equality operator.</summary>
    public static bool operator ==(FingerprintOperand left, FingerprintOperand right) => left.Equals(right);
    /// <summary>Inequality operator.</summary>
    public static bool operator !=(FingerprintOperand left, FingerprintOperand right) => !left.Equals(right);
}

/// <summary>
/// Static metadata for one fingerprint instruction: the operands it pops
/// (in pop order), the side effects it may perform, and an optional
/// human-readable description. A descriptor is
/// bundled with its handler in <see cref="FingerprintInstructionDefinition"/>
/// so the two cannot drift apart when semantics are loaded, unloaded, or
/// moved between letters (FING).
/// </summary>
public sealed class FingerprintInstructionDescriptor : IEquatable<FingerprintInstructionDescriptor>
{
    /// <summary>
    /// The conservative descriptor for instructions registered without
    /// metadata: operand shape unknown, every effect assumed possible.
    /// Hosts must treat such instructions as needing input and as
    /// gateable on any effect.
    /// </summary>
    public static FingerprintInstructionDescriptor Unknown { get; } =
        new([], FingerprintEffects.All, description: null, isUnknown: true);

    /// <summary>Creates a descriptor.</summary>
    /// <param name="operands">Operands in pop order; copied defensively.</param>
    /// <param name="effects">Declared side effects.</param>
    public FingerprintInstructionDescriptor(
        IEnumerable<FingerprintOperand> operands,
        FingerprintEffects effects = FingerprintEffects.None)
        : this([.. operands ?? throw new ArgumentNullException(nameof(operands))], effects,
            description: null, isUnknown: false)
    {
    }

    /// <summary>Creates a descriptor with a description.</summary>
    /// <param name="operands">Operands in pop order; copied defensively.</param>
    /// <param name="effects">Declared side effects.</param>
    /// <param name="description">Human-readable description of the
    /// instruction, including its stack usage, or
    /// <see langword="null"/> when not declared.</param>
    public FingerprintInstructionDescriptor(
        IEnumerable<FingerprintOperand> operands,
        FingerprintEffects effects,
        string? description)
        : this([.. operands ?? throw new ArgumentNullException(nameof(operands))], effects,
            description, isUnknown: false)
    {
    }

    FingerprintInstructionDescriptor(
        FingerprintOperand[] operands,
        FingerprintEffects effects,
        string? description,
        bool isUnknown)
    {
        if (!isUnknown && operands.Any(static o => o.Kind == FingerprintOperandKind.Unknown))
            throw new ArgumentException(
                "Operands must not contain FingerprintOperandKind.Unknown; use the Unknown descriptor instead.",
                nameof(operands));
        Operands = Array.AsReadOnly(operands);
        Effects = effects;
        // A blank description is no description, matching the
        // generator's normalization of the attribute value.
        Description = string.IsNullOrWhiteSpace(description) ? null : description;
        IsUnknown = isUnknown;
    }

    /// <summary>Gets the declared operands, in pop order.</summary>
    public IReadOnlyList<FingerprintOperand> Operands { get; }

    /// <summary>Gets the declared side effects.</summary>
    public FingerprintEffects Effects { get; }

    /// <summary>
    /// Gets the human-readable description of the instruction,
    /// including its stack usage, or <see langword="null"/> when the
    /// instruction was registered without one. Presentation metadata
    /// only: it never affects execution and is deliberately excluded
    /// from descriptor equality, so rewording a description is not a
    /// behavioral change and a described descriptor still equals an
    /// undescribed one with the same operands and effects.
    /// </summary>
    public string? Description { get; }

    /// <summary>
    /// Gets whether this descriptor is the conservative
    /// <see cref="Unknown"/> placeholder rather than a real declaration.
    /// </summary>
    public bool IsUnknown { get; }

    /// <summary>
    /// Gets whether the instruction may wait for input. Unknown
    /// descriptors answer <see langword="true"/> conservatively.
    /// </summary>
    public bool MayWaitForInput =>
        (Effects & (FingerprintEffects.InputChar | FingerprintEffects.InputInt
            | FingerprintEffects.InputLine)) != 0;

    /// <inheritdoc/>
    public bool Equals(FingerprintInstructionDescriptor? other) =>
        other is not null && IsUnknown == other.IsUnknown && Effects == other.Effects
        && Operands.SequenceEqual(other.Operands);
    /// <inheritdoc/>
    public override bool Equals(object? obj) =>
        obj is FingerprintInstructionDescriptor other && Equals(other);
    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = (IsUnknown, Effects).GetHashCode();
        foreach (var operand in Operands)
            hash = hash * 31 + operand.GetHashCode();
        return hash;
    }
    /// <summary>Equality operator.</summary>
    public static bool operator ==(
        FingerprintInstructionDescriptor? left, FingerprintInstructionDescriptor? right) =>
        left is null ? right is null : left.Equals(right);
    /// <summary>Inequality operator.</summary>
    public static bool operator !=(
        FingerprintInstructionDescriptor? left, FingerprintInstructionDescriptor? right) =>
        !(left == right);
}

/// <summary>
/// A fingerprint instruction handler bundled with its static descriptor.
/// Semantics stacks hold definitions (not bare delegates) so metadata
/// travels with the handler through load/unload and FING swap/copy.
/// </summary>
public readonly struct FingerprintInstructionDefinition : IEquatable<FingerprintInstructionDefinition>
{
    /// <summary>Creates a definition from a handler and its descriptor.</summary>
    /// <param name="handler">The instruction handler.</param>
    /// <param name="descriptor">Static metadata; defaults to
    /// <see cref="FingerprintInstructionDescriptor.Unknown"/>.</param>
    public FingerprintInstructionDefinition(
        Func<IFungeExecutionContext, ValueTask> handler,
        FingerprintInstructionDescriptor? descriptor = null)
    {
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
        // The cancellation-aware view is materialized once, here, so
        // CancellableHandler returns a stable delegate for this
        // definition instead of allocating an adapter per access.
        _cancellableHandler = (ctx, _) => handler(ctx);
        _hasCancellationToken = false;
        _descriptor = descriptor ?? FingerprintInstructionDescriptor.Unknown;
    }

    /// <summary>
    /// Creates a definition from a cancellation-aware handler and its
    /// descriptor. The handler receives the execution's
    /// <see cref="CancellationToken"/> when the host dispatches through
    /// <see cref="InvokeAsync(IFungeExecutionContext, CancellationToken)"/>
    /// (the Processor and the generated runtime both do), so a handler
    /// waiting without emitting I/O events can still stop on
    /// cancellation. Dispatching through the token-less
    /// <see cref="Handler"/> passes <see cref="CancellationToken.None"/>.
    /// </summary>
    /// <param name="handler">The instruction handler.</param>
    /// <param name="descriptor">Static metadata; defaults to
    /// <see cref="FingerprintInstructionDescriptor.Unknown"/>.</param>
    public FingerprintInstructionDefinition(
        Func<IFungeExecutionContext, CancellationToken, ValueTask> handler,
        FingerprintInstructionDescriptor? descriptor = null)
    {
        _cancellableHandler = handler
            ?? throw new ArgumentNullException(nameof(handler));
        _handler = ctx => handler(ctx, CancellationToken.None);
        _hasCancellationToken = true;
        _descriptor = descriptor ?? FingerprintInstructionDescriptor.Unknown;
    }

    readonly Func<IFungeExecutionContext, ValueTask>? _handler;
    readonly Func<IFungeExecutionContext, CancellationToken, ValueTask>?
        _cancellableHandler;
    // Which delegate the definition was created from: equality and
    // hashing key on that original delegate, not on the adapter
    // materialized for the other shape, so two definitions wrapping
    // the same handler compare equal in either shape while a
    // token-less definition never equals a cancellation-aware one.
    readonly bool _hasCancellationToken;
    readonly FingerprintInstructionDescriptor? _descriptor;

    /// <summary>
    /// Gets the instruction handler. A <see langword="default"/> definition
    /// reflects, so it is safe to dispatch. For a definition created
    /// from a cancellation-aware handler this is a stable adapter that
    /// passes <see cref="CancellationToken.None"/>; prefer
    /// <see cref="InvokeAsync(IFungeExecutionContext, CancellationToken)"/>
    /// when a token is available. The adapter is per-definition:
    /// two equal definitions do not share one, so compare
    /// definitions, not their adapters.
    /// </summary>
    public Func<IFungeExecutionContext, ValueTask> Handler =>
        _handler ?? ReflectHandler;

    /// <summary>
    /// Gets the cancellation-aware instruction handler. A definition
    /// created from a token-less handler yields a stable adapter that
    /// ignores the token, and a <see langword="default"/> definition
    /// reflects, so it is safe to dispatch either way. The adapter
    /// is per-definition: two equal definitions do not share one,
    /// so compare definitions, not their adapters.
    /// </summary>
    public Func<IFungeExecutionContext, CancellationToken, ValueTask>
        CancellableHandler =>
        _cancellableHandler ?? ReflectCancellableHandler;

    /// <summary>
    /// Invokes the handler without a cancellation token. Equivalent
    /// to invoking <see cref="Handler"/>.
    /// </summary>
    /// <param name="context">The execution context.</param>
    /// <returns>A task that completes when the handler finishes.</returns>
    public ValueTask InvokeAsync(IFungeExecutionContext context) =>
        Handler(context);

    /// <summary>
    /// Invokes the handler, passing <paramref name="cancellationToken"/>
    /// to a cancellation-aware handler. A token-less handler is
    /// invoked as-is and cannot observe the token; the host's event
    /// relay still stops waiting for it on cancellation.
    /// </summary>
    /// <param name="context">The execution context.</param>
    /// <param name="cancellationToken">The execution's token.</param>
    /// <returns>A task that completes when the handler finishes.</returns>
    public ValueTask InvokeAsync(
        IFungeExecutionContext context,
        CancellationToken cancellationToken) =>
        _hasCancellationToken
            ? _cancellableHandler!(context, cancellationToken)
            : Handler(context);

    /// <summary>
    /// Gets the static metadata for this instruction. A
    /// <see langword="default"/> definition reports
    /// <see cref="FingerprintInstructionDescriptor.Unknown"/>.
    /// </summary>
    public FingerprintInstructionDescriptor Descriptor =>
        _descriptor ?? FingerprintInstructionDescriptor.Unknown;

    static readonly Func<IFungeExecutionContext, ValueTask> ReflectHandler =
        static ctx => { ctx.Reflect(); return default; };

    static readonly Func<IFungeExecutionContext, CancellationToken, ValueTask>
        ReflectCancellableHandler =
        static (ctx, _) => { ctx.Reflect(); return default; };

    /// <summary>
    /// The shared reflect-only definition: executing it reflects the
    /// instruction pointer. Semantics stacks can hold it directly (for
    /// example after <c>FING</c> <c>X</c>/<c>Z</c> copies an empty semantic), so state
    /// capture identifies it by identity rather than by origin
    /// fingerprint.
    /// </summary>
    public static FingerprintInstructionDefinition Reflect { get; } = new(
        ReflectHandler,
        new FingerprintInstructionDescriptor([], FingerprintEffects.MayReflect));

    /// <summary>
    /// Wraps a bare handler with the conservative
    /// <see cref="FingerprintInstructionDescriptor.Unknown"/> descriptor.
    /// </summary>
    public static implicit operator FingerprintInstructionDefinition(
        Func<IFungeExecutionContext, ValueTask> handler) => new(handler);

    /// <summary>
    /// Wraps a bare cancellation-aware handler with the conservative
    /// <see cref="FingerprintInstructionDescriptor.Unknown"/> descriptor.
    /// </summary>
    public static implicit operator FingerprintInstructionDefinition(
        Func<IFungeExecutionContext, CancellationToken, ValueTask> handler) =>
        new(handler);

    /// <inheritdoc/>
    public bool Equals(FingerprintInstructionDefinition other) =>
        _hasCancellationToken == other._hasCancellationToken
        && (_hasCancellationToken
            ? _cancellableHandler == other._cancellableHandler
            : Handler == other.Handler)
        && Descriptor.Equals(other.Descriptor);
    /// <inheritdoc/>
    public override bool Equals(object? obj) =>
        obj is FingerprintInstructionDefinition other && Equals(other);
    /// <inheritdoc/>
    public override int GetHashCode() => (
        _hasCancellationToken ? (object)_cancellableHandler! : Handler,
        Descriptor).GetHashCode();
    /// <summary>Equality operator.</summary>
    public static bool operator ==(
        FingerprintInstructionDefinition left, FingerprintInstructionDefinition right) =>
        left.Equals(right);
    /// <summary>Inequality operator.</summary>
    public static bool operator !=(
        FingerprintInstructionDefinition left, FingerprintInstructionDefinition right) =>
        !left.Equals(right);
}
