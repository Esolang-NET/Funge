using Esolang.Funge.Parser;

namespace Esolang.Funge.Processor;

public sealed partial class FungeProcessor
{
    // Execution-state capture/restore bookkeeping. A resumable state is
    // only well-defined at a step boundary: after a top-level (not
    // k-nested) step completes and before the instruction pointer
    // advances, or before an instruction that may wait for input runs.
    // The fields below record which of those the consumer is currently
    // stopped at; TryCaptureExecutionState transforms the live state
    // (applying the pending advance virtually and rotating execution
    // order so the next instruction pointer comes first).
    FungeExecutionState? _pendingState;
    IReadOnlyDictionary<FungeVector, int>? _pendingInitialCells;
    Dictionary<FungeVector, int>? _trackedSpaceChanges;
    bool _hasRun;
    bool _runActive;
    int _stepDepth;
    bool _atStepBoundary;
    // A completed top-level step whose advance has not been applied
    // yet. Unlike _atStepBoundary this survives enumerator disposal,
    // which runs the code after the step-event yield.
    bool _boundaryPending;
    bool _pausedInsideNestedStep;
    int _boundaryInstructionPointerId;
    // The instruction pointer that executes after the boundary step,
    // recorded before the step runs: t inserts its child after the
    // parent, but the live round-robin still runs the pre-existing
    // next instruction pointer (or wraps) before the child.
    int? _boundaryNextInstructionPointerId;
    bool _boundarySuppressAdvance;
    bool _boundaryQuit;
    int _boundaryExitCode;
    bool _inMayWaitStep;
    // The consumer is stopped at the first (unanswered) input event
    // of a top-level may-wait instruction: only then is the pre-wait
    // snapshot the resumable state.
    bool _atInputEvent;
    readonly HashSet<int> _terminationNotified = [];
    FungeExecutionState? _preWaitState;
    string? _preWaitUnavailableReason;
    FungeExecutionState? _cancelledState;
    string? _cancelledUnavailableReason;
    FungeExecutionState? _stepLimitState;
    string? _stepLimitUnavailableReason;
    bool _restoreFailed;

    /// <summary>
    /// Captures the complete resumable execution state at the current
    /// step boundary: while the enumerating consumer is stopped at a
    /// step event, at the input event of an instruction that may wait
    /// for input (when
    /// <see cref="FungeProcessorOptions.EnableExecutionStateCapture"/>
    /// is enabled; the state from before that instruction is returned,
    /// since it may already have popped operands), after a run stopped
    /// by <see cref="FungeContext.MaxSteps"/> at a step boundary (also
    /// only with capture enabled; a limit stop inside nested
    /// <c>k</c> iteration declines), or before the first
    /// run (the initial state, or the state given to
    /// <see cref="RestoreExecutionState"/>). The captured instruction
    /// pointers are positioned at the next cell each will execute, in
    /// execution order.
    /// </summary>
    /// <param name="state">The captured state, or <see langword="null"/> when capture is unavailable.</param>
    /// <param name="unavailableReason">
    /// Why capture is unavailable, or <see langword="null"/> on
    /// success: the consumer is stopped inside nested <c>k</c>
    /// iteration or mid-instruction, the run has ended, a loaded
    /// semantics entry
    /// cannot be identified with an available fingerprint instruction,
    /// or a fingerprint holds state that cannot be serialized (such as
    /// open file handles or sockets).
    /// </param>
    /// <returns>Whether a state was captured.</returns>
    public bool TryCaptureExecutionState(
        out FungeExecutionState? state, out string? unavailableReason)
    {
        if (_restoreFailed)
        { state = null; unavailableReason = "Restoring the execution state failed; there is no resumable state."; return false; }
        if (_pendingState is not null)
        {
            state = _pendingState;
            unavailableReason = null;
            return true;
        }
        if (!_hasRun)
        {
            var initial = new InstructionPointer(_nextIpId, _stackQuota, _operationBudget);
            return TryBuildExecutionState(
                [initial], advanceInstructionPointerId: null,
                suppressAdvance: false, quit: false, exitCode: 0, steps: 0,
                nextInstructionPointerId: _nextIpId + 1,
                spaceChanges: [], out state, out unavailableReason);
        }
        if (_cancelledState is not null || _cancelledUnavailableReason is not null)
        {
            state = _cancelledState;
            unavailableReason = _cancelledUnavailableReason;
            return state is not null;
        }
        if (_stepLimitState is not null || _stepLimitUnavailableReason is not null)
        {
            state = _stepLimitState;
            unavailableReason = _stepLimitUnavailableReason;
            return state is not null;
        }
        if (_inMayWaitStep && _atInputEvent)
        {
            state = _preWaitState;
            unavailableReason = _preWaitUnavailableReason;
            return state is not null;
        }
        if (!_runActive)
        {
            state = null;
            unavailableReason = "The execution has ended; there is no resumable state.";
            return false;
        }
        if (!_atStepBoundary)
        {
            state = null;
            unavailableReason = _pausedInsideNestedStep
                ? "The execution is paused inside nested k iteration, which cannot be resumed from a captured state."
                : "The execution is not stopped at a step boundary.";
            return false;
        }
        return TryCaptureBoundaryState(out state, out unavailableReason);
    }

