using Esolang.Processor;
using System.Runtime.CompilerServices;
using static Esolang.Processor.IOEvent;

namespace Esolang.Funge.Processor;

public sealed partial class FungeProcessor : IEventProcessor
{

    sealed class FungeState
    {
        public int ExitCode;
        public bool Quit;
        public bool SuppressAdvance;
    }

    /// <summary>
    /// Runs the Funge-98 program as a stream of I/O events.
    /// The program starts with a single IP at (0,0) moving East.
    /// </summary>
    /// <param name="emitStepEvents">
    /// Whether to emit an <see cref="IOEvent.StepEvent"/> after each
    /// completed step, following any I/O events that step produced.
    /// One step is one instruction execution by one instruction
    /// pointer (total over all instruction pointers; a fingerprint
    /// call is one step; <c>k</c> operand executions count in addition
    /// to <c>k</c> itself). What ran is available from
    /// <see cref="FungeContext.LastStep"/> at the step boundary, and a
    /// step that may wait for input is published on
    /// <see cref="FungeContext.WaitingForInput"/> before it runs.
    /// </param>
    /// <param name="cancellationToken">Token to cancel execution. Cancellation yields a normal end event rather than throwing.</param>
    /// <returns>
    /// The I/O event stream, ending with an end event carrying the exit
    /// code (0 unless the program used <c>q</c>) on completion or
    /// cancellation. Exceeding <see cref="FungeContext.MaxSteps"/>
    /// throws <see cref="FungeStepLimitException"/> instead of yielding
    /// an end event.
    /// </returns>
    public async IAsyncEnumerable<IOEvent> RunAsyncEnumerable(bool emitStepEvents = false, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (!Context.TryBeginRun())
            throw new InvalidOperationException(
                "This FungeContext is already running; one context must not be shared by concurrent runs.");
        try
        {
            await foreach (var ioEvent in RunCoreAsyncEnumerable(emitStepEvents, cancellationToken).ConfigureAwait(false))
                yield return ioEvent;
        }
        finally
        {
            Context.EndRun();
        }
    }

