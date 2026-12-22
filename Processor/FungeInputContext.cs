using Esolang.Processor;
using System.Runtime.CompilerServices;

namespace Esolang.Funge.Processor;

sealed class FungeInputContext(IFungeEventEmitter emitEvent)
    : IFungeCancellableInputContext
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<char> ReadCharAsync() => ReadCharAsync(default);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public async Task<char> ReadCharAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var value = (char)0;
        void SetChar(char c) => value = c;
        await emitEvent.Emit(IOEvent.InputChar(SetChar), cancellationToken);
        return value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> ReadIntAsync() => ReadIntAsync(default);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public async Task<int> ReadIntAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var value = 0;
        void SetInt(int i) => value = i;
        await emitEvent.Emit(IOEvent.InputInt(SetInt), cancellationToken);
        return value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<string?> ReadLineAsync() => ReadLineAsync(default);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public async Task<string?> ReadLineAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var value = (string?)null;
        void SetLine(string? line) => value = line;
        await emitEvent.Emit(IOEvent.InputLine(SetLine), cancellationToken);
        return value;
    }
}