    /// <summary>
    /// Restores a previously captured execution state so the next run
    /// continues from it instead of from the initial instruction
    /// pointer. Call this before the first run, on a context whose
    /// space is the space the captured run started with (for example a
    /// freshly parsed source): the captured space changes are applied
    /// onto it, and the display snapshot diff
    /// (<see cref="FungeContext.CaptureState"/>) keeps diffing against
    /// that starting space. Step counting continues from
    /// <see cref="FungeExecutionState.Steps"/>, including against
    /// <see cref="FungeContext.MaxSteps"/>.
    /// </summary>
    /// <param name="state">
    /// The state to restore. It may come from an untrusted source (a
    /// client-supplied state token): instruction pointer IDs must be
    /// unique, semantics must resolve against the fingerprints in
    /// <see cref="FungeProcessorOptions.Fingerprints"/> (so a state
    /// cannot enable fingerprints the host did not allow), and the
    /// configured resource limits are enforced on the restored
    /// instruction pointers, stack cells, and space cells.
    /// </param>
    /// <param name="cancellationToken">
    /// Checked while replaying the random draws, so a host timeout
    /// bounds restoring a state with many consumed draws.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The state is malformed or references unavailable fingerprints.</exception>
    /// <exception cref="FungeResourceLimitException">The state exceeds a configured resource limit.</exception>
    /// <exception cref="InvalidOperationException">The processor has already run or a state is already restored.</exception>
    public void RestoreExecutionState(
        FungeExecutionState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (_hasRun || _pendingState is not null)
            throw new InvalidOperationException(
                "RestoreExecutionState must be called once, before the first run.");
        ValidateRestoredState(state);

        try
        {
        _pendingInitialCells = _space.SnapshotCells();
        var tracked = new Dictionary<FungeVector, int>();
        foreach (var change in state.SpaceChanges)
        {
            _space[change.Position] = change.Cell;
            if (change.Cell != InitialCellValue(change.Position))
                tracked[change.Position] = change.Cell;
        }
        if (state.HasSpaceBounds)
        {
            _space.EnsureBounds(state.SpaceMin);
            _space.EnsureBounds(state.SpaceMax);
        }
        _trackedSpaceChanges = tracked;
        _nextIpId = state.NextInstructionPointerId;
        _random.RestoreState(state.RandomSeed, state.RandomDraws, cancellationToken);
        RestoreFingerprintStates(state);
        _pendingState = state;
        }
        catch
        {
            // A failed restore (timeout during random replay, a
            // fingerprint rejecting its entries) may have partially
            // mutated the space, random source, or fingerprints:
            // never capture from this processor again.
            _restoreFailed = true;
            throw;
        }
    }

    int InitialCellValue(FungeVector position)
        => _pendingInitialCells is not null
            && _pendingInitialCells.TryGetValue(position, out var cell)
            ? cell
            : ' ';

