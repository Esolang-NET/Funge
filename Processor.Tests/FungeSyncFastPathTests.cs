using static Esolang.Processor.IOEvent;

namespace Esolang.Funge.Processor.Tests;

/// <summary>
/// Tests pinning the step-boundary semantics of the synchronous
/// execution path and the merged async iterator: k operand routing
/// (string mode, unloaded semantics, negative counts, nested k),
/// capture availability at input events, and disposal cleanup.
/// The same programs run with and without step events where the
/// routing differs between the two modes.
/// </summary>
public class FungeSyncFastPathTests
{
    sealed class CollectResult
    {
        public string Output { get; set; } = string.Empty;
        public List<int> CompletedCells { get; } = [];
    }

    static async Task<CollectResult> Collect(
        string source,
        bool emitStepEvents,
        FungeProcessorOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var context = new FungeContext(
            Parser.FungeParser.Parse(source, cancellationToken), options);
        var processor = new FungeProcessor(context);
        var result = new CollectResult();
        var output = new System.Text.StringBuilder();
        await foreach (var ev in processor.RunAsyncEnumerable(
            emitStepEvents, cancellationToken))
        {
            switch (ev)
            {
                case OutputCharEvent outputChar:
                    output.Append(outputChar.Output);
                    break;
                case OutputIntEvent outputInt:
                    output.Append(outputInt.Output);
                    break;
                case OutputStringEvent outputString:
                    output.Append(outputString.Output);
                    break;
                case OutputLineEvent outputLine:
                    output.Append(outputLine.Output).Append('\n');
                    break;
                case StepEvent:
                    result.CompletedCells.Add(context.LastStep!.Value.Cell);
                    break;
            }
        }
        result.Output = output.ToString();
        result.CompletedCells.Add(-(int)context.Steps);
        return result;
    }

