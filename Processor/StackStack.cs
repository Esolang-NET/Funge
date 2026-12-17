namespace Esolang.Funge.Processor;

/// <summary>
/// Implements the Funge-98 stack stack: a stack of stacks.
/// The topmost stack is the TOSS (Top Of Stack Stack).
/// The second stack (if present) is the SOSS (Second On Stack Stack).
/// </summary>
sealed class StackStack
{
    readonly LinkedList<LinkedList<int>> _stacks = new();
    readonly StackCellQuota _quota;

    /// <summary>Initializes a new stack stack with a single empty TOSS.</summary>
    public StackStack(StackCellQuota? quota = null)
    {
        _quota = quota ?? new StackCellQuota(null);
        _stacks.AddFirst(new LinkedList<int>());
    }

    StackStack(LinkedList<LinkedList<int>> stacks, bool invertMode, bool queueMode, StackCellQuota quota)
    {
        _stacks = stacks;
        InvertMode = invertMode;
        QueueMode = queueMode;
        _quota = quota;
    }

    /// <summary>Gets the total number of cells held in all stacks of this stack stack.</summary>
    public long TotalCells => _stacks.Sum(static stack => (long)stack.Count);

    /// <summary>Releases this stack stack's cells from the shared quota (IP termination).</summary>
    public void ReleaseQuota() => _quota.Release(TotalCells);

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
        _quota.Charge(1);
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

        _quota.Release(1);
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
    public void PushSoss(int value)
    {
        _quota.Charge(1);
        SOSS!.AddFirst(value);
    }

    /// <summary>Pops a value from the top of the SOSS. Returns <c>0</c> if the SOSS is empty.</summary>
    public int PopSoss()
    {
        var soss = SOSS!;
        if (soss.Count == 0)
            return 0;
        _quota.Release(1);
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
        {
            _quota.Release(TOSS.Count);
            _stacks.RemoveFirst();
        }
    }

    /// <summary>Clears all items from the TOSS.</summary>
    public void ClearToss()
    {
        _quota.Release(TOSS.Count);
        TOSS.Clear();
    }

    /// <summary>Enumerates all stacks from TOSS downward.</summary>
    public IEnumerable<LinkedList<int>> AllStacks => _stacks;

    // Builds a stack stack from captured state: stacks bottom-first,
    // each stack bottom element first. Charges the cells against the
    // quota, as Clone does.
    internal static StackStack FromState(
        IReadOnlyList<IReadOnlyList<int>> stacks,
        bool invertMode,
        bool queueMode,
        StackCellQuota quota)
    {
        quota.Charge(stacks.Sum(static stack => (long)stack.Count));
        var list = new LinkedList<LinkedList<int>>();
        foreach (var stack in stacks)
            list.AddFirst(new LinkedList<int>(stack.Reverse()));
        return new StackStack(list, invertMode, queueMode, quota);
    }

    /// <summary>Creates a deep copy of this stack stack.</summary>
    public StackStack Clone()
    {
        // Charge the copy up front so a split cannot double memory past the
        // limit; the charge is released when the child IP terminates.
        _quota.Charge(TotalCells);
        var newList = new LinkedList<LinkedList<int>>();
        foreach (var stack in _stacks)
            newList.AddLast(new LinkedList<int>(stack));
        return new StackStack(newList, InvertMode, QueueMode, _quota);
    }
}