    void ValidateRestoredState(FungeExecutionState state)
    {
        if (state.Steps < 0 || state.RandomDraws is < 0 or > 10_000_000_000
            || state.NextInstructionPointerId < 0)
            throw new ArgumentException("Invalid execution state counters.", nameof(state));
        if (_options.MaxInstructionPointers is { } maxIps
            && state.InstructionPointers.Count > maxIps)
            throw new FungeResourceLimitException(
                nameof(FungeProcessorOptions.MaxInstructionPointers), maxIps);

        var ids = new HashSet<int>();
        long stackCells = 0;
        long containers = 0;
        foreach (var ip in state.InstructionPointers)
        {
            if (ip.Id < 0 || !ids.Add(ip.Id)
                || ip.Id >= state.NextInstructionPointerId
                || ip.StackStack.Count == 0)
                throw new ArgumentException("Invalid instruction pointer in execution state.", nameof(state));
            // Cells and containers are capped separately: the
            // runtime quota charges cells only, so a state at the
            // cell cap must restore, while empty stacks/semantics
            // containers are bounded against amplification.
            containers += ip.StackStack.Count + ip.Semantics.Count;
            stackCells += ip.StackStack.Sum(static stack => (long)stack.Count);
            var letters = new HashSet<char>();
            foreach (var semantics in ip.Semantics)
            {
                if (semantics.Letter is < 'A' or > 'Z' || !letters.Add(semantics.Letter)
                    || semantics.Instructions.Count == 0)
                    throw new ArgumentException("Invalid semantics in execution state.", nameof(state));
                stackCells += semantics.Instructions.Count;
                foreach (var instruction in semantics.Instructions)
                {
                    if (instruction.Letter is < 'A' or > 'Z'
                        || instruction.Handprint != 0
                            && (!_fingerprintMap.TryGetValue(instruction.Handprint, out var fingerprint)
                                || !fingerprint.Instructions.ContainsKey(instruction.Letter)))
                        throw new ArgumentException(
                            "Execution state references a fingerprint instruction that is not available.",
                            nameof(state));
                }
            }
        }
        if (_options.MaxStackCells is { } maxStackCells
            && (stackCells > maxStackCells || containers > maxStackCells))
            throw new FungeResourceLimitException(
                nameof(FungeProcessorOptions.MaxStackCells), maxStackCells);

        if (!state.HasSpaceBounds
                && (_space.HasBounds || state.SpaceChanges.Count > 0)
            || state.HasSpaceBounds
            && (state.SpaceMin.X > state.SpaceMax.X
                || state.SpaceMin.Y > state.SpaceMax.Y
                || state.SpaceMin.Z > state.SpaceMax.Z
                || _space.HasBounds
                    && (state.SpaceMin.X > _space.MinX
                        || state.SpaceMin.Y > _space.MinY
                        || state.SpaceMin.Z > _space.MinZ
                        || state.SpaceMax.X < _space.MaxX
                        || state.SpaceMax.Y < _space.MaxY
                        || state.SpaceMax.Z < _space.MaxZ)))
            throw new ArgumentException("Invalid space bounds in execution state.", nameof(state));

        var changedPositions = new HashSet<FungeVector>();
        var spaceCells = (long)_space.CellCount;
        foreach (var change in state.SpaceChanges)
        {
            if (!changedPositions.Add(change.Position)
                || state.HasSpaceBounds
                    && (change.Position.X < state.SpaceMin.X
                        || change.Position.Y < state.SpaceMin.Y
                        || change.Position.Z < state.SpaceMin.Z
                        || change.Position.X > state.SpaceMax.X
                        || change.Position.Y > state.SpaceMax.Y
                        || change.Position.Z > state.SpaceMax.Z))
                throw new ArgumentException("Invalid space change in execution state.", nameof(state));
            var before = _space[change.Position];
            if (before == ' ' && change.Cell != ' ')
                spaceCells++;
            else if (before != ' ' && change.Cell == ' ')
                spaceCells--;
        }
        if (_options.MaxSpaceCells is { } maxSpaceCells && spaceCells > maxSpaceCells)
            throw new FungeResourceLimitException(
                nameof(FungeProcessorOptions.MaxSpaceCells), maxSpaceCells);

        var fingerprintHandprints = new HashSet<int>();
        foreach (var fingerprintState in state.FingerprintStates)
        {
            if (!fingerprintHandprints.Add(fingerprintState.Handprint)
                || !_fingerprintMap.ContainsKey(fingerprintState.Handprint))
                throw new ArgumentException(
                    "Execution state references a fingerprint that is not available.",
                    nameof(state));
        }
    }

    void RestoreFingerprintStates(FungeExecutionState state)
    {
        var byHandprint = state.FingerprintStates.ToDictionary(static s => s.Handprint);
        foreach (var (handprint, fingerprint) in _fingerprintMap)
        {
            if (fingerprint is not IFingerprintStateCapture capture)
            {
                if (byHandprint.TryGetValue(handprint, out var unsupported)
                    && unsupported.Entries.Count > 0)
                    throw new ArgumentException(
                        "Execution state carries state for a fingerprint that cannot restore it.",
                        nameof(state));
                continue;
            }
            capture.RestoreState(
                byHandprint.TryGetValue(handprint, out var fingerprintState)
                    ? fingerprintState.Entries
                    : []);
        }
    }

