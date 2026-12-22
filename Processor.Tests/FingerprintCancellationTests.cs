using Esolang.Funge.Fingerprints.Base;
using Esolang.Processor;
using static Esolang.Processor.IOEvent;

namespace Esolang.Funge.Processor.Tests;

/// <summary>
/// Regression tests for fingerprint cancellation: the relay must stop
/// waiting for a handler that emits no I/O events when the execution
/// token is cancelled, cancellation-aware handlers receive the token,
/// and a cancelled instruction is not counted as a completed step.
/// </summary>
public class FingerprintCancellationTests
{
    sealed class TestFingerprint(
        string name,
        IReadOnlyDictionary<char, FingerprintInstructionDefinition> instructions)
        : IFingerprint
    {
        public int Handprint { get; } = FingerprintHandprint.Compute(name);
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition>
            Instructions { get; } = instructions;
    }

    static (FungeContext Context, FungeProcessor Processor) Create(
        string source, IFingerprint fingerprint, CancellationToken cancellationToken,
        bool enableInput = true, bool enableOutput = true)
    {
        var context = new FungeContext(
            Parser.FungeParser.Parse(source, cancellationToken),
            new FungeProcessorOptions
            {
                Fingerprints = [fingerprint],
                CommandLineArguments = [],
                EnvironmentVariables = [],
                EnableInput = enableInput,
                EnableOutput = enableOutput,
            });
        return (context, new FungeProcessor(context));
    }

