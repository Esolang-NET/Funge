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
        Context.Steps = 0;
        Context.StartedSteps = 0;
        Context.LastStep = null;
        Context.WaitingForInput = [];
        Context.WaitingToken = null;
        Context.ExitCode = 0;
        var ips = new LinkedList<InstructionPointer>();
        ips.AddFirst(new InstructionPointer(_nextIpId++, _stackQuota, _operationBudget));
        // Publish the live list for CaptureState and, for step-event
        // runs, record the starting cells for its space diff. A run
        // without step events records nothing and clears any earlier
        // recording, so its space diff stays empty.
        Context.LiveInstructionPointers = ips;
        Context.InitialCells = emitStepEvents ? _space.SnapshotCells() : null;
        var state = new FungeState();

        try
        {
            while (ips.Count > 0 && !state.Quit && !cancellationToken.IsCancellationRequested)
            {
                var node = ips.First;
                while (node is not null && !state.Quit && !cancellationToken.IsCancellationRequested)
                {
                    var nextNode = node.Next;
                    var ip = node.Value;

                    state.SuppressAdvance = false;
                    ip.SuppressAdvanceRequested = false;
                    var cancelled = false;
                    // Manual enumeration: yield is not allowed inside a
                    // try/catch, and single-instruction loops surface
                    // cancellation as OperationCanceledException, which must
                    // be reported the same way as between-instruction
                    // cancellation (normal End event).
                    var enumerator = ExecuteInstructionAsync(ip, ips, node, state, emitStepEvents, cancellationToken: cancellationToken)
                        .GetAsyncEnumerator(CancellationToken.None); // token already passed to ExecuteInstructionAsync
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

                    if (cancelled)
                        break;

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
            }
        }
        finally
        {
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
        }

        Context.ExitCode = state.ExitCode;
        yield return new EndEvent(state.ExitCode);
    }
}
