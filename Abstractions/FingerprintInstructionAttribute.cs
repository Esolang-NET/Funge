namespace Esolang.Funge;

/// <summary>
/// Declares a method as the handler for one fingerprint instruction letter.
/// The fingerprint source generator reads this attribute together with the
/// method's parameters (parameter injection: each parameter declares one
/// operand popped from the stack, in parameter order) and generates the
/// containing partial class's <see cref="IFingerprint.Instructions"/>
/// dictionary, including a <see cref="FingerprintInstructionDescriptor"/>
/// per instruction. The containing class must be declared
/// <c>partial</c> (standard fingerprints use <c>sealed partial class</c>)
/// so the generator can emit the other half.
/// </summary>
/// <remarks>
/// Recognized parameter types, in pop order:
/// <list type="bullet">
/// <item><see cref="int"/> — one cell (<see cref="FingerprintOperandKind.Cell"/>).</item>
/// <item><see cref="VectorOperand"/> — one vector.</item>
/// <item><see cref="string"/> — one 0-terminated string (0gnirts).</item>
/// <item><see cref="CountedCells"/> — a count cell followed by that many cells.</item>
/// <item><see cref="WholeStack"/> — the whole top-of-stack-stack.</item>
/// <item><see cref="IFungeExecutionContext"/> — the execution context;
/// not an operand, may appear in any position.</item>
/// <item><see cref="CancellationToken"/> — the execution's cancellation
/// token; not an operand, may appear in any position, at most once.
/// A handler that waits without emitting I/O events should observe it
/// (directly, or through the token-taking
/// <see cref="FungeIoContextExtensions"/> I/O overloads) so the wait
/// stops when the host cancels the execution.</item>
/// </list>
/// Recognized return types: <see langword="void"/> and
/// <see cref="ValueTask"/> (no result), <see cref="int"/> (pushed),
/// <see cref="VectorOperand"/> (pushed as a vector), and
/// <see cref="string"/> (pushed as a 0gnirts). Side effects that do not
/// appear in the signature are declared with <see cref="Effects"/>.
/// </remarks>
/// <param name="letter">The instruction letter (<c>'A'</c>–<c>'Z'</c>).</param>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class FingerprintInstructionAttribute(char letter) : Attribute
{
    /// <summary>Gets the instruction letter (<c>'A'</c>–<c>'Z'</c>).</summary>
    public char Letter { get; } = letter;

    /// <summary>
    /// Gets or sets the side effects this instruction may perform beyond
    /// popping its declared operands and pushing its result.
    /// </summary>
    public FingerprintEffects Effects { get; set; }

    /// <summary>
    /// Gets or sets a human-readable description of what this
    /// instruction does, including its stack usage. The generator
    /// carries it into the generated
    /// <see cref="FingerprintInstructionDescriptor.Description"/> so
    /// hosts can present the instruction without running it; it is
    /// <see langword="null"/> when not declared.
    /// </summary>
    public string? Description { get; set; }
}

/// <summary>
/// A three-cell vector operand/result for fingerprint instructions.
/// Popping reads z, then y, then x; pushing writes x, then y, then z.
/// </summary>
/// <param name="x">The x component.</param>
/// <param name="y">The y component.</param>
/// <param name="z">The z component.</param>
public readonly struct VectorOperand(int x, int y, int z) : IEquatable<VectorOperand>
{
    /// <summary>Gets the x component.</summary>
    public int X { get; } = x;
    /// <summary>Gets the y component.</summary>
    public int Y { get; } = y;
    /// <summary>Gets the z component.</summary>
    public int Z { get; } = z;

    /// <inheritdoc/>
    public bool Equals(VectorOperand other) => X == other.X && Y == other.Y && Z == other.Z;
    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is VectorOperand other && Equals(other);
    /// <inheritdoc/>
    public override int GetHashCode() => (X * 397) ^ (Y * 31) ^ Z;
    /// <summary>Equality operator.</summary>
    public static bool operator ==(VectorOperand left, VectorOperand right) => left.Equals(right);
    /// <summary>Inequality operator.</summary>
    public static bool operator !=(VectorOperand left, VectorOperand right) => !left.Equals(right);
}

/// <summary>
/// A count-prefixed cells operand: the first cell popped is the count,
/// followed by that many cells (in pop order).
/// </summary>
/// <param name="cells">The cells after the count, in pop order.</param>
public readonly struct CountedCells(IReadOnlyList<int> cells)
{
    /// <summary>Gets the cells after the count, in pop order.</summary>
    public IReadOnlyList<int> Cells { get; } =
        cells ?? throw new ArgumentNullException(nameof(cells));
}

/// <summary>
/// The whole top-of-stack-stack as an operand, in pop order
/// (top cell first). Popping it empties the stack.
/// </summary>
/// <param name="cells">All cells of the stack, top first.</param>
public readonly struct WholeStack(IReadOnlyList<int> cells)
{
    /// <summary>Gets all cells of the stack, top first.</summary>
    public IReadOnlyList<int> Cells { get; } =
        cells ?? throw new ArgumentNullException(nameof(cells));
}