    static async Task<List<IOEvent>> Collect(
        FungeProcessor processor, CancellationToken cancellationToken,
        bool emitStepEvents = false)
    {
        var events = new List<IOEvent>();
        await foreach (var ev in processor.RunAsyncEnumerable(
            emitStepEvents, cancellationToken))
            events.Add(ev);
        return events;
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CancellableHandlerWaitingWithoutEvents_StopsOnCancellation(
        CancellationToken CancellationToken)
    {
        var started = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var handlerCancelled = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var fingerprint = new TestFingerprint("PEST",
            new Dictionary<char, FingerprintInstructionDefinition>
            {
                ['A'] = new(async (ctx, cancellationToken) =>
                {
                    started.TrySetResult();
                    try
                    {
                        await Task.Delay(
                            Timeout.InfiniteTimeSpan, cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        handlerCancelled.TrySetResult();
                        throw;
                    }
                }),
            });
        var (context, processor) = Create(
            "\"TSEP\"4(A@", fingerprint, CancellationToken);
        using var cancellation = CancellationTokenSource
            .CreateLinkedTokenSource(CancellationToken);
        var run = Collect(processor, cancellation.Token, emitStepEvents: true);
        await started.Task.WaitAsync(CancellationToken);
        cancellation.Cancel();
        var events = await run.WaitAsync(CancellationToken);

        await Assert.That(events[^1]).IsTypeOf<EndEvent>();
        await handlerCancelled.Task.WaitAsync(CancellationToken);
        // The interrupted 'A' step is not counted complete and emits
        // no step event: 8 steps precede it (" T S E P " 4 ().
        await Assert.That(context.Steps).IsEqualTo(8);
        await Assert.That(context.LastStep?.Cell).IsEqualTo('(');
        await Assert.That(events.OfType<StepEvent>().Count()).IsEqualTo(8);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task TokenlessHandlerWaitingWithoutEvents_RelayStopsOnCancellation(
        CancellationToken CancellationToken)
    {
        // An old-shape external handler that never emits an event and
        // never completes: before the relay received the token, this
        // hung the run forever despite cancellation.
        var started = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var fingerprint = new TestFingerprint("PEST",
            new Dictionary<char, FingerprintInstructionDefinition>
            {
                ['A'] = new(async ctx =>
                {
                    started.TrySetResult();
                    await release.Task;
                    // Faulting after abandonment must be observed by
                    // the relay disposal, not surface as an
                    // unobserved task exception.
                    throw new InvalidOperationException("late fault");
                }),
            });
        var (context, processor) = Create(
            "\"TSEP\"4(A.@", fingerprint, CancellationToken);
        using var cancellation = CancellationTokenSource
            .CreateLinkedTokenSource(CancellationToken);
        var run = Collect(processor, cancellation.Token);
        await started.Task.WaitAsync(CancellationToken);
        cancellation.Cancel();
        var events = await run.WaitAsync(CancellationToken);

        await Assert.That(events[^1]).IsTypeOf<EndEvent>();
        await Assert.That(events.OfType<OutputIntEvent>().Count()).IsEqualTo(0);
        await Assert.That(context.Steps).IsEqualTo(8);
        // Let the abandoned handler fault so nothing outlives the test.
        release.TrySetResult();
        await Task.Yield();
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task TokenlessHandler_StillRunsNormally(
        CancellationToken CancellationToken)
    {
        var fingerprint = new TestFingerprint("PEST",
            new Dictionary<char, FingerprintInstructionDefinition>
            {
                ['A'] = new(async ctx =>
                {
                    await Task.Yield();
                    if (ctx is IFungeOutputContext output)
                        await output.WriteStringAsync("hi");
                    ctx.Push(42);
                }),
            });
        var (_, processor) = Create(
            "\"TSEP\"4(A.@", fingerprint, CancellationToken);
        var events = await Collect(processor, CancellationToken);
        var output = string.Concat(events.Select(static ev => ev switch
        {
            OutputStringEvent e => e.Output,
            OutputIntEvent e => e.Output + " ",
            _ => string.Empty,
        }));
        await Assert.That(output).IsEqualTo("hi42 ");
        await Assert.That(events[^1]).IsTypeOf<EndEvent>();
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CancellableHandlerIoWait_StopsOnCancellation(
        CancellationToken CancellationToken)
    {
        var handlerCancelled = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var fingerprint = new TestFingerprint("PEST",
            new Dictionary<char, FingerprintInstructionDefinition>
            {
                ['A'] = new(async (ctx, cancellationToken) =>
                {
                    if (ctx is not IFungeInputContext input)
                        return;
                    try
                    {
                        _ = await input.ReadLineAsync(cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        handlerCancelled.TrySetResult();
                        throw;
                    }
                }),
            });
        var (_, processor) = Create(
            "\"TSEP\"4(A@", fingerprint, CancellationToken);
        using var cancellation = CancellationTokenSource
            .CreateLinkedTokenSource(CancellationToken);
        var enumerator = processor
            .RunAsyncEnumerable(cancellationToken: cancellation.Token)
            .GetAsyncEnumerator(CancellationToken.None);
        try
        {
            // Advance to the input event, then cancel instead of
            // answering it.
            IOEvent? current = null;
            while (await enumerator.MoveNextAsync())
            {
                current = enumerator.Current;
                if (current is InputLineEvent)
                    break;
            }
            await Assert.That(current).IsTypeOf<InputLineEvent>();
            cancellation.Cancel();
            await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
            await Assert.That(enumerator.Current).IsTypeOf<EndEvent>();
            await Assert.That(await enumerator.MoveNextAsync()).IsFalse();
        }
        finally
        {
            await enumerator.DisposeAsync();
        }
        await handlerCancelled.Task.WaitAsync(CancellationToken);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task BuiltInBaseInputWait_StopsOnCancellation(
        CancellationToken CancellationToken)
    {
        var (_, processor) = Create(
            "\"ESAB\"4(2I@", new BaseFingerprint(), CancellationToken);
        using var cancellation = CancellationTokenSource
            .CreateLinkedTokenSource(CancellationToken);
        var enumerator = processor
            .RunAsyncEnumerable(cancellationToken: cancellation.Token)
            .GetAsyncEnumerator(CancellationToken.None);
        try
        {
            IOEvent? current = null;
            while (await enumerator.MoveNextAsync())
            {
                current = enumerator.Current;
                if (current is InputLineEvent)
                    break;
            }
            await Assert.That(current).IsTypeOf<InputLineEvent>();
            cancellation.Cancel();
            await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
            await Assert.That(enumerator.Current).IsTypeOf<EndEvent>();
        }
        finally
        {
            await enumerator.DisposeAsync();
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task IterateOverWaitingHandler_StopsOnCancellation(
        CancellationToken CancellationToken)
    {
        // k over a waiting fingerprint instruction, with and without
        // step events (the two k routing paths).
        foreach (var emitStepEvents in new[] { false, true })
        {
            var started = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var fingerprint = new TestFingerprint("PEST",
                new Dictionary<char, FingerprintInstructionDefinition>
                {
                    ['A'] = new(async (ctx, cancellationToken) =>
                    {
                        started.TrySetResult();
                        await Task.Delay(
                            Timeout.InfiniteTimeSpan, cancellationToken);
                    }),
                });
            var (context, processor) = Create(
                "\"TSEP\"4($$3kA@", fingerprint, CancellationToken);
            using var cancellation = CancellationTokenSource
                .CreateLinkedTokenSource(CancellationToken);
            var run = Collect(processor, cancellation.Token, emitStepEvents);
            await started.Task.WaitAsync(CancellationToken);
            cancellation.Cancel();
            var events = await run.WaitAsync(CancellationToken);
            await Assert.That(events[^1]).IsTypeOf<EndEvent>();
            // Neither k nor its waiting operand completes: the 11
            // steps before k (" T S E P " 4 ( $ $ 3) are counted.
            await Assert.That(context.Steps).IsEqualTo(11);
            await Assert.That(context.LastStep?.Cell).IsEqualTo('3');
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task OutputEmittedBeforeCancellation_IsDelivered(
        CancellationToken CancellationToken)
    {
        // The handler exhausts the budget from inside and then emits
        // output: the already-emitted event reaches the consumer
        // even though the token is cancelled, and the run then ends.
        using var cancellation = CancellationTokenSource
            .CreateLinkedTokenSource(CancellationToken);
        var fingerprint = new TestFingerprint("PEST",
            new Dictionary<char, FingerprintInstructionDefinition>
            {
                ['A'] = new(async ctx =>
                {
                    await cancellation.CancelAsync();
                    if (ctx is IFungeOutputContext output)
                        await output.WriteCharAsync('x');
                }),
            });
        var (_, processor) = Create(
            "\"TSEP\"4(A@", fingerprint, CancellationToken);
        var events = await Collect(processor, cancellation.Token);
        await Assert.That(events.OfType<OutputCharEvent>()
            .Select(static e => e.Output)).IsEquivalentTo(['x']);
        await Assert.That(events[^1]).IsTypeOf<EndEvent>();
    }
    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CancellableIoContexts_AllTokenOverloadsWork(
        CancellationToken CancellationToken)
    {
        // Every token-taking I/O overload on each context shape
        // (input+output, input-only, output-only): the handler uses
        // whichever capabilities the context offers and the consumer
        // answers input events.
        var fingerprint = new TestFingerprint("PEST",
            new Dictionary<char, FingerprintInstructionDefinition>
            {
                ['A'] = new(async (ctx, cancellationToken) =>
                {
                    if (ctx is IFungeInputContext input)
                    {
                        _ = await input.ReadCharAsync(cancellationToken);
                        _ = await input.ReadIntAsync(cancellationToken);
                        _ = await input.ReadLineAsync(cancellationToken);
                    }
                    if (ctx is IFungeOutputContext output)
                    {
                        await output.WriteCharAsync('x', cancellationToken);
                        await output.WriteIntAsync(42, cancellationToken);
                        await output.WriteLineAsync("line", cancellationToken);
                        await output.WriteStringAsync("str", cancellationToken);
                    }
                    ctx.Push(1);
                }),
            });
        foreach (var (enableInput, enableOutput) in
            new[] { (true, true), (true, false), (false, true) })
        {
            var (_, processor) = Create(
                "\"TSEP\"4(A.@", fingerprint, CancellationToken,
                enableInput, enableOutput);
            var output = new System.Text.StringBuilder();
            await foreach (var ev in processor.RunAsyncEnumerable(
                cancellationToken: CancellationToken))
            {
                switch (ev)
                {
                    case InputCharEvent e: e.Write('a'); break;
                    case InputIntEvent e: e.Write(7); break;
                    case InputLineEvent e: e.Write("hello"); break;
                    case OutputCharEvent e: output.Append(e.Output); break;
                    case OutputIntEvent e: output.Append(e.Output).Append(' '); break;
                    case OutputLineEvent e: output.Append(e.Output).Append('\n'); break;
                    case OutputStringEvent e: output.Append(e.Output); break;
                }
            }
            var expected = enableOutput ? "x42 line\nstr1  " : "1  ";
            await Assert.That(output.ToString()).IsEqualTo(expected);
        }
    }
    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CancellationAtOutputEvent_StopsHandlerBeforeNextOutput(
        CancellationToken CancellationToken)
    {
        // Output-limit style: the consumer cancels on the first
        // output event instead of consuming further. The handler is
        // not released to emit its second event, and the
        // instruction does not count as a completed step.
        var fingerprint = new TestFingerprint("PEST",
            new Dictionary<char, FingerprintInstructionDefinition>
            {
                ['A'] = new(async (ctx, cancellationToken) =>
                {
                    if (ctx is not IFungeOutputContext output)
                        return;
                    await output.WriteCharAsync('x', cancellationToken);
                    await output.WriteCharAsync('y', cancellationToken);
                }),
            });
        var (context, processor) = Create(
            "\"TSEP\"4(A@", fingerprint, CancellationToken);
        using var cancellation = CancellationTokenSource
            .CreateLinkedTokenSource(CancellationToken);
        var output = new System.Text.StringBuilder();
        await foreach (var ev in processor.RunAsyncEnumerable(
            cancellationToken: cancellation.Token))
        {
            if (ev is OutputCharEvent outputChar)
            {
                output.Append(outputChar.Output);
                cancellation.Cancel();
            }
        }
        await Assert.That(output.ToString()).IsEqualTo("x");
        await Assert.That(context.Steps).IsEqualTo(8);
        await Assert.That(context.LastStep?.Cell).IsEqualTo('(');
    }
    [Test]
    [Timeout(Constant.Timeout)]
    public async Task SynchronouslyFaultedHandler_EndsInstruction(
        CancellationToken CancellationToken)
    {
        // An async handler that throws before its first await
        // returns an already-faulted task: the instruction ends,
        // execution continues, and the fault is observed.
        var fingerprint = new TestFingerprint("PEST",
            new Dictionary<char, FingerprintInstructionDefinition>
            {
                ['A'] = new(async (ctx, cancellationToken) =>
                {
                    await Task.CompletedTask;
                    throw new InvalidOperationException("sync fault");
                }),
            });
        var (_, processor) = Create(
            "\"TSEP\"4($$A1.@", fingerprint, CancellationToken);
        var events = await Collect(processor, CancellationToken);
        await Assert.That(events.OfType<OutputIntEvent>()
            .Select(static e => e.Output)).IsEquivalentTo([1]);
        await Assert.That(events[^1]).IsTypeOf<EndEvent>();
    }
    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CancellableIoContexts_PreCancelledTokenReturnsCancelledTask(
        CancellationToken CancellationToken)
    {
        // Direct calls on the cancellable capabilities (bypassing
        // the extension pre-check) with an already-cancelled token
        // return cancelled tasks and emit no events.
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var fingerprint = new TestFingerprint("PEST",
            new Dictionary<char, FingerprintInstructionDefinition>
            {
                ['A'] = new(async (ctx, cancellationToken) =>
                {
                    var input = (IFungeCancellableInputContext)ctx;
                    var output = (IFungeCancellableOutputContext)ctx;
                    var rejected = 0;
                    foreach (var wait in new Func<Task>[]
                    {
                        () => input.ReadCharAsync(cancelled.Token),
                        () => input.ReadIntAsync(cancelled.Token),
                        () => input.ReadLineAsync(cancelled.Token),
                        () => output.WriteCharAsync('x', cancelled.Token),
                        () => output.WriteIntAsync(1, cancelled.Token),
                        () => output.WriteLineAsync("x", cancelled.Token),
                        () => output.WriteStringAsync("x", cancelled.Token),
                    })
                    {
                        try
                        {
                            await wait();
                        }
                        catch (OperationCanceledException)
                        {
                            rejected++;
                        }
                    }
                    ctx.Push(rejected);
                }),
            });
        var (_, processor) = Create(
            "\"TSEP\"4(A.@", fingerprint, CancellationToken);
        var events = await Collect(processor, CancellationToken);
        await Assert.That(events.OfType<OutputIntEvent>()
            .Select(static e => e.Output)).IsEquivalentTo([7]);
        await Assert.That(events[^1]).IsTypeOf<EndEvent>();
    }
}
