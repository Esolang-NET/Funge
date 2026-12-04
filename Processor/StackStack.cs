namespace Esolang.Funge.Processor;

/// <summary>
/// Implements the Funge-98 stack stack: a stack of stacks.
/// The topmost stack is the TOSS (Top Of Stack Stack).
/// The second stack (if present) is the SOSS (Second On Stack Stack).
/// </summary>
sealed class StackStack
{
    readonly LinkedList<LinkedList<int>> _stacks = new();

    /// <summary>Initializes a new stack stack with a single empty TOSS.</summary>
    public StackStack() => _stacks.AddFirst(new LinkedList<int>());

    StackStack(LinkedList<LinkedList<int>> stacks, bool invertMode, bool queueMode)
    {
        _stacks = stacks;
        InvertMode = invertMode;
        QueueMode = queueMode;
    }

    /// <summary>Gets or sets whether invertmode (push to bottom of TOSS) is active.</summary>
    public bool InvertMode { get; set; }

    /// <summary>Gets or sets whether queuemode (pop from bottom of TOSS) is active.</summary>
    public bool QueueMode { get; set; }

    /// <summary>Gets the top-of-stack-stack (current active stack; First = top, Last = bottom).</summary>
    public LinkedList<int> TOSS => _stacks.First!.Value;

    /// <summary>Gets the second-on-stack-stack, or <see langword="null"/> if there is only one stack.</summary>
    public LinkedList<int>? SOSS => _stacks.Count >= 2 ? _stacks.First!.Next!.Value : null;

    /// <summary>Gets whether a SOSS exists.</summary>
    public bool HasSOSS => _stacks.Count >= 2;

    /// <summary>Gets the total number of stacks in the stack stack.</summary>
    public int StackCount => _stacks.Count;

    /// <summary>Pushes a value onto the TOSS (or bottom of TOSS when <see cref="InvertMode"/> is active).</summary>
    public void Push(int value)
    {
        if (InvertMode)
            TOSS.AddLast(value);
        else
            TOSS.AddFirst(value);
    }

    /// <summary>Pops a value from the TOSS (or bottom of TOSS when <see cref="QueueMode"/> is active). Returns <c>0</c> if the TOSS is empty.</summary>
    public int Pop()
    {
        var toss = TOSS;
        if (toss.Count == 0)
            return 0;

        if (QueueMode)
        {
            var value = toss.Last!.Value;
            toss.RemoveLast();
            return value;
        }
        else
        {
            var value = toss.First!.Value;
            toss.RemoveFirst();
            return value;
        }
    }

    /// <summary>Peeks at the next value that <see cref="Pop"/> would return without removing it. Returns <c>0</c> if empty.</summary>
    public int Peek()
    {
        var toss = TOSS;
        if (toss.Count == 0)
            return 0;
        return QueueMode ? toss.Last!.Value : toss.First!.Value;
    }

    /// <summary>Pushes a value onto the top of the SOSS.</summary>
    public void PushSoss(int value) => SOSS!.AddFirst(value);

    /// <summary>Pops a value from the top of the SOSS. Returns <c>0</c> if the SOSS is empty.</summary>
    public int PopSoss()
    {
        var soss = SOSS!;
        if (soss.Count == 0)
            return 0;
        var value = soss.First!.Value;
        soss.RemoveFirst();
        return value;
    }

    /// <summary>Pushes a new empty stack onto the stack stack, making it the new TOSS.</summary>
    public void PushNewStack() => _stacks.AddFirst(new LinkedList<int>());

    /// <summary>
    /// Pops the current TOSS from the stack stack (discarding its remaining contents),
    /// making the previous SOSS the new TOSS. Does nothing if there is only one stack.
    /// </summary>
    public void PopCurrentStack()
    {
        if (_stacks.Count > 1)
            _stacks.RemoveFirst();
    }

    /// <summary>Clears all items from the TOSS.</summary>
    public void ClearToss() => TOSS.Clear();

    /// <summary>Enumerates all stacks from TOSS downward.</summary>
    public IEnumerable<LinkedList<int>> AllStacks => _stacks;

    /// <summary>Creates a deep copy of this stack stack.</summary>
    public StackStack Clone()
    {
        var newList = new LinkedList<LinkedList<int>>();
        foreach (var stack in _stacks)
            newList.AddLast(new LinkedList<int>(stack));
        return new StackStack(newList, InvertMode, QueueMode);
    }
}
