using Esolang.Processor;
using System.Runtime.CompilerServices;

namespace Esolang.Funge.Processor;

sealed class FungeOutputContext(IFungeEventEmitter emitEvent)
    : IFungeCancellableOutputContext
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task WriteCharAsync(char value) => WriteCharAsync(value, default);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task WriteCharAsync(char value, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled(cancellationToken);
        return emitEvent.Emit(IOEvent.OutputChar(value), cancellationToken);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task WriteIntAsync(int value) => WriteIntAsync(value, default);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task WriteIntAsync(int value, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled(cancellationToken);
        return emitEvent.Emit(IOEvent.OutputInt(value), cancellationToken);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task WriteLineAsync(string value) => WriteLineAsync(value, default);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task WriteLineAsync(string value, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled(cancellationToken);
        return emitEvent.Emit(IOEvent.OutputLine(value), cancellationToken);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task WriteStringAsync(string value) =>
        WriteStringAsync(value, default);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task WriteStringAsync(string value, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled(cancellationToken);
        return emitEvent.Emit(IOEvent.OutputString(value), cancellationToken);
    }
}
