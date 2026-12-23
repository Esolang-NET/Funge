using Esolang.Processor;

namespace Esolang.Funge.Processor;

/// <summary>
/// Represents the execution context for a Funge program, providing access to the instruction pointer, stack, vector, space, storage offset, and random contexts.
/// </summary>
/// <param name="Function">The fingerprint instruction definition being executed (handler plus descriptor).</param>
/// <param name="Ip">The instruction pointer whose contexts are exposed to the fingerprint instruction. Every capability except space and random is the instruction pointer itself, so the context carries it once instead of one interface reference per capability.</param>
/// <param name="SpaceContext">The funge-space context for reading and writing cells.</param>
/// <param name="RandomContext">The shared random-number context.</param>
abstract partial class FungeFingerprintExecutionContext(
    FingerprintInstructionDefinition Function,
    InstructionPointer Ip,
    IFungeSpaceContext SpaceContext,
    IFungeRandomContext RandomContext
)
{

    public static FungeFingerprintExecutionContext Create(
        FingerprintInstructionDefinition function,
        InstructionPointer ip,
        IFungeSpaceContext spaceContext,
        IFungeRandomContext randomContext,
        bool disabledOutput = false, bool disabledInput = false
    )
        => (disabledOutput, disabledInput) switch
        {
            (false, false) => new FungeIoExecutionContext(function, ip, spaceContext, randomContext),
            (_, false) => new FungeInputExecutionContext(function, ip, spaceContext, randomContext),
            (false, _) => new FungeOutputExecutionContext(function, ip, spaceContext, randomContext),
            _ => new FungeCoreExecutionContext(function, ip, spaceContext, randomContext)
        };

    // The I/O event plumbing is allocated lazily on the first emitted
    // event (or when the enumerator has to wait for one): most
    // fingerprint instructions emit nothing and complete
    // synchronously, and they should not pay for waiter lists and a
    // task completion source. The gate object is likewise created on
    // first use; Emit may run on a handler continuation thread while
    // the consumer thread inspects the waiters, so list creation and
    // appends are serialized through it.
    object? ioGate;
    List<TaskCompletionSource<IOEvent>>? ioEventRequestWaiters;
    List<TaskCompletionSource>? ioEventResponseWaiters;
    // Emits currently registering their waiter, possibly on a
    // handler continuation thread: the completion check below must
    // not conclude "no events" while an emit is in flight.
    int emitsInProgress;

    internal FingerprintInstructionDefinition Definition => Function;

    internal void BeginEmit() => Interlocked.Increment(ref emitsInProgress);

    internal void EndEmit() => Interlocked.Decrement(ref emitsInProgress);

    internal object IoGate
    {
        get
        {
            var gate = Volatile.Read(ref ioGate);
            if (gate is not null)
                return gate;
            var created = new object();
            return Interlocked.CompareExchange(ref ioGate, created, null) ?? created;
        }
    }

    // Whether the handler has emitted events the consumer has not
    // relayed yet. The first request waiter is the initial slot the
    // first Emit completes, so more than one waiter means at least
    // one event is pending.
    internal bool HasPendingEvents
    {
        get
        {
            // No gate yet means Emit has not run: report no pending
            // events without allocating the gate on the synchronous
            // path this check exists for. An emit in flight on a
            // handler continuation thread counts as pending either
            // way, so the completion check cannot miss it.
            // Read the in-flight count before the gate: an emit
            // that finishes between the two reads has published the
            // gate and its waiter by the time the count drops, so
            // one of the two checks always observes it.
            var emitInFlight = Volatile.Read(ref emitsInProgress) > 0;
            var gate = Volatile.Read(ref ioGate);
            if (gate is null)
                return emitInFlight;
            lock (gate)
                return emitInFlight
                    || Volatile.Read(ref emitsInProgress) > 0
                    || ioEventRequestWaiters is { Count: > 1 };
        }
    }

    // Creates the waiter lists if needed and returns them. The
    // caller must hold IoGate: list creation, appends, and index
    // reads are serialized through it.
    (List<TaskCompletionSource<IOEvent>> RequestWaiters,
        List<TaskCompletionSource> ResponseWaiters) EnsureWaiters()
    {
        ioEventRequestWaiters ??=
            [new TaskCompletionSource<IOEvent>(TaskCreationOptions.RunContinuationsAsynchronously)];
        ioEventResponseWaiters ??= [];
        return (ioEventRequestWaiters, ioEventResponseWaiters);
    }

    // Registers one emitted event: appends the next request waiter
    // and this event's response waiter, then returns the request
    // waiter to signal and the response task to hand back. The
    // response waiter is registered before the request is signalled:
    // the consumer wakes on the request and immediately looks the
    // response waiter up by index, so signalling first would race
    // with this registration when an instruction emits several IO
    // events.
    internal (TaskCompletionSource<IOEvent> Request, Task Response) RegisterEmit()
    {
        var source = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        lock (IoGate)
        {
            var (requestWaiters, responseWaiters) = EnsureWaiters();
            var last = requestWaiters[^1];
            requestWaiters.Add(new TaskCompletionSource<IOEvent>(
                TaskCreationOptions.RunContinuationsAsynchronously));
            responseWaiters.Add(source);
            return (last, source.Task);
        }
    }

    // The request/response waiter at an index, read under the gate
    // so a concurrent Emit appending to the lists cannot race the
    // enumerator's index access.
    internal TaskCompletionSource<IOEvent> RequestWaiterAt(int index)
    {
        lock (IoGate)
            return EnsureWaiters().RequestWaiters[index];
    }

    internal TaskCompletionSource ResponseWaiterAt(int index)
    {
        lock (IoGate)
            return EnsureWaiters().ResponseWaiters[index];
    }

    // Cancels any waiters, for enumerator disposal under cancellation.
    internal void CancelWaiters(CancellationToken cancellationToken)
    {
        var gate = Volatile.Read(ref ioGate);
        if (gate is null)
            return;
        TaskCompletionSource<IOEvent>[] requestWaiters;
        TaskCompletionSource[] responseWaiters;
        lock (gate)
        {
            requestWaiters = ioEventRequestWaiters is null
                ? []
                : [.. ioEventRequestWaiters];
            responseWaiters = ioEventResponseWaiters is null
                ? []
                : [.. ioEventResponseWaiters];
        }
        foreach (var waiter in requestWaiters)
            waiter.TrySetCanceled(cancellationToken);
        foreach (var waiter in responseWaiters)
            waiter.TrySetCanceled(cancellationToken);
    }

    public FungeFingerprintExecutionContextAsyncEnumerator GetAsyncEnumerator(CancellationToken cancellationToken = default)
         => new(this, null, cancellationToken);

    // Adopts a handler the processor already started synchronously
    // (the synchronous fast path in FungeProcessor.StartInstruction)
    // when it did not complete without events, so its emitted events
    // and completion are relayed exactly as if the enumerator had
    // started it.
    internal FungeFingerprintExecutionContextAsyncEnumerator GetAsyncEnumerator(
        ValueTask startedHandler, CancellationToken cancellationToken = default)
         => new(this, startedHandler, cancellationToken);
}
