using Esolang.Processor;

namespace Esolang.Funge.Processor;

abstract partial class FungeFingerprintExecutionContext
    : IFungeEventEmitter
{
    Task IFungeEventEmitter.Emit(
        IOEvent ioEvent, CancellationToken cancellationToken)
    {
        BeginEmit();
        try
        {
            return EmitCore(ioEvent, cancellationToken);
        }
        finally
        {
            EndEmit();
        }
    }

    Task EmitCore(IOEvent ioEvent, CancellationToken cancellationToken)
    {
        var (request, response) = RegisterEmit();
        request.TrySetResult(ioEvent);
        return cancellationToken.CanBeCanceled
            ? response.WaitAsync(cancellationToken)
            : response;
    }
}
