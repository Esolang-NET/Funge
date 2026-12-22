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
        var (request, response) = RegisterEmit();
        request.TrySetResult(ioEvent);
        return response;
    }
}
