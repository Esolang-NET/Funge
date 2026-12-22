using Esolang.Processor;

namespace Esolang.Funge.Processor;

/// <summary>
/// Implements the async enumerator returned by the fingerprint
/// execution context's GetAsyncEnumerator methods.
/// </summary>
/// <param name="context">The execution context the handler runs against; it owns the I/O event waiters, allocated lazily on the first emitted event.</param>
/// <param name="startedHandler">A handler the processor already started synchronously, to adopt instead of invoking it here; null to invoke the handler on the first <see cref="MoveNextAsync"/>.</param>
/// <param name="cancellationToken">Token that cancels the enumeration.</param>
class FungeFingerprintExecutionContextAsyncEnumerator(
    FungeFingerprintExecutionContext context,
    ValueTask? startedHandler,
    CancellationToken cancellationToken) : IDisposable
{
    /// <summary>
    /// The state of the async enumerator.
    /// </summary>
    State state = default;

    /// <summary>
    /// The current index in the list of IO event request waiters.
    /// </summary>
    int i = 0;

    /// <summary>
    /// The cancellation token used to cancel the enumeration.
    /// </summary>
    CancellationTokenRegistration? cancellationTokenRegistration;

    /// <summary>
    /// The cancellation token used to cancel the enumeration.
    /// </summary>
    IOEvent current = default!;

    /// <summary>
    /// The task representing the execution of the fingerprint function.
    /// </summary>
    Task functionTask = default!;

    /// <summary>
    /// The task representing the cancellation of the enumeration.
    /// </summary>
    Task cancelTask = default!;

    /// <summary>
    /// The task completion source for the current IO event request.
    /// </summary>
    TaskCompletionSource<IOEvent> request = default!;

    /// <summary>
    /// The task completion source for the current IO event response.
    /// </summary>
    TaskCompletionSource response = default!;

    /// <summary>
    /// Gets the element in the collection at the current position of the enumerator.
    /// </summary>
    /// <returns>The element in the collection at the current position of the enumerator.</returns>
    public IOEvent Current => current;

    /// <summary>
    /// The state of the async enumerator.
    /// </summary>
    enum State : int
    {
        /// <summary>
        /// The initial state of the async enumerator.
        /// </summary>
        Initial = default,

        /// <summary>
        /// The async enumerator is waiting for an IO event.
        /// </summary>
        WaitingForEvent = 1,

        /// <summary>
        /// The async enumerator has finished enumeration.
        /// </summary>
        Finished = -1,
    }

    /// <summary>
    /// Advances the enumerator asynchronously to the next element of the collection.
    /// </summary>
    /// <returns>A <see cref="ValueTask{TResult}"/> that will complete with a result of true if the enumerator was successfully advanced to the next element, or false if the enumerator has passed the end of the collection.</returns>
    public async ValueTask<bool> MoveNextAsync()
    {
        switch (state)
        {
            default:
                // finished
                return false;
            case State.Initial:
                // initial
                if (startedHandler is null
                    && cancellationToken.IsCancellationRequested)
                {
                    // Never start a handler for an enumeration that
                    // is already cancelled. A handler the processor
                    // already started is adopted below instead, so
                    // an event it emitted before cancellation is
                    // still relayed.
                    state = State.Finished;
                    return false;
                }
                var task = startedHandler
                    ?? context.Definition.InvokeAsync(context, cancellationToken);

                if (task.IsCompleted && !context.HasPendingEvents)
                {
                    state = State.Finished;
                    return false;
                }

                (cancelTask, cancellationTokenRegistration) = AsTaskWithRegistration(cancellationToken);
                functionTask = task.AsTask();

                request = context.RequestWaiterAt(i++);

                await Task.WhenAny(functionTask, request.Task, cancelTask);

                // An event the handler already emitted is relayed
                // even when cancellation landed first, so output
                // produced before the token was cancelled is not
                // dropped; cancellation is observed at the next
                // advance, which does not release the handler.
                if (request.Task.IsCompletedSuccessfully)
                {
                    response = context.ResponseWaiterAt(i - 1);
                    current = await request.Task;
                    state = State.WaitingForEvent;
                    return true;
                }

                state = State.Finished;
                return false;
            case State.WaitingForEvent:
                if (cancellationToken.IsCancellationRequested)
                {
                    state = State.Finished;
                    return false;
                }
                // waiting for next event
                response.TrySetResult();

                request = context.RequestWaiterAt(i++);

                await Task.WhenAny(functionTask, request.Task, cancelTask);

                if (request.Task.IsCompletedSuccessfully)
                {
                    response = context.ResponseWaiterAt(i - 1);
                    current = await request.Task;
                    state = State.WaitingForEvent;
                    return true;
                }

                state = State.Finished;
                return false;
        }
    }

    public void Dispose()
    {
        cancellationTokenRegistration?.Dispose();
        cancellationTokenRegistration = null;
        if (cancellationToken.IsCancellationRequested)
            context.CancelWaiters(cancellationToken);
        // A handler abandoned while still running (it ignored
        // cancellation) cannot be stopped, but its eventual fault
        // is observed here so it cannot surface as an unobserved
        // task exception.
        if (functionTask is { IsCompletedSuccessfully: false })
            _ = functionTask.ContinueWith(
                static t => _ = t.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted
                    | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    static (Task, CancellationTokenRegistration) AsTaskWithRegistration(CancellationToken cancellationToken)
    {
        TaskCompletionSource tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var registration = cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken), useSynchronizationContext: false);
        return (tcs.Task, registration);
    }

    public override string ToString() => nameof(FungeFingerprintExecutionContextAsyncEnumerator) + $"{{State={state}, i={i}}}";
}
