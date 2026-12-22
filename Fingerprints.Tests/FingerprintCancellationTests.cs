namespace Esolang.Funge.Fingerprints;

/// <summary>
/// Verifies the cancellation-aware handler shape: definition
/// adapters/equality, builder overloads, and the token-taking I/O
/// extension methods (cancellable-context dispatch and the race
/// fallback for plain third-party contexts).
/// </summary>
public class FingerprintCancellationTests
{
    sealed class StubContext : IFungeExecutionContext
    {
        public List<int> Stack { get; } = [];
        public bool Reflected { get; private set; }
        public void Push(int value) => Stack.Add(value);
        public int Pop() => Stack.Count == 0 ? 0 : Stack[^1];
        public int Peek() => Stack.Count == 0 ? 0 : Stack[^1];
        public void Reflect() => Reflected = true;
    }

    [Test]
    public async Task CancellableDefinition_HandlerAdapterPassesNone()
    {
        CancellationToken seen = new(canceled: true);
        Func<IFungeExecutionContext, CancellationToken, ValueTask> handler =
            (ctx, cancellationToken) =>
            {
                seen = cancellationToken;
                ctx.Push(7);
                return default;
            };
        var definition = new FingerprintInstructionDefinition(handler);
        await Assert.That((object)definition.CancellableHandler).IsSameReferenceAs(handler);
        // The token-less adapter is materialized once, not per access.
        await Assert.That((object)definition.Handler).IsSameReferenceAs(definition.Handler);

        var ctx = new StubContext();
        await definition.Handler(ctx);
        await Assert.That(seen).IsEqualTo(CancellationToken.None);
        await Assert.That(ctx.Stack).IsEquivalentTo([7]);

        await definition.InvokeAsync(ctx);
        await Assert.That(seen).IsEqualTo(CancellationToken.None);

        using var cts = new CancellationTokenSource();
        await definition.InvokeAsync(ctx, cts.Token);
        await Assert.That(seen).IsEqualTo(cts.Token);
        await definition.CancellableHandler(ctx, cts.Token);
        await Assert.That(seen).IsEqualTo(cts.Token);
    }

    [Test]
    public async Task TokenlessDefinition_CancellableAdapterIgnoresToken()
    {
        Func<IFungeExecutionContext, ValueTask> handler =
            ctx => { ctx.Push(3); return default; };
        var definition = new FingerprintInstructionDefinition(handler);
        await Assert.That((object)definition.Handler).IsSameReferenceAs(handler);
        await Assert.That((object)definition.CancellableHandler)
            .IsSameReferenceAs(definition.CancellableHandler);

        var ctx = new StubContext();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        // A token-less handler cannot observe the token; invoking it
        // with a cancelled token still runs it, as before.
        await definition.InvokeAsync(ctx, cts.Token);
        await definition.CancellableHandler(ctx, cts.Token);
        await definition.InvokeAsync(ctx);
        await Assert.That(ctx.Stack).IsEquivalentTo([3, 3, 3]);
    }

    [Test]
    public async Task DefaultDefinition_CancellableShapeReflects()
    {
        var definition = default(FingerprintInstructionDefinition);
        var ctx = new StubContext();
        await definition.CancellableHandler(ctx, CancellationToken.None);
        await Assert.That(ctx.Reflected).IsTrue();
        var ctx2 = new StubContext();
        await definition.InvokeAsync(ctx2, CancellationToken.None);
        await Assert.That(ctx2.Reflected).IsTrue();
    }

