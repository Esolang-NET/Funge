using Esolang.Funge.Fingerprints.Base;
using Esolang.Funge.Fingerprints.Fing;
using Esolang.Funge.Fingerprints.Mode;
using Esolang.Funge.Fingerprints.Rand;
using Esolang.Funge.Fingerprints.Subr;
using Esolang.Funge.Parser;
using System.Text;
using static Esolang.Processor.IOEvent;

namespace Esolang.Funge.Processor.Tests;

/// <summary>
/// Tests for full execution-state capture/restore
/// (<see cref="FungeProcessor.TryCaptureExecutionState"/> /
/// <see cref="FungeProcessor.RestoreExecutionState"/>).
/// </summary>
public class FungeExecutionStateTests
{
    static FungeProcessorOptions Options(
        IFingerprint[]? fingerprints = null, bool capture = true)
        => new()
        {
            Fingerprints = fingerprints ?? [],
            EnableExecutionStateCapture = capture,
            CommandLineArguments = [],
            EnvironmentVariables = [],
        };

    sealed class RunResult
    {
        public StringBuilder Output { get; } = new();
        public FungeExecutionState? Captured { get; set; }
        public string? UnavailableReason { get; set; }
        public int? ExitCode { get; set; }
    }

    // Runs until pauseAfterSteps cumulative steps complete (or the end),
    // capturing the execution state at that boundary. Input events are
    // answered from input; when it runs out, capture is attempted at
    // the waiting input event and the run stops there.
    static async Task<RunResult> RunPaused(
        CancellationToken cancellationToken,
        string source,
        long pauseAfterSteps,
        IFingerprint[]? fingerprints = null,
        string input = "",
        FungeExecutionState? resume = null,
        bool capture = true,
        long? maxSteps = null)
    {
        var context = new FungeContext(
            FungeParser.Parse(source, cancellationToken), Options(fingerprints, capture))
        {
            MaxSteps = maxSteps,
        };
        var processor = new FungeProcessor(context);
        if (resume is not null)
            processor.RestoreExecutionState(resume, cancellationToken);
        var result = new RunResult();
        var inputIndex = 0;
        await foreach (var ev in processor.RunAsyncEnumerable(emitStepEvents: true, cancellationToken: cancellationToken))
        {
            switch (ev)
            {
                case OutputCharEvent outputChar:
                    result.Output.Append(outputChar.Output);
                    break;
                case OutputIntEvent outputInt:
                    result.Output.Append(outputInt.Output);
                    break;
                case OutputStringEvent outputString:
                    result.Output.Append(outputString.Output);
                    break;
                case OutputLineEvent outputLine:
                    result.Output.Append(outputLine.Output).Append('\n');
                    break;
                case InputCharEvent inputChar:
                    if (inputIndex < input.Length)
                        inputChar.Write(input[inputIndex++]);
                    else
                    {
                        processor.TryCaptureExecutionState(
                            out var waiting, out var waitingReason);
                        result.Captured = waiting;
                        result.UnavailableReason = waitingReason;
                        return result;
                    }
                    break;
                case InputIntEvent inputInt:
                    if (inputIndex < input.Length)
                    {
                        var end = input.IndexOf('\n', inputIndex);
                        var line = end < 0 ? input[inputIndex..] : input[inputIndex..end];
                        inputIndex = end < 0 ? input.Length : end + 1;
                        if (int.TryParse(line, out var value))
                            inputInt.Write(value);
                    }
                    else
                    {
                        processor.TryCaptureExecutionState(
                            out var waiting, out var waitingReason);
                        result.Captured = waiting;
                        result.UnavailableReason = waitingReason;
                        return result;
                    }
                    break;
                case InputLineEvent inputLine:
                    if (inputIndex < input.Length)
                    {
                        var end = input.IndexOf('\n', inputIndex);
                        var line = end < 0 ? input[inputIndex..] : input[inputIndex..end];
                        inputIndex = end < 0 ? input.Length : end + 1;
                        inputLine.Write(line);
                    }
                    else
                    {
                        processor.TryCaptureExecutionState(
                            out var waiting, out var waitingReason);
                        result.Captured = waiting;
                        result.UnavailableReason = waitingReason;
                        return result;
                    }
                    break;
                case StepEvent step:
                    if (step.Steps >= pauseAfterSteps)
                    {
                        processor.TryCaptureExecutionState(
                            out var captured, out var reason);
                        result.Captured = captured;
                        result.UnavailableReason = reason;
                        return result;
                    }
                    break;
                case EndEvent end:
                    result.ExitCode = end.ExitCode;
                    break;
            }
        }
        result.ExitCode ??= context.ExitCode;
        return result;
    }

