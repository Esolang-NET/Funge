using Esolang.Funge.Parser;
using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Processor;

/// <summary>
/// Represents the execution state of a single Instruction Pointer (IP) in Funge-98.
/// </summary>
sealed partial class InstructionPointer
{
    /// <summary>Gets the unique identifier for this IP.</summary>
    public int Id { get; }

    /// <summary>Gets or sets the current position in FungeSpace.</summary>
    public FungeVector Position { get; set; }

    /// <summary>Gets or sets the current movement delta (direction).</summary>
    public FungeVector Delta { get; set; } = FungeVector.East;

    /// <summary>Gets or sets the storage offset used by <c>g</c>/<c>p</c> instructions.</summary>
    public FungeVector Offset { get; set; }

    /// <summary>Gets the stack stack for this IP.</summary>
    public StackStack StackStack { get; }

    /// <summary>Gets or sets whether this IP is in string mode.</summary>
    public bool StringMode { get; set; }

    /// <summary>Gets or sets whether this IP has been stopped (by <c>@</c>).</summary>
    public bool IsStopped { get; set; }

    /// <summary>Gets or sets whether hovermode (<c>MODE</c> <c>H</c>) is active for this IP.</summary>
    public bool HoverMode { get; set; }

    /// <summary>Gets or sets whether invertmode (<c>MODE</c> <c>I</c>) is active for this IP.</summary>
    public bool InvertMode
    {
        get => StackStack.InvertMode;
        set => StackStack.InvertMode = value;
    }

    /// <summary>Gets or sets whether queuemode (<c>MODE</c> <c>Q</c>) is active for this IP.</summary>
    public bool QueueMode
    {
        get => StackStack.QueueMode;
        set => StackStack.QueueMode = value;
    }

    /// <summary>Gets or sets whether switchmode (<c>MODE</c> <c>S</c>) is active for this IP.</summary>
    public bool SwitchMode { get; set; }

    /// <summary>Gets or sets the cached fingerprint execution context factory for this IP.</summary>
    public FungeFingerprintExecutionContextFactory? ExecutionContextFactory { get; set; }

    /// <summary>
    /// Applies a cardinal direction instruction to <see cref="Delta"/>, adding when <see cref="HoverMode"/> is active
    /// or replacing otherwise.
    /// </summary>
    public void ApplyCardinalDirection(FungeVector direction)
        => Delta = HoverMode ? Delta + direction : direction;

    /// <summary>
    /// Gets or sets whether the current instruction requested suppressing the post-tick advance.
    /// </summary>
    public bool SuppressAdvanceRequested { get; set; }

    /// <summary>
    /// Gets the per-letter fingerprint instruction stacks for this IP.
    /// Key: uppercase letter <c>'A'</c>–<c>'Z'</c>.
    /// Value: stack of overrides, where the top is the currently active instruction.
    /// </summary>
    public Dictionary<char, Stack<FingerprintInstruction>> Semantics { get; } = [];

    /// <summary>
    /// Per-fingerprint-instruction operation budget shared by all IPs of a
    /// run; charged by context stack/space operations during fingerprint
    /// dispatch.
    /// </summary>
    public InstructionOperationBudget OperationBudget { get; }

    /// <summary>Initializes an IP with the given ID and a new empty stack stack.</summary>
    public InstructionPointer(int id, StackCellQuota? quota = null, InstructionOperationBudget? budget = null)
        : this(id, new StackStack(quota), budget) { }

    InstructionPointer(int id, StackStack stackStack, InstructionOperationBudget? budget = null)
    {
        Id = id;
        StackStack = stackStack;
        OperationBudget = budget ?? new InstructionOperationBudget(null);
    }

    /// <summary>
    /// Creates a child IP for the <c>t</c> (Split) instruction.
    /// The child shares the same position, a deep copy of the stack stack,
    /// and a reflected delta. Loaded fingerprint semantics and execution modes are also deep-copied.
    /// </summary>
    /// <param name="newId">Unique ID for the new child IP.</param>
    /// <returns>The new child IP.</returns>
    public InstructionPointer CreateChild(int newId)
    {
        var child = new InstructionPointer(newId, StackStack.Clone(), OperationBudget)
        {
            Position = Position,
            Delta = Delta.Reflect(),
            Offset = Offset,
            StringMode = StringMode,
            HoverMode = HoverMode,
            SwitchMode = SwitchMode,
        };
        foreach (var (letter, stack) in Semantics)
            child.Semantics[letter] = new Stack<FingerprintInstruction>(stack.Reverse());
        return child;
    }
}