    // Space changes for capture: the incrementally tracked diff when
    // available, otherwise a scan against the recorded initial cells.
    IReadOnlyList<FungeSpaceChange> CurrentSpaceChanges()
    {
        if (_trackedSpaceChanges is not null)
            return [.. _trackedSpaceChanges
                .Select(static pair => new FungeSpaceChange(pair.Key, pair.Value))
                .OrderBy(static change => change.Position.Z)
                .ThenBy(static change => change.Position.Y)
                .ThenBy(static change => change.Position.X)];

        var initial = Context.InitialCells!;
        var current = _space.SnapshotCells();
        var changes = new List<FungeSpaceChange>();
        foreach (var (position, before) in initial)
        {
            var after = current.TryGetValue(position, out var cell) ? cell : ' ';
            if (before != after)
                changes.Add(new FungeSpaceChange(position, after));
        }
        foreach (var (position, after) in current)
        {
            if (!initial.ContainsKey(position))
                changes.Add(new FungeSpaceChange(position, after));
        }
        return [.. changes
            .OrderBy(static change => change.Position.Z)
            .ThenBy(static change => change.Position.Y)
            .ThenBy(static change => change.Position.X)];
    }

    // Records a space write in the tracked diff, when tracking is on
    // (execution-state capture enabled, or a restored state). The diff
    // base is the cells recorded when the run started.
    internal void RecordSpaceChange(FungeVector position, int value)
    {
        if (_trackedSpaceChanges is null)
            return;
        var initial = Context.InitialCells is not null
            && Context.InitialCells.TryGetValue(position, out var cell)
            ? cell
            : ' ';
        if (value == initial)
            _trackedSpaceChanges.Remove(position);
        else
            _trackedSpaceChanges[position] = value;
    }