    [Test]
    public async Task DefinitionEquality_KeysOnOriginalDelegate()
    {
        static ValueTask Tokenless(IFungeExecutionContext ctx) => default;
        static ValueTask Cancellable(
            IFungeExecutionContext ctx, CancellationToken cancellationToken) =>
            default;
        var descriptor = new FingerprintInstructionDescriptor(
            [FingerprintOperand.Cell], FingerprintEffects.Output);

        var cancellable = new FingerprintInstructionDefinition(
            Cancellable, descriptor);
        var cancellableSame = new FingerprintInstructionDefinition(
            Cancellable, descriptor);
        await Assert.That(cancellable == cancellableSame).IsTrue();
        await Assert.That(cancellable != cancellableSame).IsFalse();
        await Assert.That(cancellable.Equals((object)cancellableSame)).IsTrue();
        await Assert.That(cancellable.GetHashCode())
            .IsEqualTo(cancellableSame.GetHashCode());
        // The adapters differ per definition; equality must not key
        // on them, and a token-less definition never equals a
        // cancellation-aware one.
        await Assert.That((object)cancellable.Handler)
            .IsNotSameReferenceAs(cancellableSame.Handler);
        var tokenless = new FingerprintInstructionDefinition(
            Tokenless, descriptor);
        await Assert.That(cancellable == tokenless).IsFalse();
        await Assert.That(tokenless == new FingerprintInstructionDefinition(
            Tokenless, descriptor)).IsTrue();
        await Assert.That(cancellable == new FingerprintInstructionDefinition(
            Cancellable)).IsFalse();

        FingerprintInstructionDefinition implicitCancellable =
            (Func<IFungeExecutionContext, CancellationToken, ValueTask>)Cancellable;
        await Assert.That(implicitCancellable.Descriptor.IsUnknown).IsTrue();
        await Assert.That(implicitCancellable == new FingerprintInstructionDefinition(
            Cancellable)).IsTrue();

        await Assert.That(() => new FingerprintInstructionDefinition(
                (Func<IFungeExecutionContext, CancellationToken, ValueTask>)null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Builder_CancellableOverloads()
    {
        var descriptor = new FingerprintInstructionDescriptor(
            [], FingerprintEffects.None);
        CancellationToken seen = new(canceled: true);
        var instructions = new FingerprintBuilder()
            .Add('A', descriptor, (ctx, cancellationToken) =>
            {
                seen = cancellationToken;
                ctx.Push(1);
                return default;
            })
            .Add('B', descriptor,
                (Action<IFungeExecutionContext, CancellationToken>)(
                    (ctx, cancellationToken) =>
                    {
                        seen = cancellationToken;
                        ctx.Push(2);
                    }))
            .Add('C', (ctx, cancellationToken) =>
            {
                seen = cancellationToken;
                ctx.Push(3);
                return default;
            })
            .Add('D',
                (Action<IFungeExecutionContext, CancellationToken>)(
                    (ctx, cancellationToken) =>
                    {
                        seen = cancellationToken;
                        ctx.Push(4);
                    }))
            .BuildInstructions();
        await Assert.That(instructions['A'].Descriptor)
            .IsSameReferenceAs(descriptor);
        await Assert.That(instructions['B'].Descriptor)
            .IsSameReferenceAs(descriptor);
        await Assert.That(instructions['C'].Descriptor.IsUnknown).IsTrue();
        await Assert.That(instructions['D'].Descriptor.IsUnknown).IsTrue();

        var ctx = new StubContext();
        using var cts = new CancellationTokenSource();
        foreach (var letter in "ABCD")
        {
            seen = CancellationToken.None;
            await instructions[letter].InvokeAsync(ctx, cts.Token);
            await Assert.That(seen).IsEqualTo(cts.Token);
        }
        await Assert.That(ctx.Stack).IsEquivalentTo([1, 2, 3, 4]);

        await Assert.That(() => new FingerprintBuilder().Add(
                'A', descriptor,
                (Func<IFungeExecutionContext, CancellationToken, ValueTask>)null!))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new FingerprintBuilder().Add(
                'A', null!,
                (Func<IFungeExecutionContext, CancellationToken, ValueTask>)(
                    static (ctx, cancellationToken) => default)))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new FingerprintBuilder().Add(
                'A', descriptor,
                (Action<IFungeExecutionContext, CancellationToken>)null!))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new FingerprintBuilder().Add(
                'A',
                (Func<IFungeExecutionContext, CancellationToken, ValueTask>)null!))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new FingerprintBuilder().Add(
                'A', (Action<IFungeExecutionContext, CancellationToken>)null!))
            .Throws<ArgumentNullException>();
        var nullInstruction = await Assert.ThrowsAsync<ArgumentNullException>(
            async () =>
            {
                new FingerprintBuilder().Add(
                    'A',
                    (Func<IFungeExecutionContext, CancellationToken, ValueTask>)null!);
                await Task.CompletedTask;
            });
        await Assert.That(nullInstruction!.ParamName).IsEqualTo("instruction");
    }

    sealed class PlainInputContext : IFungeInputContext
    {
        public int Calls { get; private set; }
        public Task<char> CharTask { get; set; } = Task.FromResult('x');
        public Task<int> IntTask { get; set; } = Task.FromResult(42);
        public Task<string?> LineTask { get; set; } = Task.FromResult<string?>("line");
        public Task<char> ReadCharAsync() { Calls++; return CharTask; }
        public Task<int> ReadIntAsync() { Calls++; return IntTask; }
        public Task<string?> ReadLineAsync() { Calls++; return LineTask; }
    }

    sealed class PlainOutputContext : IFungeOutputContext
    {
        public int Calls { get; private set; }
        public Task WriteTask { get; set; } = Task.CompletedTask;
        public Task WriteStringAsync(string value) { Calls++; return WriteTask; }
        public Task WriteLineAsync(string value) { Calls++; return WriteTask; }
        public Task WriteCharAsync(char value) { Calls++; return WriteTask; }
        public Task WriteIntAsync(int value) { Calls++; return WriteTask; }
    }

    sealed class CancellableInputContext : IFungeCancellableInputContext
    {
        public CancellationToken Seen { get; private set; }
        public Task<char> ReadCharAsync() => Task.FromResult('p');
        public Task<int> ReadIntAsync() => Task.FromResult(1);
        public Task<string?> ReadLineAsync() => Task.FromResult<string?>("plain");
        public Task<char> ReadCharAsync(CancellationToken cancellationToken)
        {
            Seen = cancellationToken;
            return Task.FromResult('c');
        }
        public Task<int> ReadIntAsync(CancellationToken cancellationToken)
        {
            Seen = cancellationToken;
            return Task.FromResult(2);
        }
        public Task<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            Seen = cancellationToken;
            return Task.FromResult<string?>("cancellable");
        }
    }

    sealed class CancellableOutputContext : IFungeCancellableOutputContext
    {
        public CancellationToken Seen { get; private set; }
        public List<string> Written { get; } = [];
        public Task WriteStringAsync(string value) => Task.CompletedTask;
        public Task WriteLineAsync(string value) => Task.CompletedTask;
        public Task WriteCharAsync(char value) => Task.CompletedTask;
        public Task WriteIntAsync(int value) => Task.CompletedTask;
        public Task WriteStringAsync(string value, CancellationToken cancellationToken)
        {
            Seen = cancellationToken;
            Written.Add(value);
            return Task.CompletedTask;
        }
        public Task WriteLineAsync(string value, CancellationToken cancellationToken)
        {
            Seen = cancellationToken;
            Written.Add(value + "\n");
            return Task.CompletedTask;
        }
        public Task WriteCharAsync(char value, CancellationToken cancellationToken)
        {
            Seen = cancellationToken;
            Written.Add(value.ToString());
            return Task.CompletedTask;
        }
        public Task WriteIntAsync(int value, CancellationToken cancellationToken)
        {
            Seen = cancellationToken;
            Written.Add(value.ToString());
            return Task.CompletedTask;
        }
    }

    [Test]
    public async Task IoExtensions_DispatchToCancellableContext()
    {
        using var cts = new CancellationTokenSource();
        var cancellableInput = new CancellableInputContext();
        IFungeInputContext input = cancellableInput;
        await Assert.That(await input.ReadCharAsync(cts.Token)).IsEqualTo('c');
        await Assert.That(cancellableInput.Seen).IsEqualTo(cts.Token);
        await Assert.That(await input.ReadIntAsync(cts.Token)).IsEqualTo(2);
        await Assert.That(await input.ReadLineAsync(cts.Token))
            .IsEqualTo("cancellable");

        var cancellableOutput = new CancellableOutputContext();
        IFungeOutputContext output = cancellableOutput;
        await output.WriteStringAsync("a", cts.Token);
        await output.WriteLineAsync("b", cts.Token);
        await output.WriteCharAsync('c', cts.Token);
        await output.WriteIntAsync(4, cts.Token);
        await Assert.That(cancellableOutput.Seen).IsEqualTo(cts.Token);
        await Assert.That(cancellableOutput.Written).IsEquivalentTo(["a", "b\n", "c", "4"]);
    }

    [Test]
    public async Task IoExtensions_PlainContextCompletes()
    {
        using var cts = new CancellationTokenSource();
        var input = new PlainInputContext();
        await Assert.That(await input.ReadCharAsync(cts.Token)).IsEqualTo('x');
        await Assert.That(await input.ReadIntAsync(cts.Token)).IsEqualTo(42);
        await Assert.That(await input.ReadLineAsync(cts.Token)).IsEqualTo("line");
        // A token that cannot be cancelled takes the direct path.
        await Assert.That(await input.ReadLineAsync(CancellationToken.None))
            .IsEqualTo("line");

        var output = new PlainOutputContext();
        await output.WriteStringAsync("a", cts.Token);
        await output.WriteLineAsync("b", cts.Token);
        await output.WriteCharAsync('c', cts.Token);
        await output.WriteIntAsync(4, CancellationToken.None);
        await Assert.That(output.Calls).IsEqualTo(4);
    }

    [Test]
    public async Task IoExtensions_PlainContextWaitStopsOnCancellation()
    {
        var pending = new TaskCompletionSource<string?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var input = new PlainInputContext { LineTask = pending.Task };
        using var cts = new CancellationTokenSource();
        var wait = input.ReadLineAsync(cts.Token);
        cts.Cancel();
        await Assert.That(async () => await wait)
            .Throws<OperationCanceledException>();
        // The abandoned wait faulting later is observed, not
        // surfaced as an unobserved exception.
        pending.SetException(new InvalidOperationException("late fault"));
        await Task.Yield();

        var writePending = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var output = new PlainOutputContext { WriteTask = writePending.Task };
        using var cts2 = new CancellationTokenSource();
        var writeWait = output.WriteStringAsync("a", cts2.Token);
        cts2.Cancel();
        await Assert.That(async () => await writeWait)
            .Throws<OperationCanceledException>();
        writePending.SetResult();
    }

    [Test]
    public async Task IoExtensions_PlainContextFaultPropagates()
    {
        var input = new PlainInputContext
        {
            LineTask = Task.FromException<string?>(
                new InvalidOperationException("boom")),
        };
        using var cts = new CancellationTokenSource();
        await Assert.That(async () => await input.ReadLineAsync(cts.Token))
            .Throws<InvalidOperationException>()
            .WithMessage("boom");
    }

    [Test]
    public async Task IoExtensions_PlainContextAsyncCompletionAndFault()
    {
        // Pending waits that complete (or fault) before the token
        // is cancelled take the WhenAny path, not the completed-task
        // fast path.
        var line = new TaskCompletionSource<string?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var input = new PlainInputContext { LineTask = line.Task };
        using var cts = new CancellationTokenSource();
        var wait = input.ReadLineAsync(cts.Token);
        line.SetResult("async line");
        await Assert.That(await wait).IsEqualTo("async line");

        var fault = new TaskCompletionSource<string?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        input.LineTask = fault.Task;
        var faultWait = input.ReadLineAsync(cts.Token);
        fault.SetException(new InvalidOperationException("async boom"));
        await Assert.That(async () => await faultWait)
            .Throws<InvalidOperationException>()
            .WithMessage("async boom");

        var write = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var output = new PlainOutputContext { WriteTask = write.Task };
        var writeWait = output.WriteStringAsync("a", cts.Token);
        write.SetResult();
        await writeWait;
    }

    [Test]
    public async Task IoExtensions_AlreadyCancelledReturnsCancelledTask()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var input = new PlainInputContext();
        var output = new PlainOutputContext();
        // A cancelled task, not a synchronous throw, and no event
        // is emitted to the underlying context.
        await Assert.That(async () => await input.ReadCharAsync(cts.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(async () => await input.ReadIntAsync(cts.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(async () => await input.ReadLineAsync(cts.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(async () => await output.WriteStringAsync("a", cts.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(async () => await output.WriteLineAsync("a", cts.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(async () => await output.WriteCharAsync('a', cts.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(async () => await output.WriteIntAsync(1, cts.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(input.Calls).IsEqualTo(0);
        await Assert.That(output.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task IoExtensions_NullContextThrows()
    {
        IFungeInputContext? input = null;
        IFungeOutputContext? output = null;
        await Assert.That(() => input!.ReadCharAsync(CancellationToken.None))
            .Throws<ArgumentNullException>();
        await Assert.That(() => input!.ReadIntAsync(CancellationToken.None))
            .Throws<ArgumentNullException>();
        await Assert.That(() => input!.ReadLineAsync(CancellationToken.None))
            .Throws<ArgumentNullException>();
        await Assert.That(() => output!.WriteStringAsync("a", CancellationToken.None))
            .Throws<ArgumentNullException>();
        await Assert.That(() => output!.WriteLineAsync("a", CancellationToken.None))
            .Throws<ArgumentNullException>();
        await Assert.That(() => output!.WriteCharAsync('a', CancellationToken.None))
            .Throws<ArgumentNullException>();
        await Assert.That(() => output!.WriteIntAsync(1, CancellationToken.None))
            .Throws<ArgumentNullException>();
    }
}
