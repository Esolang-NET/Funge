using Esolang.Processor;

namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext
    : IFungeEventEmitter
{
    Task IFungeEventEmitter.Emit(IOEvent ioEvent)
    {
        TaskCompletionSource<IOEvent> last;
        lock (ioEventRequestWaiters)
        {
            last = ioEventRequestWaiters[^1];
            ioEventRequestWaiters.Add(new());
        }
        // Register the response waiter before signalling the request:
        // the consumer wakes on the request and immediately looks the
        // response waiter up by index, so signalling first races with
        // this registration when an instruction emits several IO events.
        TaskCompletionSource source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ioEventResponseWaiters.Add(source);
        last.TrySetResult(ioEvent);
        return source.Task;
    }
}
