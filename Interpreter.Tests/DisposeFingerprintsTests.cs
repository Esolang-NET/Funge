namespace Esolang.Funge.Interpreter.Tests;

public class DisposeFingerprintsTests
{
    sealed class AsyncOnlyFingerprint : IFingerprint, IAsyncDisposable
    {
        public bool Disposed { get; private set; }
        public int Handprint => 0;
        public IReadOnlyDictionary<char, Func<IFungeExecutionContext, ValueTask>> Instructions =>
            new Dictionary<char, Func<IFungeExecutionContext, ValueTask>>();
        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    sealed class SyncFingerprint : IFingerprint, IDisposable
    {
        public bool Disposed { get; private set; }
        public int Handprint => 0;
        public IReadOnlyDictionary<char, Func<IFungeExecutionContext, ValueTask>> Instructions =>
            new Dictionary<char, Func<IFungeExecutionContext, ValueTask>>();
        public void Dispose() => Disposed = true;
    }

    [Test]
    public async Task DisposeFingerprintsAsync_DisposesBothShapes()
    {
        var asyncOnly = new AsyncOnlyFingerprint();
        var sync = new SyncFingerprint();
        await FungeInterpreterExtensions.DisposeFingerprintsAsync([asyncOnly, sync]);
        await Assert.That(asyncOnly.Disposed).IsTrue();
        await Assert.That(sync.Disposed).IsTrue();
        await FungeInterpreterExtensions.DisposeFingerprintsAsync(null);
    }
}