    static async Task AssertBothModes(
        string source, string expectedOutput, long expectedSteps,
        CancellationToken cancellationToken)
    {
        foreach (var emitStepEvents in new[] { false, true })
        {
            var result = await Collect(
                source, emitStepEvents, cancellationToken: cancellationToken);
            await Assert.That(result.Output).IsEqualTo(expectedOutput);
            await Assert.That(result.CompletedCells[^1])
                .IsEqualTo(-(int)expectedSteps);
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task IterateStringModeOperand_TogglesEachIteration(
        CancellationToken CancellationToken)
        // 3 k " . @: the operand toggles string mode on, off, on;
        // the '"' cell after k then closes it, so '.' outputs the
        // empty-stack 0. Routing must not predict the operand from
        // the first iteration's string mode alone.
        => await AssertBothModes("3k\".@", "0 ", 8, CancellationToken);

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task IterateUnloadedFingerprintOperand_ReflectsEachIteration(
        CancellationToken CancellationToken)
        // 3 k A @: unloaded A reflects on every iteration, flipping
        // the delta west/east/west, so after k the IP walks west
        // over '3' and wraps to '@'.
        => await AssertBothModes("3kA@", string.Empty, 7, CancellationToken);

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task IterateNegativeCount_RunsNoOperand(
        CancellationToken CancellationToken)
        // 0 1 - k 1 . @: k with count -1 executes no operand and
        // leaves the position, so '1' then runs normally.
        => await AssertBothModes("01-k1.@", "1 ", 7, CancellationToken);

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task NestedIterate_OperandStepsCompleteBeforeEnclosingK(
        CancellationToken CancellationToken)
    {
        // 2 2 k k 1 . @: the outer k's operand is the inner k,
        // whose own operand search finds the same k cell again, so
        // counts are popped until a zero-count k skips the IP past
        // its operand. Without step events the inner k runs
        // synchronously inside the outer k's async relay; with step
        // events both relay. Completed-step order, including the
        // position changes from zero-count skips, must be identical
        // either way.
        var withSteps = await Collect(
            "22kk1.@", emitStepEvents: true,
            cancellationToken: CancellationToken);
        await Assert.That(withSteps.Output).IsEqualTo("1 ");
        await Assert.That(new string(
            [.. withSteps.CompletedCells[..^1].Select(static c => (char)c)]))
            .IsEqualTo("22kkkkkk1.@");
        await AssertBothModes("22kk1.@", "1 ", 11, CancellationToken);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAtIterateOperandInput_Declines(
        CancellationToken CancellationToken)
    {
        // 2 k ~ @ with capture enabled: the input event is inside
        // nested k iteration, so no pre-wait snapshot is resumable
        // there even though it is the run's first input event.
        var options = new FungeProcessorOptions
        {
            EnableExecutionStateCapture = true,
            CommandLineArguments = [],
            EnvironmentVariables = [],
        };
        var context = new FungeContext(
            Parser.FungeParser.Parse("2k~@", CancellationToken), options);
        var processor = new FungeProcessor(context);
        var captured = true;
        string? reason = null;
        var firstInput = true;
        await foreach (var ev in processor.RunAsyncEnumerable(
            emitStepEvents: true, cancellationToken: CancellationToken))
        {
            if (ev is InputCharEvent inputChar)
            {
                // Only the first input event is inside k; the '~'
                // cell itself runs again at the top level after k.
                if (firstInput)
                {
                    captured = processor.TryCaptureExecutionState(
                        out _, out reason);
                    firstInput = false;
                }
                inputChar.Write('x');
            }
        }
        await Assert.That(captured).IsFalse();
        await Assert.That(reason).IsNotNull();
    }

    sealed class OutputThenInputFingerprint : IFingerprint
    {
        public int Handprint => FingerprintHandprint.Compute("TEST");
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition>
            Instructions { get; } =
            new Dictionary<char, FingerprintInstructionDefinition>
            {
                ['A'] = new(
                    async ctx =>
                    {
                        if (ctx is IFungeOutputContext output)
                            await output.WriteCharAsync('!');
                        if (ctx is IFungeInputContext input)
                            ctx.Push(await input.ReadCharAsync());
                    },
                    new FingerprintInstructionDescriptor(
                        [],
                        FingerprintEffects.Output
                            | FingerprintEffects.InputChar)),
            };
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAtFingerprintInputAfterOutput_Declines(
        CancellationToken CancellationToken)
    {
        // The handler outputs before it inputs, so by the input
        // event the pre-wait snapshot would duplicate the output
        // on resume and capture must decline there.
        var options = new FungeProcessorOptions
        {
            Fingerprints = [new OutputThenInputFingerprint()],
            EnableExecutionStateCapture = true,
            CommandLineArguments = [],
            EnvironmentVariables = [],
        };
        var context = new FungeContext(
            Parser.FungeParser.Parse("\"TSET\"4(A,@", CancellationToken),
            options);
        var processor = new FungeProcessor(context);
        var output = new System.Text.StringBuilder();
        var captured = true;
        await foreach (var ev in processor.RunAsyncEnumerable(
            emitStepEvents: true, cancellationToken: CancellationToken))
        {
            switch (ev)
            {
                case OutputCharEvent outputChar:
                    output.Append(outputChar.Output);
                    break;
                case InputCharEvent inputChar:
                    captured = processor.TryCaptureExecutionState(
                        out _, out _);
                    inputChar.Write('x');
                    break;
            }
        }
        await Assert.That(output.ToString()).IsEqualTo("!x");
        await Assert.That(captured).IsFalse();
        await Assert.That(context.WaitingForInput.Count).IsEqualTo(0);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task DisposeAtInputEvent_ClearsWaitingAndPreWait(
        CancellationToken CancellationToken)
    {
        // Stopped at the first input event the pre-wait snapshot is
        // capturable; disposing the enumerator there must clear the
        // waiting entry and the snapshot, and not count the step.
        var options = new FungeProcessorOptions
        {
            EnableExecutionStateCapture = true,
            CommandLineArguments = [],
            EnvironmentVariables = [],
        };
        var context = new FungeContext(
            Parser.FungeParser.Parse("~@", CancellationToken), options);
        var processor = new FungeProcessor(context);
        var enumerator = processor
            .RunAsyncEnumerable(
                emitStepEvents: true, cancellationToken: CancellationToken)
            .GetAsyncEnumerator(CancellationToken.None);
        try
        {
            await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
            await Assert.That(enumerator.Current).IsTypeOf<InputCharEvent>();
            await Assert.That(context.WaitingForInput.Count).IsEqualTo(1);
            await Assert.That(processor.TryCaptureExecutionState(
                out var preWait, out _)).IsTrue();
            await Assert.That(preWait).IsNotNull();
        }
        finally
        {
            await enumerator.DisposeAsync();
        }
        await Assert.That(context.WaitingForInput.Count).IsEqualTo(0);
        await Assert.That(context.Steps).IsEqualTo(0);
        await Assert.That(processor.TryCaptureExecutionState(
            out var afterDispose, out var reason)).IsFalse();
        await Assert.That(afterDispose).IsNull();
        await Assert.That(reason).IsNotNull();
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task DisposeMidOutputInstruction_StepNotCounted(
        CancellationToken CancellationToken)
    {
        // '.' yields two events; disposing after the first (the
        // output-limit stop shape) must not count the step, and
        // capture declines mid-instruction.
        var options = new FungeProcessorOptions
        {
            EnableExecutionStateCapture = true,
            CommandLineArguments = [],
            EnvironmentVariables = [],
        };
        var context = new FungeContext(
            Parser.FungeParser.Parse("1.@", CancellationToken), options);
        var processor = new FungeProcessor(context);
        var enumerator = processor
            .RunAsyncEnumerable(
                emitStepEvents: true, cancellationToken: CancellationToken)
            .GetAsyncEnumerator(CancellationToken.None);
        try
        {
            // Step event for '1', then the first '.' output event.
            await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
            await Assert.That(enumerator.Current).IsTypeOf<StepEvent>();
            await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
            await Assert.That(enumerator.Current)
                .IsTypeOf<OutputIntEvent>();
            await Assert.That(processor.TryCaptureExecutionState(
                out _, out var reason)).IsFalse();
            await Assert.That(reason).Contains("step boundary");
        }
        finally
        {
            await enumerator.DisposeAsync();
        }
        await Assert.That(context.Steps).IsEqualTo(1);
        await Assert.That(context.WaitingForInput.Count).IsEqualTo(0);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CancellationDuringSynchronousIterate_YieldsEnd(
        CancellationToken CancellationToken)
    {
        // A synchronous k over '$' with an astronomical count:
        // cancellation must interrupt the operand loop and surface
        // as the normal end event, with k itself not completed.
        using var cancellation = CancellationTokenSource
            .CreateLinkedTokenSource(CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromMilliseconds(200));
        var context = new FungeContext(Parser.FungeParser.Parse(
            "99*99*99***99**k$@", CancellationToken));
        var processor = new FungeProcessor(context);
        var sawEnd = false;
        await foreach (var ev in processor.RunAsyncEnumerable(
            cancellationToken: cancellation.Token))
        {
            if (ev is EndEvent)
                sawEnd = true;
        }
        await Assert.That(sawEnd).IsTrue();
        // Interrupted before the program could finish, wherever
        // exactly the timer landed.
        await Assert.That(context.LastStep?.Cell).IsNotEqualTo('@');
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task ResourceLimitInSynchronousIterate_CleansUpFrame(
        CancellationToken CancellationToken)
    {
        // The k count check throws before any operand runs; the
        // begun frame must be cleaned up (no waiting entry, the
        // completed '2' step stays counted, k does not complete).
        var options = new FungeProcessorOptions
        {
            MaxCellsPerInstruction = 1,
            CommandLineArguments = [],
            EnvironmentVariables = [],
        };
        var context = new FungeContext(
            Parser.FungeParser.Parse("2k1@", CancellationToken), options);
        var processor = new FungeProcessor(context);
        await Assert.ThrowsAsync<FungeResourceLimitException>(async () =>
        {
            await foreach (var _ in processor.RunAsyncEnumerable(
                emitStepEvents: true,
                cancellationToken: CancellationToken))
            {
            }
        });
        await Assert.That(context.Steps).IsEqualTo(1);
        await Assert.That(context.WaitingForInput.Count).IsEqualTo(0);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task StepLimitInsideSynchronousIterate_DeclinesCapture(
        CancellationToken CancellationToken)
    {
        // 9 k 1 @ without step events runs k synchronously; the
        // step limit fires inside an operand iteration, so capture
        // declines as nested k and k itself does not complete.
        var options = new FungeProcessorOptions
        {
            EnableExecutionStateCapture = true,
            CommandLineArguments = [],
            EnvironmentVariables = [],
        };
        var context = new FungeContext(
            Parser.FungeParser.Parse("9k1@", CancellationToken), options)
        {
            MaxSteps = 5,
        };
        var processor = new FungeProcessor(context);
        await Assert.ThrowsAsync<FungeStepLimitException>(async () =>
        {
            await foreach (var _ in processor.RunAsyncEnumerable(
                cancellationToken: CancellationToken))
            {
            }
        });
        // '9' and three operand steps completed; k did not.
        await Assert.That(context.Steps).IsEqualTo(4);
        await Assert.That(context.LastStep!.Value.Cell).IsEqualTo('1');
        await Assert.That(processor.TryCaptureExecutionState(
            out var captured, out var reason)).IsFalse();
        await Assert.That(captured).IsNull();
        await Assert.That(reason).Contains("nested k");
    }
}
