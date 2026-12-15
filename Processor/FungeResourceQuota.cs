namespace Esolang.Funge.Processor;

/// <summary>
/// Shared counter enforcing <see cref="FungeProcessorOptions.MaxStackCells"/>
/// across every instruction pointer of one processor run. A
/// <see langword="null"/> limit means unlimited (counting is skipped).
/// </summary>
sealed class StackCellQuota(int? limit)
{
    long _count;

    /// <summary>Charges <paramref name="cells"/> new stack cells, throwing when over the limit.</summary>
    public void Charge(long cells)
    {
        if (limit is not { } max)
            return;
        if (_count + cells > max)
            throw new FungeResourceLimitException(nameof(FungeProcessorOptions.MaxStackCells), max);
        _count += cells;
    }

    /// <summary>Releases <paramref name="cells"/> previously charged stack cells.</summary>
    public void Release(long cells)
    {
        if (limit is null)
            return;
        _count = Math.Max(0, _count - cells);
    }
}

/// <summary>
/// Per-fingerprint-instruction operation budget enforcing
/// <see cref="FungeProcessorOptions.MaxCellsPerInstruction"/> on the
/// stack/space operations a fingerprint performs through its execution
/// context. Bulk fingerprint instructions (for example TOYS rectangle
/// copies) loop over stack-controlled sizes inside a single instruction;
/// charging every context operation bounds that loop even when it writes
/// only spaces or pops from an empty stack. Inactive (and free) outside
/// fingerprint dispatch and when no limit is configured.
/// </summary>
sealed class InstructionOperationBudget(int? limit)
{
    long _count;
    bool _active;

    /// <summary>Starts a fresh budget for one fingerprint instruction.</summary>
    public void Begin()
    {
        _count = 0;
        _active = limit is not null;
    }

    /// <summary>Ends the current fingerprint instruction budget.</summary>
    public void End() => _active = false;

    /// <summary>Charges one context operation, throwing when over the limit.</summary>
    public void Charge()
    {
        if (!_active)
            return;
        if (++_count > limit!.Value)
            throw new FungeResourceLimitException(nameof(FungeProcessorOptions.MaxCellsPerInstruction), limit.Value);
    }
}