    async IAsyncEnumerable<IOEvent> RunCoreAsyncEnumerable(bool emitStepEvents, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // A restored state continues step counting (including against
        // MaxSteps) and starts from its instruction pointers instead
        // of a fresh initial one.
        var pending = _pendingState;
        _pendingState = null;
        _hasRun = true;
        _runActive = true;
        _atStepBoundary = false;
        _boundaryPending = false;
        _inMayWaitStep = false;
        _atInputEvent = false;
        _terminationNotified.Clear();
        _cancelledState = null;
        _cancelledUnavailableReason = null;
        _stepLimitState = null;
        _stepLimitUnavailableReason = null;
        Context.Steps = pending?.Steps ?? 0;
        Context.StartedSteps = pending?.Steps ?? 0;
        Context.LastStep = null;
        Context.WaitingForInput = [];
        Context.WaitingToken = null;
        Context.ExitCode = 0;
        var ips = pending is not null
            ? BuildRestoredInstructionPointers(pending)
            : new LinkedList<InstructionPointer>(
                [new InstructionPointer(_nextIpId++, _stackQuota, _operationBudget)]);
        // Publish the live list for CaptureState and, for step-event
        // runs (or execution-state capture), record the starting cells
        // for the space diff. A restored run diffs against the space
        // the state was restored onto, not the mutated space. A run
        // recording nothing clears any earlier recording, so its space
        // diff stays empty.
        Context.LiveInstructionPointers = ips;
        Context.InitialCells = emitStepEvents || _options.EnableExecutionStateCapture
            ? _pendingInitialCells ?? _space.SnapshotCells()
            : null;
        _pendingInitialCells = null;
        if (!_options.EnableExecutionStateCapture)
        {
            // No tracked diff without capture (display snapshots scan
            // against the recorded initial cells instead), including
            // on a resumed run whose restore seeded the tracked diff.
            _trackedSpaceChanges = null;
        }
        else if (pending is null)
        {
            // Fresh run: the tracked diff starts empty.
            _trackedSpaceChanges = [];
        }
        var state = new FungeState
        {
            ExitCode = pending?.ExitCode ?? 0,
            Quit = pending?.Quit ?? false,
        };

        var cancelledMidInstruction = false;
        try
        {
            while (ips.Count > 0 && !state.Quit)
            {
                var node = ips.First;
                while (node is not null && !state.Quit)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        if (emitStepEvents || _options.EnableExecutionStateCapture)
                            CaptureCancelledBoundary(ips, node, state.Quit, state.ExitCode);
                        node = null;
                        break;
                    }
                    var nextNode = node.Next;
                    var ip = node.Value;

                    state.SuppressAdvance = false;
                    ip.SuppressAdvanceRequested = false;
                    var cancelled = false;
                    // StartInstruction runs synchronous instructions
                    // to completion here and returns an enumerator
                    // for the rest. Manual enumeration of that
                    // enumerator: yield is not allowed inside a
                    // try/catch, and single-instruction loops surface
                    // cancellation as OperationCanceledException, which must
                    // be reported the same way as between-instruction
                    // cancellation (normal End event). The same
                    // applies to a synchronous instruction's loops,
                    // so starting it is guarded the same way; its
                    // step event, when emitted, is yielded here with
                    // the boundary still recorded.
                    InstructionStart start;
                    try
                    {
                        start = StartInstruction(
                            ip, ips, node, state, emitStepEvents, null,
                            cancellationToken);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        cancelled = true;
                        start = default;
                    }
                    if (!cancelled && start.Enumerator is null)
                    {
                        if (start.StepEvent is { } stepEvent)
                            yield return stepEvent;
                        _atStepBoundary = false;
                    }
                    else if (!cancelled)
                    {
                        var enumerator = start.Enumerator!;
                        try
                        {
                            while (true)
                            {
                                IOEvent ev;
                                try
                                {
                                    if (!await enumerator.MoveNextAsync())
                                        break;
                                    ev = enumerator.Current;
                                }
                                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                                {
                                    cancelled = true;
                                    break;
                                }
                                yield return ev;
                            }
                        }
                        finally
                        {
                            await enumerator.DisposeAsync();
                        }
                    }

                    if (cancelled)
                    {
                        cancelledMidInstruction = true;
                        break;
                    }

                    if (ip.IsStopped)
                    {
                        NotifyInstructionPointerTerminated(ip.Id);
                        ip.StackStack.ReleaseQuota();
                        ReleaseSemanticsQuota(ip);
                        ips.Remove(node);
                    }
                    else if (!state.Quit && !state.SuppressAdvance && !ip.SuppressAdvanceRequested)
                    {
                        ip.Position = _space.Advance(ip.Position, ip.Delta);
                    }

                    node = nextNode;
                }
                if (cancellationToken.IsCancellationRequested)
                {
                    // Cancellation after the last IP of a round: the
                    // next IP to execute wraps to the first, already
                    // advanced past its completed step.
                    if (!cancelledMidInstruction
                        && _cancelledState is null
                        && _cancelledUnavailableReason is null
                        && ips.Count > 0
                        && (emitStepEvents || _options.EnableExecutionStateCapture))
                        CaptureCancelledBoundary(ips, ips.First!, state.Quit, state.ExitCode);
                    break;
                }
            }
        }
        finally
        {
            // Cancellation through the enumerator token disposes this
            // iterator without resuming it, so snapshot the last step
            // boundary here, before termination notifications clear
            // per-IP fingerprint state.
            if (cancellationToken.IsCancellationRequested
                && _cancelledState is null && _cancelledUnavailableReason is null
                && _boundaryPending
                && (emitStepEvents || _options.EnableExecutionStateCapture))
                TryCaptureBoundaryState(
                    out _cancelledState, out _cancelledUnavailableReason);
            // Termination notifications and quota releases happen as
            // before, but the list itself is kept (not emptied) so
            // CaptureState can still report the instruction pointers
            // that were alive when the run ended by q, cancellation,
            // or an exception. The next run replaces the list.
            foreach (var remaining in ips)
            {
                NotifyInstructionPointerTerminated(remaining.Id);
                remaining.StackStack.ReleaseQuota();
                ReleaseSemanticsQuota(remaining);
            }
            _runActive = false;
            _atStepBoundary = false;
        }

        Context.ExitCode = state.ExitCode;
        yield return new EndEvent(state.ExitCode);
    }
}
