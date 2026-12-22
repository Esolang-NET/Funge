using Esolang.Processor;

namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext
    : IFungeEventEmitter
{
    Task IFungeEventEmitter.Emit(IOEvent ioEvent)
    {
        BeginEmit();
        try
        {
            return EmitCore(ioEvent);
        }
        finally
        {
            EndEmit();
        }
    }

    Task EmitCore(IOEvent ioEvent)
    {
        var (requestWaiters, responseWaiters) = EnsureWaiters();
        TaskCompletionSource<IOEvent> last;
        // Register the response waiter before signalling the request:
        // the consumer wakes on the request and immediately looks the
        // response waiter up by index, so signalling first races with
        // this registration when an instruction emits several IO events.
        TaskCompletionSource source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (IoGate)
        {
            last = requestWaiters[^1];
            requestWaiters.Add(new());
            responseWaiters.Add(source);
        }
        last.TrySetResult(ioEvent);
        return source.Task;
    }
}