    bool TryBuildExecutionState(
        IReadOnlyList<InstructionPointer> orderedInstructionPointers,
        int? advanceInstructionPointerId,
        bool suppressAdvance,
        bool quit,
        int exitCode,
        long steps,
        int nextInstructionPointerId,
        IReadOnlyList<FungeSpaceChange> spaceChanges,
        out FungeExecutionState? state,
        out string? unavailableReason)
    {
        // Resolve every semantics entry back to its origin fingerprint
        // instruction by handler identity. A definition shared by two
        // fingerprints (same static handler) is ambiguous and cannot
        // be captured faithfully.
        var origins = new Dictionary<FingerprintInstructionDefinition, FungeSemanticsInstruction>();
        var ambiguous = new HashSet<FingerprintInstructionDefinition>();
        foreach (var (handprint, fingerprint) in _fingerprintMap)
        {
            foreach (var (letter, definition) in fingerprint.Instructions)
            {
                if (origins.TryGetValue(definition, out var existing))
                {
                    if (existing.Handprint != handprint)
                        ambiguous.Add(definition);
                }
                else
                {
                    origins[definition] = new FungeSemanticsInstruction(handprint, letter);
                }
            }
        }

        var instructionPointers = new List<FungeInstructionPointerState>();
        foreach (var ip in orderedInstructionPointers)
        {
            var isAdvancing = ip.Id == advanceInstructionPointerId;
            if (isAdvancing && ip.IsStopped)
                continue;
            var position = isAdvancing && !suppressAdvance && !quit
                ? _space.Advance(ip.Position, ip.Delta)
                : ip.Position;

            var semantics = new List<FungeSemanticsStack>();
            foreach (var (letter, stack) in ip.Semantics.OrderBy(static pair => pair.Key))
            {
                if (stack.Count == 0)
                    continue;
                var instructions = new List<FungeSemanticsInstruction>();
                foreach (var definition in stack.Reverse())
                {
                    if (definition.Equals(FingerprintInstructionDefinition.Reflect))
                    {
                        // Reflect placeholder (e.g. FING X/Z): handprint
                        // 0 marks it, restored without a fingerprint.
                        instructions.Add(new FungeSemanticsInstruction(0, letter));
                        continue;
                    }
                    if (ambiguous.Contains(definition)
                        || !origins.TryGetValue(definition, out var origin))
                    {
                        state = null;
                        unavailableReason =
                            "A loaded fingerprint instruction cannot be identified with an " +
                            "available fingerprint, so the execution cannot be serialized.";
                        return false;
                    }
                    instructions.Add(origin);
                }
                semantics.Add(new FungeSemanticsStack(letter, instructions));
            }

            // AllStacks enumerates TOSS first and each stack top-first;
            // the state lists both bottom-first.
            var stackStack = ip.StackStack.AllStacks
                .Reverse()
                .Select(static stack => (IReadOnlyList<int>)[.. stack.Reverse()])
                .ToArray();
            instructionPointers.Add(new FungeInstructionPointerState(
                ip.Id, position, ip.Delta, ip.Offset, ip.StringMode,
                ip.HoverMode, ip.InvertMode, ip.QueueMode, ip.SwitchMode,
                stackStack, semantics));
        }

        // Per-IP state of an instruction pointer that just stopped
        // (@) is dropped: its termination notification has not run
        // yet at the step boundary, but the IP is already excluded
        // from the captured state. Only lifecycle fingerprints key
        // entries by IP ID.
        var stoppedIds = orderedInstructionPointers
            .Where(static ip => ip.IsStopped)
            .Select(static ip => (long)ip.Id)
            .ToHashSet();
        foreach (var stoppedId in stoppedIds)
            NotifyInstructionPointerTerminated((int)stoppedId);
        var fingerprintStates = new List<FungeFingerprintState>();
        foreach (var (handprint, fingerprint) in _fingerprintMap.OrderBy(static pair => pair.Key))
        {
            if (fingerprint is not IFingerprintStateCapture capture)
                continue;
            if (!capture.TryCaptureState(out var entries))
            {
                state = null;
                unavailableReason =
                    $"Fingerprint {DescribeHandprint(handprint)} holds state that cannot be " +
                    "serialized (such as open file handles or sockets).";
                return false;
            }
            if (stoppedIds.Count > 0
                && fingerprint is IFungeInstructionPointerLifecycle)
                entries = [.. entries.Where(entry => !stoppedIds.Contains(entry.Key))];
            fingerprintStates.Add(new FungeFingerprintState(handprint, entries));
        }

        var (seed, draws) = _random.CaptureState();
        state = new FungeExecutionState(
            steps, nextInstructionPointerId, quit, exitCode, seed, draws,
            instructionPointers, spaceChanges, _space.HasBounds,
            new FungeVector(_space.MinX, _space.MinY, _space.MinZ),
            new FungeVector(_space.MaxX, _space.MaxY, _space.MaxZ),
            fingerprintStates);
        unavailableReason = null;
        return true;
    }

    static string DescribeHandprint(int handprint)
    {
        var chars = new[]
        {
            (char)(handprint >> 24 & 0xFF), (char)(handprint >> 16 & 0xFF),
            (char)(handprint >> 8 & 0xFF), (char)(handprint & 0xFF),
        };
        var name = new string(chars).TrimStart('\0');
        return name.Length > 0 && name.All(static c => c is >= '!' and <= '~')
            ? name
            : $"0x{handprint:X8}";
    }

    // Snapshots the resumable state from before a may-wait instruction,
    // called before it runs when capture is enabled. The instruction
    // pointer is already at the cell it is about to execute, so no
    // advance is applied; execution order rotates to start with it.
    void CapturePreWaitState(
        InstructionPointer ip, LinkedList<InstructionPointer> ips)
    {
        var node = ips.First;
        while (node!.Value != ip)
            node = node.Next;
        var ordered = RotateFrom(ips, node);
        TryBuildExecutionState(
            ordered, advanceInstructionPointerId: null, suppressAdvance: false,
            quit: false, exitCode: 0, Context.Steps, _nextIpId,
            CurrentSpaceChanges(), out _preWaitState, out _preWaitUnavailableReason);
        _inMayWaitStep = true;
    }

