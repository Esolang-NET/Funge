using Esolang.Processor;

namespace Esolang.Funge.Processor;

/// <summary>
/// Represents an emitter for Funge events.
/// </summary>
interface IFungeEventEmitter
{
    // The token abandons the response wait on cancellation; the
    // emitted event itself is still relayed to the consumer, whose
    // disposal cancels the underlying waiter.
    Task Emit(IOEvent ioEvent, CancellationToken cancellationToken = default);
}