    static async Task<RunResult> RunToEnd(
        CancellationToken cancellationToken,
        string source,
        IFingerprint[]? fingerprints = null,
        string input = "",
        FungeExecutionState? resume = null)
        => await RunPaused(cancellationToken, source, long.MaxValue, fingerprints, input, resume);

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAndResume_BasicProgram_ContinuesExactly(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var paused = await RunPaused(CancellationToken, "12+34+*.@", pauseAfterSteps: 3);
        await Assert.That(paused.Captured).IsNotNull();
        await Assert.That(paused.Captured!.Steps).IsEqualTo(3);
        await Assert.That(paused.Captured.InstructionPointers.Count).IsEqualTo(1);
        // Position is the next cell to execute ('3' at x=3).
        await Assert.That(paused.Captured.InstructionPointers[0].Position)
            .IsEqualTo(new FungeVector(3, 0, 0));

        var resumed = await RunToEnd(CancellationToken, "12+34+*.@", resume: paused.Captured);
        var direct = await RunToEnd(CancellationToken, "12+34+*.@");
        await Assert.That(resumed.Output.ToString()).IsEqualTo(direct.Output.ToString());
        await Assert.That(resumed.ExitCode).IsEqualTo(0);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureBeforeFirstRun_InitialState_Restores(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var context = new FungeContext(FungeParser.Parse("7.@", CancellationToken), Options());
        var processor = new FungeProcessor(context);
        await Assert.That(processor.TryCaptureExecutionState(out var state, out var reason))
            .IsTrue();
        await Assert.That(reason).IsNull();
        await Assert.That(state!.Steps).IsEqualTo(0);
        await Assert.That(state.NextInstructionPointerId).IsEqualTo(1);
        await Assert.That(state.InstructionPointers[0].Id).IsEqualTo(0);

        var resumed = await RunToEnd(CancellationToken, "7.@");
        var fromState = await RunToEnd(CancellationToken, "7.@", resume: state);
        await Assert.That(fromState.Output.ToString()).IsEqualTo(resumed.Output.ToString());
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAndResume_SpaceChangesAndBounds(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // Write 'X' at (5,0) and erase the '1' at (0,0) via p, then
        // read both back with g and output them.
        // "X"55*... build values: 88='X'. Program:
        // 88 50p  (store X at 5,0)  32 00p (erase 0,0)  50g, 00g. @
        const string source = "88*+55*0p88*4-00p50g,00g.@";
        var paused = await RunPaused(CancellationToken, source, pauseAfterSteps: 12);
        await Assert.That(paused.Captured).IsNotNull();
        await Assert.That(paused.Captured!.SpaceChanges.Count).IsGreaterThan(0);

        var resumed = await RunToEnd(CancellationToken, source, resume: paused.Captured);
        var direct = await RunToEnd(CancellationToken, source);
        await Assert.That(resumed.Output.ToString()).IsEqualTo(direct.Output.ToString());
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAndResume_SplitInstructionPointers(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // t splits; both IPs run and output. Pause after the split.
        const string source = "1t2.@\n  3.@";
        var paused = await RunPaused(CancellationToken, source, pauseAfterSteps: 2);
        await Assert.That(paused.Captured).IsNotNull();
        await Assert.That(paused.Captured!.InstructionPointers.Count).IsEqualTo(2);

        var resumed = await RunToEnd(CancellationToken, source, resume: paused.Captured);
        var direct = await RunToEnd(CancellationToken, source);
        await Assert.That(resumed.Output.ToString()).IsEqualTo(direct.Output.ToString());
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAndResume_StringModeAndStackStack(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        const string source = "\"abc\"2{,,,}@";
        var paused = await RunPaused(CancellationToken, source, pauseAfterSteps: 3);
        await Assert.That(paused.Captured!.InstructionPointers[0].StringMode).IsTrue();
        var resumed = await RunToEnd(CancellationToken, source, resume: paused.Captured);
        var direct = await RunToEnd(CancellationToken, source);
        await Assert.That(resumed.Output.ToString()).IsEqualTo(direct.Output.ToString());

        var inBlock = await RunPaused(CancellationToken, source, pauseAfterSteps: 7);
        await Assert.That(inBlock.Captured!.InstructionPointers[0].StackStack.Count)
            .IsEqualTo(2);
        var resumedBlock = await RunToEnd(CancellationToken, source, resume: inBlock.Captured);
        await Assert.That(resumedBlock.Output.ToString()).IsEqualTo(direct.Output.ToString());
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAndResume_LoadedSemanticsAndModes(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // Load MODE, enable hover (H), then check delta behavior.
        const string source = "\"EDOM\"4($$H1.@";
        var paused = await RunPaused(CancellationToken, source, pauseAfterSteps: 11, fingerprints: [new ModeFingerprint()]);
        await Assert.That(paused.Captured).IsNotNull();
        var ip = paused.Captured!.InstructionPointers[0];
        await Assert.That(ip.HoverMode).IsTrue();
        await Assert.That(ip.Semantics.Count).IsGreaterThan(0);
        await Assert.That(paused.Captured.FingerprintStates.Count).IsEqualTo(0);

        var resumed = await RunToEnd(CancellationToken, source, fingerprints: [new ModeFingerprint()], resume: paused.Captured);
        var direct = await RunToEnd(CancellationToken, source, fingerprints: [new ModeFingerprint()]);
        await Assert.That(resumed.Output.ToString()).IsEqualTo(direct.Output.ToString());
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAndResume_RandomContinuity(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // Seed RAND with 42, then output five random integers and a
        // random direction walk; pause mid-sequence and resume: the
        // output must match the uninterrupted run exactly.
        const string source =
            "\"DNAR\"4($$66*S" + // seed 36? 6*6=36
            "aI.aI.aI.aI.aI.@" ;
        var paused = await RunPaused(CancellationToken, source, pauseAfterSteps: 16, fingerprints: [new RandomFingerprint()]);
        await Assert.That(paused.Captured).IsNotNull();
        await Assert.That(paused.Captured!.RandomDraws).IsGreaterThan(0);

        var resumed = await RunToEnd(CancellationToken, source, fingerprints: [new RandomFingerprint()], resume: paused.Captured);
        var direct = await RunToEnd(CancellationToken, source, fingerprints: [new RandomFingerprint()]);
        await Assert.That(paused.Output.ToString() + resumed.Output.ToString())
            .IsEqualTo(direct.Output.ToString());
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAndResume_SubrRelativeFlag(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // Load SUBR, set relative mode (O), pause, resume, jump
        // relative to storage offset, landing on the 7.
        const string source = "\"RBUS\"4($$Of00J7.@";
        var paused = await RunPaused(CancellationToken, source, pauseAfterSteps: 11, fingerprints: [new SubroutineFingerprint()]);
        await Assert.That(paused.Captured).IsNotNull();
        await Assert.That(paused.Captured!.FingerprintStates.Count).IsEqualTo(1);

        var resumed = await RunToEnd(CancellationToken, source, fingerprints: [new SubroutineFingerprint()], resume: paused.Captured);
        var direct = await RunToEnd(CancellationToken, source, fingerprints: [new SubroutineFingerprint()]);
        await Assert.That(resumed.Output.ToString()).IsEqualTo(direct.Output.ToString());
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAtWaitingInput_BaseLine_PopsOperandFirst(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // BASE I pops the base before requesting the line; the
        // captured state must be from before the instruction, so
        // resuming re-executes it with the base still on the stack.
        const string source = "\"ESAB\"4(2I.@";
        var waiting = await RunPaused(CancellationToken, source, pauseAfterSteps: 100, fingerprints: [new BaseFingerprint()]);
        await Assert.That(waiting.Captured).IsNotNull();
        await Assert.That(waiting.Captured!.Steps).IsEqualTo(9);

        var resumed = await RunToEnd(CancellationToken, source, fingerprints: [new BaseFingerprint()],
            input: "101\n", resume: waiting.Captured);
        await Assert.That(resumed.Output.ToString()).IsEqualTo("5 ");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAtWaitingInput_CoreChar(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var waiting = await RunPaused(CancellationToken, "~,@", pauseAfterSteps: 100);
        await Assert.That(waiting.Captured).IsNotNull();
        await Assert.That(waiting.Captured!.Steps).IsEqualTo(0);

        var resumed = await RunToEnd(CancellationToken, "~,@", input: "Z", resume: waiting.Captured);
        await Assert.That(resumed.Output.ToString()).IsEqualTo("Z");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureUnavailable_InsideNestedK(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // 3k1. : pause after the first operand step (inside k).
        var paused = await RunPaused(CancellationToken, "31k1.@", pauseAfterSteps: 3);
        await Assert.That(paused.Captured).IsNull();
        await Assert.That(paused.UnavailableReason).Contains("nested k");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureUnavailable_AfterRunEnded(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var context = new FungeContext(FungeParser.Parse("@", CancellationToken), Options());
        var processor = new FungeProcessor(context);
        await foreach (var _ in processor.RunAsyncEnumerable(emitStepEvents: true, cancellationToken: CancellationToken))
        {
        }
        await Assert.That(processor.TryCaptureExecutionState(out var state, out var reason))
            .IsFalse();
        await Assert.That(state).IsNull();
        await Assert.That(reason).Contains("ended");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAndResume_QuitAndStopBoundaries(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var quitPaused = await RunPaused(CancellationToken, "7q", pauseAfterSteps: 2);
        await Assert.That(quitPaused.Captured!.Quit).IsTrue();
        await Assert.That(quitPaused.Captured.ExitCode).IsEqualTo(7);
        var quitResumed = await RunToEnd(CancellationToken, "7q", resume: quitPaused.Captured);
        await Assert.That(quitResumed.ExitCode).IsEqualTo(7);

        var stopPaused = await RunPaused(CancellationToken, "@", pauseAfterSteps: 1);
        await Assert.That(stopPaused.Captured!.InstructionPointers.Count).IsEqualTo(0);
        var stopResumed = await RunToEnd(CancellationToken, "@", resume: stopPaused.Captured);
        await Assert.That(stopResumed.ExitCode).IsEqualTo(0);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAndResume_SuppressAdvance(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // 0k skips its operand and suppresses the advance.
        var paused = await RunPaused(CancellationToken, "0k17.@", pauseAfterSteps: 2);
        await Assert.That(paused.Captured).IsNotNull();
        var resumed = await RunToEnd(CancellationToken, "0k17.@", resume: paused.Captured);
        var direct = await RunToEnd(CancellationToken, "0k17.@");
        await Assert.That(resumed.Output.ToString()).IsEqualTo(direct.Output.ToString());
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Restore_MaxStepsIsCumulative(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var paused = await RunPaused(CancellationToken, "123456789.@", pauseAfterSteps: 5);
        var context = new FungeContext(FungeParser.Parse("123456789.@", CancellationToken), Options())
        {
            MaxSteps = 7,
        };
        var processor = new FungeProcessor(context);
        processor.RestoreExecutionState(paused.Captured!, CancellationToken);
        await Assert.ThrowsAsync<FungeStepLimitException>(async () =>
        {
            await foreach (var _ in processor.RunAsyncEnumerable(emitStepEvents: true, cancellationToken: CancellationToken))
            {
            }
        });
        await Assert.That(context.Steps).IsEqualTo(7);
    }


    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Capture_AfterStepLimit_Resumes(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // With capture enabled, a MaxSteps stop at a step boundary
        // leaves a resumable state (the funge_run step_limit token).
        var context = new FungeContext(
            FungeParser.Parse("1.2.3.@", CancellationToken), Options())
        {
            MaxSteps = 2,
        };
        var processor = new FungeProcessor(context);
        var output = new StringBuilder();
        await Assert.ThrowsAsync<FungeStepLimitException>(async () =>
        {
            await foreach (var ev in processor.RunAsyncEnumerable(cancellationToken: CancellationToken))
            {
                if (ev is OutputIntEvent outputInt)
                    output.Append(outputInt.Output);
                else if (ev is OutputCharEvent outputChar)
                    output.Append(outputChar.Output);
            }
        });
        await Assert.That(output.ToString()).IsEqualTo("1 ");
        await Assert.That(processor.TryCaptureExecutionState(
            out var captured, out var reason)).IsTrue();
        await Assert.That(reason).IsNull();
        await Assert.That(captured!.Steps).IsEqualTo(2);

        var resumed = await RunToEnd(CancellationToken, "1.2.3.@", resume: captured);
        await Assert.That(resumed.Output.ToString()).IsEqualTo("2 3 ");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Capture_AfterStepLimitInsideK_Declines(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var context = new FungeContext(
            FungeParser.Parse("31k1.@", CancellationToken), Options())
        {
            MaxSteps = 3,
        };
        var processor = new FungeProcessor(context);
        await Assert.ThrowsAsync<FungeStepLimitException>(async () =>
        {
            await foreach (var _ in processor.RunAsyncEnumerable(cancellationToken: CancellationToken))
            {
            }
        });
        await Assert.That(context.Steps).IsEqualTo(2);
        await Assert.That(processor.TryCaptureExecutionState(
            out var captured, out var reason)).IsFalse();
        await Assert.That(captured).IsNull();
        await Assert.That(reason).Contains("nested k");
    }


    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Capture_PauseOnSplit_PreservesExecutionOrder(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // t inserts the child after the parent, but the live
        // round-robin runs the parent next (the pre-existing next
        // pointer wraps), so the captured order starts with the
        // parent, not the child.
        const string source = "3j@.2t1.@";
        var paused = await RunPaused(CancellationToken, source, pauseAfterSteps: 3);
        await Assert.That(paused.Captured).IsNotNull();
        await Assert.That(paused.Captured!.InstructionPointers[0].Id).IsEqualTo(0);
        var resumed = await RunToEnd(CancellationToken, source, resume: paused.Captured);
        var direct = await RunToEnd(CancellationToken, source);
        await Assert.That(paused.Output.ToString() + resumed.Output.ToString())
            .IsEqualTo(direct.Output.ToString());
    }


    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Capture_PauseWithNextInstructionPointer_RotatesToIt(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // After t and the parent's next step, the child executes
        // next: the captured order starts with the child.
        var paused = await RunPaused(CancellationToken, "t1.@", pauseAfterSteps: 2);
        await Assert.That(paused.Captured).IsNotNull();
        await Assert.That(paused.Captured!.InstructionPointers[0].Id).IsEqualTo(1);
        var resumed = await RunToEnd(CancellationToken, "t1.@", resume: paused.Captured);
        var direct = await RunToEnd(CancellationToken, "t1.@");
        await Assert.That(resumed.Output.ToString()).IsEqualTo(direct.Output.ToString());
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Restore_StackCellCapCountsCellsNotContainers(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var paused = await RunPaused(CancellationToken, "12+@", pauseAfterSteps: 2);
        var state = paused.Captured!;
        // Two cells in one stack at MaxStackCells 2: the runtime
        // quota charges cells only, so this restores.
        var options = Options() with { MaxStackCells = 2 };
        var processor = new FungeProcessor(
            new FungeContext(FungeParser.Parse("12+@", CancellationToken), options));
        processor.RestoreExecutionState(state, CancellationToken);

        // Empty-stack containers are capped separately.
        var ip = state.InstructionPointers[0] with
        {
            StackStack = [[], [], []],
        };
        var bloated = new FungeProcessor(
            new FungeContext(FungeParser.Parse("12+@", CancellationToken), options));
        Assert.Throws<FungeResourceLimitException>(() =>
            bloated.RestoreExecutionState(
                state with { InstructionPointers = [ip] }, CancellationToken));
    }

    sealed class OutputThenInputFingerprint : IFingerprint
    {
        public int Handprint => FingerprintHandprint.Compute("OTIN");
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions =>
            new Dictionary<char, FingerprintInstructionDefinition>
            {
                // No descriptor: conservatively may wait for input.
                ['A'] = new(WriteThenRead),
            };

        static async ValueTask WriteThenRead(IFungeExecutionContext ctx)
        {
            if (ctx is IFungeOutputContext output)
                await output.WriteCharAsync('X');
            if (ctx is IFungeInputContext input)
                await input.ReadCharAsync();
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureUnavailable_MayWaitOutputEvent(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // A may-wait instruction stopped at its output event is
        // mid-instruction: the pre-wait snapshot must not be
        // returned, or resuming would duplicate the output.
        var context = new FungeContext(
            FungeParser.Parse("\"NITO\"4($$A@", CancellationToken),
            Options([new OutputThenInputFingerprint()]));
        var processor = new FungeProcessor(context);
        string? reason = null;
        var captured = true;
        await foreach (var ev in processor.RunAsyncEnumerable(
            emitStepEvents: true, cancellationToken: CancellationToken))
        {
            if (ev is OutputCharEvent)
                captured = processor.TryCaptureExecutionState(out _, out reason);
            else if (ev is InputCharEvent inputChar)
                inputChar.Write('Z');
        }
        await Assert.That(captured).IsFalse();
        await Assert.That(reason).Contains("not stopped at a step boundary");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Restore_NextIpIdExhausted_SplitThrows(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var initial = new FungeProcessor(
            new FungeContext(FungeParser.Parse("t@", CancellationToken), Options()));
        await Assert.That(initial.TryCaptureExecutionState(out var captured, out _)).IsTrue();
        var state = captured! with
        {
            NextInstructionPointerId = int.MaxValue,
        };
        var processor = new FungeProcessor(
            new FungeContext(FungeParser.Parse("t@", CancellationToken), Options()));
        processor.RestoreExecutionState(state, CancellationToken);
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in processor.RunAsyncEnumerable(cancellationToken: CancellationToken))
            {
            }
        });
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Restore_RejectsMalformedStates(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var paused = await RunPaused(CancellationToken, "12+@", pauseAfterSteps: 1);
        var good = paused.Captured!;

        void ExpectInvalid(FungeExecutionState state, string source = "12+@")
        {
            var processor = new FungeProcessor(
                new FungeContext(FungeParser.Parse(source, CancellationToken), Options()));
            Assert.Throws<ArgumentException>(() => processor.RestoreExecutionState(state, CancellationToken));
        }

        ExpectInvalid(good with { Steps = -1 });
        ExpectInvalid(good with { RandomDraws = -1 });
        ExpectInvalid(good with { NextInstructionPointerId = -1 });
        ExpectInvalid(good with { NextInstructionPointerId = 0 });
        var ip = good.InstructionPointers[0];
        ExpectInvalid(good with
        {
            InstructionPointers = [ip, ip],
            NextInstructionPointerId = 2,
        });
        ExpectInvalid(good with
        {
            InstructionPointers = [ip with { StackStack = [] }],
        });
        ExpectInvalid(good with
        {
            InstructionPointers =
            [
                ip with
                {
                    Semantics = [new FungeSemanticsStack('a', [])],
                },
            ],
        });
        ExpectInvalid(good with
        {
            InstructionPointers =
            [
                ip with
                {
                    Semantics =
                    [
                        new FungeSemanticsStack('A',
                            [new FungeSemanticsInstruction(0x46494C45, 'A')]),
                    ],
                },
            ],
        });
        ExpectInvalid(good with
        {
            SpaceChanges =
            [
                new FungeSpaceChange(new FungeVector(0, 0, 0), 'X'),
                new FungeSpaceChange(new FungeVector(0, 0, 0), 'Y'),
            ],
        });
        ExpectInvalid(good with
        {
            SpaceMin = new FungeVector(5, 0, 0),
            SpaceMax = new FungeVector(0, 0, 0),
        });
        ExpectInvalid(good with
        {
            SpaceChanges =
                [new FungeSpaceChange(new FungeVector(9, 9, 0), 'X')],
        });
        ExpectInvalid(good with { HasSpaceBounds = false });
        ExpectInvalid(good with
        {
            InstructionPointers =
            [
                good.InstructionPointers[0] with
                {
                    Semantics = [new FungeSemanticsStack('A', [])],
                },
            ],
        });
        ExpectInvalid(good with
        {
            FingerprintStates = [new FungeFingerprintState(0x46494C45, [])],
        });
        ExpectInvalid(good with
        {
            FingerprintStates =
            [
                new FungeFingerprintState(
                    FingerprintHandprint.Compute("MODE"), []),
                new FungeFingerprintState(
                    FingerprintHandprint.Compute("MODE"), []),
            ],
        });

        var nullProcessor = new FungeProcessor(
            new FungeContext(FungeParser.Parse("@", CancellationToken), Options()));
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => Task.Run(() => nullProcessor.RestoreExecutionState(null!, CancellationToken)));
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Restore_RejectsResourceLimitBreaches(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var paused = await RunPaused(CancellationToken, "12+@", pauseAfterSteps: 1);
        var good = paused.Captured!;
        var ip = good.InstructionPointers[0];

        void ExpectLimit(FungeExecutionState state, FungeProcessorOptions options)
        {
            var processor = new FungeProcessor(
                new FungeContext(FungeParser.Parse("12+@", CancellationToken), options));
            Assert.Throws<FungeResourceLimitException>(
                () => processor.RestoreExecutionState(state, CancellationToken));
        }

        ExpectLimit(
            good with
            {
                InstructionPointers = [ip, ip with { Id = 1 }],
                NextInstructionPointerId = 2,
            },
            Options() with { MaxInstructionPointers = 1 });
        ExpectLimit(
            good with
            {
                InstructionPointers =
                    [ip with { StackStack = [[1, 2, 3]] }],
            },
            Options() with { MaxStackCells = 2 });
        ExpectLimit(
            good with
            {
                SpaceMax = new FungeVector(9, 9, 0),
                SpaceChanges =
                    [new FungeSpaceChange(new FungeVector(9, 9, 0), 'X')],
            },
            Options() with { MaxSpaceCells = 4 });
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Restore_TwiceOrAfterRun_Throws(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var paused = await RunPaused(CancellationToken, "12+@", pauseAfterSteps: 1);
        var processor = new FungeProcessor(
            new FungeContext(FungeParser.Parse("12+@", CancellationToken), Options()));
        processor.RestoreExecutionState(paused.Captured!, CancellationToken);
        // Capturing before the run returns the restored state itself.
        await Assert.That(processor.TryCaptureExecutionState(out var again, out _)).IsTrue();
        await Assert.That(again).IsEqualTo(paused.Captured);
        Assert.Throws<InvalidOperationException>(
            () => processor.RestoreExecutionState(paused.Captured!, CancellationToken));

        await foreach (var _ in processor.RunAsyncEnumerable(emitStepEvents: true, cancellationToken: CancellationToken))
        {
        }
        Assert.Throws<InvalidOperationException>(
            () => processor.RestoreExecutionState(paused.Captured!, CancellationToken));
    }

    sealed class DecliningFingerprint : IFingerprint, IFingerprintStateCapture
    {
        public int Handprint => FingerprintHandprint.Compute("FILE");
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions =>
            new Dictionary<char, FingerprintInstructionDefinition>();
        public bool TryCaptureState(out IReadOnlyList<FingerprintStateEntry> entries)
        {
            entries = [];
            return false;
        }
        public void RestoreState(IReadOnlyList<FingerprintStateEntry> entries)
        {
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureUnavailable_FingerprintDeclines(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var processor = new FungeProcessor(new FungeContext(
            FungeParser.Parse("@", CancellationToken), Options([new DecliningFingerprint()])));
        await Assert.That(processor.TryCaptureExecutionState(out var state, out var reason))
            .IsFalse();
        await Assert.That(state).IsNull();
        await Assert.That(reason).Contains("FILE");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task FingerprintStateEntry_NullValues_Throws(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => Task.Run(() => new FingerprintStateEntry(0, null!)));
        var entry = new FingerprintStateEntry(3, [1, 2]);
        await Assert.That(entry.Key).IsEqualTo(3);
        await Assert.That(entry.Values.Count).IsEqualTo(2);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureUnavailable_MidStepOutputEvent(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var context = new FungeContext(FungeParser.Parse("1.@", CancellationToken), Options());
        var processor = new FungeProcessor(context);
        string? reason = null;
        var captured = true;
        await foreach (var ev in processor.RunAsyncEnumerable(emitStepEvents: true, cancellationToken: CancellationToken))
        {
            if (ev is OutputIntEvent)
                captured = processor.TryCaptureExecutionState(out _, out reason);
        }
        await Assert.That(captured).IsFalse();
        await Assert.That(reason).Contains("not stopped at a step boundary");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Capture_WithoutCaptureOption_ScansSpaceDiff(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // Step events record the initial cells, so boundary capture
        // works without the pre-wait snapshot option; the space diff
        // is scanned instead of tracked.
        const string source = "88*+55*0p50g,@";
        var paused = await RunPaused(CancellationToken, source, pauseAfterSteps: 9, capture: false);
        await Assert.That(paused.Captured).IsNotNull();
        await Assert.That(paused.Captured!.SpaceChanges.Count).IsGreaterThan(0);
        var resumed = await RunToEnd(CancellationToken, source, resume: paused.Captured);
        var direct = await RunToEnd(CancellationToken, source);
        await Assert.That(resumed.Output.ToString()).IsEqualTo(direct.Output.ToString());
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Capture_SpaceWriteBackToInitial_RemovesChange(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // Store 'H' at (5,0), then store the initial '5' back.
        const string source = "88*8+500p44*3*5+500p@";
        var paused = await RunPaused(CancellationToken, source, pauseAfterSteps: 20);
        await Assert.That(paused.Captured).IsNotNull();
        await Assert.That(paused.Captured!.SpaceChanges
            .Any(change => change.Position == new FungeVector(5, 0, 0))).IsFalse();
    }

    sealed class SharedHandlerFingerprint(string name) : IFingerprint
    {
        public int Handprint => FingerprintHandprint.Compute(name);
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions =>
            new Dictionary<char, FingerprintInstructionDefinition>
            {
                ['A'] = new(Reflect),
            };

        static ValueTask Reflect(IFungeExecutionContext ctx)
        {
            ctx.Reflect();
            return ValueTask.CompletedTask;
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureUnavailable_AmbiguousSemanticsOrigin(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // Two fingerprints share one static handler, so a loaded 'A'
        // cannot be attributed to either instance.
        var paused = await RunPaused(CancellationToken, "\"AAAA\"4($$@", pauseAfterSteps: 9,
            fingerprints:
            [
                new SharedHandlerFingerprint("AAAA"),
                new SharedHandlerFingerprint("BBBB"),
            ]);
        await Assert.That(paused.Captured).IsNull();
        await Assert.That(paused.UnavailableReason).Contains("cannot be identified");
    }

    sealed class ShiftingFingerprint : IFingerprint
    {
        int _accesses;
        public int Handprint => FingerprintHandprint.Compute("SHFT");
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions
        {
            get
            {
                // A different closure on every access: the loaded
                // definition never matches the captured origins.
                var access = _accesses++;
                return new Dictionary<char, FingerprintInstructionDefinition>
                {
                    ['A'] = new(ctx =>
                    {
                        _ = access;
                        ctx.Reflect();
                        return ValueTask.CompletedTask;
                    }),
                };
            }
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureUnavailable_UnknownSemanticsOrigin(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var paused = await RunPaused(CancellationToken, "\"TFHS\"4($$@", pauseAfterSteps: 9,
            fingerprints: [new ShiftingFingerprint()]);
        await Assert.That(paused.Captured).IsNull();
        await Assert.That(paused.UnavailableReason).Contains("cannot be identified");
    }

    sealed class DecliningHexFingerprint : IFingerprint, IFingerprintStateCapture
    {
        public int Handprint => 0x01020304;
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions =>
            new Dictionary<char, FingerprintInstructionDefinition>();
        public bool TryCaptureState(out IReadOnlyList<FingerprintStateEntry> entries)
        {
            entries = [];
            return false;
        }
        public void RestoreState(IReadOnlyList<FingerprintStateEntry> entries)
        {
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureUnavailable_DecliningFingerprintHexName(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var processor = new FungeProcessor(new FungeContext(
            FungeParser.Parse("@", CancellationToken), Options([new DecliningHexFingerprint()])));
        await Assert.That(processor.TryCaptureExecutionState(out _, out var reason))
            .IsFalse();
        await Assert.That(reason).Contains("0x01020304");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Restore_FingerprintStateForStatelessFingerprint(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var paused = await RunPaused(CancellationToken, "12+@", pauseAfterSteps: 1);
        var modeHandprint = FingerprintHandprint.Compute("MODE");
        var withEntries = paused.Captured! with
        {
            FingerprintStates =
            [
                new FungeFingerprintState(modeHandprint,
                    [new FingerprintStateEntry(0, [1])]),
            ],
        };
        var processor = new FungeProcessor(new FungeContext(
            FungeParser.Parse("12+@", CancellationToken), Options([new ModeFingerprint()])));
        Assert.Throws<ArgumentException>(
            () => processor.RestoreExecutionState(withEntries, CancellationToken));

        var emptyEntries = paused.Captured with
        {
            FingerprintStates = [new FungeFingerprintState(modeHandprint, [])],
        };
        var processor2 = new FungeProcessor(new FungeContext(
            FungeParser.Parse("12+@", CancellationToken), Options([new ModeFingerprint()])));
        processor2.RestoreExecutionState(emptyEntries, CancellationToken);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task RandomSource_SeedAndDraws_RestoreReplays(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var random = new FungeRandomSource();
        random.Reseed(12345);
        for (var i = 0; i < 20_000; i++)
            random.NextUInt32(1000);
        var single = random.NextSingle();
        await Assert.That(single).IsGreaterThanOrEqualTo(0f);
        await Assert.That(single).IsLessThan(1f);
        var (seed, draws) = random.CaptureState();
        await Assert.That(seed).IsEqualTo(12345u);
        await Assert.That(draws).IsGreaterThanOrEqualTo(20_001);

        var expected = Enumerable.Range(0, 10)
            .Select(_ => random.NextUInt32(uint.MaxValue)).ToArray();
        var restored = new FungeRandomSource();
        restored.RestoreState(seed, draws, CancellationToken.None);
        var actual = Enumerable.Range(0, 10)
            .Select(_ => restored.NextUInt32(uint.MaxValue)).ToArray();
        await Assert.That(actual).IsEquivalentTo(expected);

        // Reseeding resets the draw count.
        restored.Reseed();
        await Assert.That(restored.CaptureState().Draws).IsEqualTo(0);
        restored.Reseed(7);
        await Assert.That(restored.CaptureState()).IsEqualTo((7u, 0L));

        // Replay honors cancellation.
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        Assert.Throws<OperationCanceledException>(
            () => restored.RestoreState(1, 100_000, cancellation.Token));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => Task.Run(() => random.NextUInt32(0)));
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAndResume_FingCopyReflectPlaceholder(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // Load MODE and FING, copy the empty B semantics onto A with
        // FING Z (pushing a reflect placeholder), pause, and resume:
        // A must reflect.
        const string source = "\"EDOM\"4($$\"GNIF\"4($$10ZA1.@";
        IFingerprint[] fingerprints =
            [new ModeFingerprint(), new FingerprintSemanticsFingerprint()];
        var paused = await RunPaused(CancellationToken, source, pauseAfterSteps: 23, fingerprints: fingerprints);
        await Assert.That(paused.Captured).IsNotNull();
        var semantics = paused.Captured!.InstructionPointers[0].Semantics
            .Single(entry => entry.Letter == 'A');
        await Assert.That(semantics.Instructions[^1].Handprint).IsEqualTo(0);

        var resumed = await RunPaused(CancellationToken, source, pauseAfterSteps: 31, fingerprints:
            [new ModeFingerprint(), new FingerprintSemanticsFingerprint()],
            resume: paused.Captured);
        var direct = await RunPaused(CancellationToken, source, pauseAfterSteps: 31, fingerprints:
            [new ModeFingerprint(), new FingerprintSemanticsFingerprint()]);
        await Assert.That(resumed.Output.ToString()).IsEqualTo(direct.Output.ToString());
        await Assert.That(resumed.Captured!.Steps).IsEqualTo(31);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAfterCancellationBetweenSteps_Resumes(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // Cancel while stopped at a step event, then enumerate to the
        // end event: the boundary state snapshot taken when the run
        // stops between steps is still capturable afterwards.
        const string source = ">v\n^<";
        var context = new FungeContext(
            FungeParser.Parse(source, CancellationToken), Options());
        var processor = new FungeProcessor(context);
        using var cancellation = new CancellationTokenSource();
        var steps = 0;
        await foreach (var ev in processor.RunAsyncEnumerable(
            emitStepEvents: true, cancellationToken: cancellation.Token))
        {
            if (ev is StepEvent && ++steps == 3)
                await cancellation.CancelAsync();
        }
        var capturedOk = processor.TryCaptureExecutionState(out var captured, out var reason);
        await Assert.That(reason).IsNull();
        await Assert.That(capturedOk).IsTrue();
        await Assert.That(captured!.Steps).IsEqualTo(3);

        var resumed = await RunPaused(
            CancellationToken, source, pauseAfterSteps: 7, resume: captured);
        var direct = await RunPaused(CancellationToken, source, pauseAfterSteps: 7);
        await Assert.That(resumed.Captured!.InstructionPointers[0].Position)
            .IsEqualTo(direct.Captured!.InstructionPointers[0].Position);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAfterCancellation_QuitAndStop(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        foreach (var (source, cancelAfter, exitCode) in new[]
        {
            ("7q", 2, 7),
            ("@", 1, 0),
        })
        {
            var context = new FungeContext(
                FungeParser.Parse(source, CancellationToken), Options());
            var processor = new FungeProcessor(context);
            using var cancellation = new CancellationTokenSource();
            var steps = 0;
            await foreach (var ev in processor.RunAsyncEnumerable(
                emitStepEvents: true, cancellationToken: cancellation.Token))
            {
                if (ev is StepEvent && ++steps == cancelAfter)
                    await cancellation.CancelAsync();
            }
            var capturedOk = processor.TryCaptureExecutionState(
                out var captured, out var reason);
            await Assert.That(reason).IsNull();
            await Assert.That(capturedOk).IsTrue();
            var resumed = await RunToEnd(CancellationToken, source, resume: captured);
            await Assert.That(resumed.ExitCode).IsEqualTo(exitCode);
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Capture_ScanDiff_ErasedAndNewCells(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        const string source = "88*8+500p000p@";
        var paused = await RunPaused(
            CancellationToken, source, pauseAfterSteps: 13, capture: false);
        await Assert.That(paused.Captured!.SpaceChanges).IsEquivalentTo(
        [
            new FungeSpaceChange(new FungeVector(0, 0, 0), 0),
            new FungeSpaceChange(new FungeVector(5, 0, 0), 'H'),
        ]);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Restore_ErasedCellAndFailedRestore(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var paused = await RunPaused(CancellationToken, "12+@", pauseAfterSteps: 1);
        var erased = paused.Captured! with
        {
            SpaceChanges = [new FungeSpaceChange(new FungeVector(0, 0, 0), ' ')],
        };
        var processor = new FungeProcessor(new FungeContext(
            FungeParser.Parse("12+@", CancellationToken), Options()));
        processor.RestoreExecutionState(erased, CancellationToken);

        var failing = new FungeProcessor(new FungeContext(
            FungeParser.Parse("@", CancellationToken),
            Options([new SubroutineFingerprint()])));
        var invalid = paused.Captured! with
        {
            FingerprintStates =
            [
                new FungeFingerprintState(
                    FingerprintHandprint.Compute("SUBR"),
                    [new FingerprintStateEntry(0, [2])]),
            ],
        };
        Assert.Throws<ArgumentException>(
            () => failing.RestoreExecutionState(invalid, CancellationToken));
        await Assert.That(failing.TryCaptureExecutionState(out var state, out var reason))
            .IsFalse();
        await Assert.That(state).IsNull();
        await Assert.That(reason).Contains("failed");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAfterCancellation_MultipleInstructionPointers(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // Split, then cancel at the parent's next step: the child is
        // the next IP to execute and heads the captured order.
        const string source = "t12+@";
        var context = new FungeContext(
            FungeParser.Parse(source, CancellationToken), Options());
        var processor = new FungeProcessor(context);
        using var cancellation = new CancellationTokenSource();
        var steps = 0;
        await foreach (var ev in processor.RunAsyncEnumerable(
            emitStepEvents: true, cancellationToken: cancellation.Token))
        {
            if (ev is StepEvent && ++steps == 2)
                await cancellation.CancelAsync();
        }
        var capturedOk = processor.TryCaptureExecutionState(
            out var captured, out var reason);
        await Assert.That(reason).IsNull();
        await Assert.That(capturedOk).IsTrue();
        await Assert.That(captured!.InstructionPointers.Count).IsEqualTo(2);
        await Assert.That(captured.InstructionPointers[0].Id).IsEqualTo(1);

        var boundary = await RunPaused(
            CancellationToken, source, pauseAfterSteps: 3);
        await Assert.That(boundary.Captured).IsNotNull();
    }

    sealed class LifecycleStateFingerprint
        : IFingerprint, IFingerprintStateCapture, IFungeInstructionPointerLifecycle
    {
        public int Handprint => FingerprintHandprint.Compute("LIFE");
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions =>
            new Dictionary<char, FingerprintInstructionDefinition>();
        public bool TryCaptureState(out IReadOnlyList<FingerprintStateEntry> entries)
        {
            entries =
            [
                new FingerprintStateEntry(0, [1]),
                new FingerprintStateEntry(1, [1]),
            ];
            return true;
        }
        public void RestoreState(IReadOnlyList<FingerprintStateEntry> entries)
        {
        }
        public void OnInstructionPointerCloned(int parentInstructionPointerId, int childInstructionPointerId)
        {
        }
        public void OnInstructionPointerTerminated(int instructionPointerId)
        {
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Capture_EmptySemanticsAndStoppedIpState(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var paused = await RunPaused(
            CancellationToken, "\"EDOM\"4($$\"EDOM\"4)1.@", pauseAfterSteps: 19,
            fingerprints: [new ModeFingerprint()]);
        var semantics = paused.Captured!.InstructionPointers[0].Semantics;
        await Assert.That(semantics.Count).IsEqualTo(0);

        var stopped = await RunPaused(
            CancellationToken, "t@", pauseAfterSteps: 3,
            fingerprints: [new LifecycleStateFingerprint()]);
        var entries = stopped.Captured!.FingerprintStates[0].Entries;
        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That(entries[0].Key).IsEqualTo(0);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureAtWaitingInput_SecondInstructionPointer(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var ip = new FungeInstructionPointerState(
            0, new FungeVector(0, 0, 0), FungeVector.East, new FungeVector(0, 0, 0),
            false, false, false, false, false, [[]], []);
        var state = new FungeExecutionState(
            Steps: 0, NextInstructionPointerId: 2, Quit: false, ExitCode: 0,
            RandomSeed: 1, RandomDraws: 0,
            InstructionPointers:
            [
                ip,
                ip with { Id = 1, Position = new FungeVector(2, 0, 0) },
            ],
            SpaceChanges: [], HasSpaceBounds: true,
            SpaceMin: new FungeVector(0, 0, 0), SpaceMax: new FungeVector(3, 0, 0),
            FingerprintStates: []);
        var waiting = await RunPaused(
            CancellationToken, ">>~@", pauseAfterSteps: 100, resume: state);
        await Assert.That(waiting.Captured).IsNotNull();
        await Assert.That(waiting.Captured!.InstructionPointers[0].Id).IsEqualTo(1);
    }
}