    // Captures the state at the last completed step boundary, with
    // the pending advance applied virtually.
    bool TryCaptureBoundaryState(
        out FungeExecutionState? state, out string? unavailableReason)
    {
        var live = Context.LiveInstructionPointers!;
        // Every instruction pointer stopped; restoring completes immediately.
        if (live.Count == 0)
            return TryBuildExecutionState([], null, false, _boundaryQuit, _boundaryExitCode, Context.Steps, _nextIpId, CurrentSpaceChanges(), out state, out unavailableReason);
        // Rotate so the instruction pointer that executes next in
        // the live round-robin comes first on resume. That is the
        // next pointer recorded before the boundary step ran, not
        // node.Next now: t inserts its child after the parent, but
        // the child runs only after the pre-existing next pointer
        // (or the wrap to the first).
        var node = live.First;
        if (_boundaryNextInstructionPointerId is { } nextId)
        {
            while (node!.Value.Id != nextId)
                node = node.Next;
        }
        var ordered = RotateFrom(live, node!);
        return TryBuildExecutionState(
            ordered, _boundaryInstructionPointerId, _boundarySuppressAdvance,
            _boundaryQuit, _boundaryExitCode, Context.Steps, _nextIpId,
            CurrentSpaceChanges(), out state, out unavailableReason);
    }

    // Snapshots the boundary state when cancellation stops the run
    // between steps: the next instruction pointer is already advanced
    // to its next cell, so no virtual advance is applied. The
    // snapshot is taken before termination notifications clear
    // per-IP fingerprint state, and stays available after the end
    // event so a host timeout landing between steps still resumes.
    void CaptureCancelledBoundary(
        LinkedList<InstructionPointer> ips, LinkedListNode<InstructionPointer> next,
        bool quit = false, int exitCode = 0)
    {
        var ordered = RotateFrom(ips, next);
        TryBuildExecutionState(
            ordered, advanceInstructionPointerId: null, suppressAdvance: false,
            quit, exitCode, Context.Steps, _nextIpId,
            CurrentSpaceChanges(), out _cancelledState, out _cancelledUnavailableReason);
    }

    // Snapshots the boundary state when the step limit stops the run
    // before the next top-level instruction: that instruction pointer
    // is already advanced to its next cell, so no virtual advance is
    // applied and execution order rotates to start with it. A limit
    // stop inside nested k iteration records why no state is
    // available instead. Only called when execution-state capture
    // is enabled, like the cancelled-boundary snapshot.
    void CaptureStepLimitState(
        LinkedList<InstructionPointer> ips,
        LinkedListNode<InstructionPointer> next,
        bool isTopLevel)
    {
        if (!isTopLevel)
        {
            _stepLimitUnavailableReason =
                "The execution stopped inside nested k iteration, which cannot be resumed from a captured state.";
            return;
        }
        var ordered = RotateFrom(ips, next);
        TryBuildExecutionState(
            ordered, advanceInstructionPointerId: null, suppressAdvance: false,
            quit: false, exitCode: 0, Context.Steps, _nextIpId,
            CurrentSpaceChanges(), out _stepLimitState, out _stepLimitUnavailableReason);
    }

    // Instruction pointers in execution order starting at the given
    // node, wrapping around the round-robin list.
    static List<InstructionPointer> RotateFrom(
        LinkedList<InstructionPointer> ips, LinkedListNode<InstructionPointer> start)
    {
        var ordered = new List<InstructionPointer>(ips.Count);
        var current = start;
        do
        {
            ordered.Add(current.Value);
            current = current.Next ?? ips.First!;
        }
        while (current != start);
        return ordered;
    }

    // Builds the live instruction pointers for a restored state,
    // charging their stack cells and semantics against the quota.
    LinkedList<InstructionPointer> BuildRestoredInstructionPointers(FungeExecutionState state)
    {
        var ips = new LinkedList<InstructionPointer>();
        foreach (var ipState in state.InstructionPointers)
        {
            var stackStack = StackStack.FromState(
                ipState.StackStack, ipState.InvertMode, ipState.QueueMode, _stackQuota);
            var ip = new InstructionPointer(ipState.Id, stackStack, _operationBudget)
            {
                Position = ipState.Position,
                Delta = ipState.Delta,
                Offset = ipState.Offset,
                StringMode = ipState.StringMode,
                HoverMode = ipState.HoverMode,
                SwitchMode = ipState.SwitchMode,
            };
            foreach (var semantics in ipState.Semantics)
            {
                var stack = new Stack<FingerprintInstructionDefinition>();
                foreach (var instruction in semantics.Instructions)
                    stack.Push(instruction.Handprint == 0
                        ? FingerprintInstructionDefinition.Reflect
                        : _fingerprintMap[instruction.Handprint]
                            .Instructions[instruction.Letter]);
                _stackQuota.Charge(stack.Count);
                ip.Semantics[semantics.Letter] = stack;
            }
            ips.AddLast(ip);
        }
        return ips;
    }
}
