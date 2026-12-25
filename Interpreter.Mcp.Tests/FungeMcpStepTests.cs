namespace Esolang.Funge.Interpreter.Mcp.Tests;

public class FungeMcpStepTests
{
    [Test]
    public async Task StepAsync_PausedAtRequestedSteps_ReportsState()
    {
        var result = await FungeMcpTools.StepAsync("12+.@", steps: 2);

        await Assert.That(result.Status).IsEqualTo("paused");
        await Assert.That(result.Steps).IsEqualTo(2);
        await Assert.That(result.RequestedSteps).IsEqualTo(2);
        await Assert.That(result.OutputText).IsEqualTo(string.Empty);
        await Assert.That(result.ExitCode).IsNull();
        await Assert.That(result.WaitingForInput).IsNull();
        await Assert.That(result.Error).IsNull();

        var state = result.State!;
        await Assert.That(state.LastStep!.Cell).IsEqualTo('2');
        await Assert.That(state.LastStep.CellChar).IsEqualTo("2");
        await Assert.That(state.LastStep.Position.X).IsEqualTo(1);
        await Assert.That(state.InstructionPointerCount).IsEqualTo(1);
        var ip = state.InstructionPointers[0];
        // Position is the boundary after the completed step, before
        // advancing to the next cell.
        await Assert.That(ip.Position.X).IsEqualTo(1);
        await Assert.That(ip.Delta.X).IsEqualTo(1);
        await Assert.That(ip.StackStack.Length).IsEqualTo(1);
        await Assert.That(ip.StackStack[0]).IsEquivalentTo([1, 2]);
        await Assert.That(ip.StackDepths).IsEquivalentTo([2]);
        await Assert.That(ip.StackCount).IsEqualTo(1);
        await Assert.That(ip.StackTruncated).IsFalse();
        await Assert.That(state.SpaceChangeCount).IsEqualTo(0);
        await Assert.That(state.WaitingForInput.Length).IsEqualTo(0);
    }

    [Test]
    public async Task StepAsync_ZeroSteps_ObservesInitialState()
    {
        var result = await FungeMcpTools.StepAsync("12+.@", steps: 0);

        await Assert.That(result.Status).IsEqualTo("paused");
        await Assert.That(result.Steps).IsEqualTo(0);
        await Assert.That(result.RequestedSteps).IsEqualTo(0);
        var state = result.State!;
        await Assert.That(state.LastStep).IsNull();
        var ip = state.InstructionPointers[0];
        await Assert.That(ip.Id).IsEqualTo(0);
        await Assert.That(ip.Position.X).IsEqualTo(0);
        await Assert.That(ip.Delta.X).IsEqualTo(1);
        await Assert.That(ip.StackStack[0].Length).IsEqualTo(0);
        await Assert.That(state.SpaceChanges.Length).IsEqualTo(0);
    }

    [Test]
    public async Task StepAsync_CompletedBeforeRequestedSteps_ReportsExitCode()
    {
        var result = await FungeMcpTools.StepAsync("7q", steps: 10);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.Steps).IsEqualTo(2);
        await Assert.That(result.ExitCode).IsEqualTo(7);
        // The quitting instruction pointer remains listed.
        await Assert.That(result.State!.InstructionPointerCount).IsEqualTo(1);
    }

    [Test]
    public async Task StepAsync_EndingExactlyAtRequestedSteps_IsPaused()
    {
        var paused = await FungeMcpTools.StepAsync("7q", steps: 2);
        await Assert.That(paused.Status).IsEqualTo("paused");
        await Assert.That(paused.ExitCode).IsNull();

        var completed = await FungeMcpTools.StepAsync("7q", steps: 3);
        await Assert.That(completed.Status).IsEqualTo("completed");
        await Assert.That(completed.ExitCode).IsEqualTo(7);
    }

    [Test]
    public async Task StepAsync_DefaultSteps_AndCapClamping()
    {
        var result = await FungeMcpTools.StepAsync("@");
        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.RequestedSteps).IsEqualTo(FungeMcpTools.DefaultSteps);
        // The stopped instruction pointer is removed after its step.
        await Assert.That(result.State!.InstructionPointerCount).IsEqualTo(0);

        var capped = await FungeMcpTools.StepAsync("@", steps: long.MaxValue);
        await Assert.That(capped.RequestedSteps).IsEqualTo(FungeMcpTools.MaxStepsCap);
    }

    [Test]
    public async Task StepAsync_WaitingForCharInput_ThenAppendAndComplete()
    {
        var waiting = await FungeMcpTools.StepAsync("~,@", steps: 10);

        await Assert.That(waiting.Status).IsEqualTo("waiting_input");
        await Assert.That(waiting.Steps).IsEqualTo(0);
        await Assert.That(waiting.InputConsumed).IsEqualTo(0);
        await Assert.That(waiting.WaitingForInput!.Kind).IsEqualTo("char");
        await Assert.That(waiting.WaitingForInput.Cell).IsEqualTo('~');
        await Assert.That(waiting.WaitingForInput.CellChar).IsEqualTo("~");
        await Assert.That(waiting.WaitingForInput.Position!.X).IsEqualTo(0);
        await Assert.That(waiting.State!.WaitingForInput.Length).IsEqualTo(1);
        await Assert.That(waiting.State.WaitingForInput[0].MayWaitForInput).IsTrue();

        var completed = await FungeMcpTools.StepAsync("~,@", input: "Z", steps: 10);
        await Assert.That(completed.Status).IsEqualTo("completed");
        await Assert.That(completed.OutputText).IsEqualTo("Z");
        await Assert.That(completed.InputConsumed).IsEqualTo(1);
    }

    [Test]
    public async Task StepAsync_CharInputClosedAtEof_Reflects()
    {
        var result = await FungeMcpTools.StepAsync("~,@", steps: 10, inputClosed: true);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task StepAsync_WaitingForIntInput_PartialLineNotConsumed()
    {
        var waiting = await FungeMcpTools.StepAsync("&.@", input: "12", steps: 10);

        await Assert.That(waiting.Status).IsEqualTo("waiting_input");
        await Assert.That(waiting.WaitingForInput!.Kind).IsEqualTo("int");
        await Assert.That(waiting.WaitingForInput.Cell).IsEqualTo('&');
        await Assert.That(waiting.InputConsumed).IsEqualTo(0);

        var completed = await FungeMcpTools.StepAsync("&.@", input: "12\n", steps: 10);
        await Assert.That(completed.Status).IsEqualTo("completed");
        await Assert.That(completed.OutputText).IsEqualTo("12 ");
        await Assert.That(completed.InputConsumed).IsEqualTo(3);

        var closedPartial = await FungeMcpTools.StepAsync(
            "&.@", input: "12", steps: 10, inputClosed: true);
        await Assert.That(closedPartial.Status).IsEqualTo("completed");
        await Assert.That(closedPartial.OutputText).IsEqualTo("12 ");
    }

    [Test]
    public async Task StepAsync_WaitingForIntInput_NoInput()
    {
        var waiting = await FungeMcpTools.StepAsync("&.@", steps: 10);

        await Assert.That(waiting.Status).IsEqualTo("waiting_input");
        await Assert.That(waiting.WaitingForInput!.Kind).IsEqualTo("int");
        await Assert.That(waiting.InputConsumed).IsEqualTo(0);
    }

    [Test]
    public async Task StepAsync_IntInputClosedAtEof_Reflects()
    {
        var result = await FungeMcpTools.StepAsync("&.@", steps: 10, inputClosed: true);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task StepAsync_UnparsableIntInput_IsConsumedAndReflects()
    {
        var result = await FungeMcpTools.StepAsync("&.@", input: "x\n", steps: 10);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.InputConsumed).IsEqualTo(2);
        await Assert.That(result.OutputText).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task StepAsync_WaitingForLineInput_Base()
    {
        var waiting = await FungeMcpTools.StepAsync(
            "\"ESAB\"4(2I.@", input: "101", fingerprints: ["BASE"], steps: 100);

        await Assert.That(waiting.Status).IsEqualTo("waiting_input");
        await Assert.That(waiting.WaitingForInput!.Kind).IsEqualTo("line");
        await Assert.That(waiting.WaitingForInput.Cell).IsEqualTo('I');
        await Assert.That(waiting.State!.WaitingForInput[0].IsFingerprint).IsTrue();
        await Assert.That(waiting.State.InstructionPointers[0].Semantics).Contains("I");

        var completed = await FungeMcpTools.StepAsync(
            "\"ESAB\"4(2I.@", input: "101\n", fingerprints: ["BASE"], steps: 100);
        await Assert.That(completed.Status).IsEqualTo("completed");
        await Assert.That(completed.OutputText).IsEqualTo("5 ");

        var closedPartial = await FungeMcpTools.StepAsync(
            "\"ESAB\"4(2I.@", input: "101", fingerprints: ["BASE"], steps: 100,
            inputClosed: true);
        await Assert.That(closedPartial.Status).IsEqualTo("completed");
        await Assert.That(closedPartial.OutputText).IsEqualTo("5 ");
    }

    [Test]
    public async Task StepAsync_WaitingForLineInput_Strn()
    {
        var waiting = await FungeMcpTools.StepAsync(
            "\"NRTS\"4(I@", fingerprints: ["STRN"], steps: 100);

        await Assert.That(waiting.Status).IsEqualTo("waiting_input");
        await Assert.That(waiting.WaitingForInput!.Kind).IsEqualTo("line");
        await Assert.That(waiting.WaitingForInput.Cell).IsEqualTo('I');
    }

    [Test]
    public async Task StepAsync_LineInputClosedAtEof_Reflects()
    {
        var result = await FungeMcpTools.StepAsync(
            "\"ESAB\"4(2#@I", fingerprints: ["BASE"], steps: 100, inputClosed: true);

        await Assert.That(result.Status).IsEqualTo("completed");
    }

    [Test]
    public async Task StepAsync_OutputLimit_RollsBackIncompleteStepOutput()
    {
        // The first . completes with "1 " (2 bytes). The second . would
        // exceed the limit, so its output is not reported and its step
        // is not counted.
        var result = await FungeMcpTools.StepAsync("1.1.@", steps: 10, maxOutputBytes: 2);

        await Assert.That(result.Status).IsEqualTo("output_limit");
        await Assert.That(result.OutputText).IsEqualTo("1 ");
        await Assert.That(result.Steps).IsEqualTo(3);
        await Assert.That(result.Truncated).IsTrue();
        await Assert.That(result.State).IsNotNull();
    }

    [Test]
    public async Task StepAsync_OutputLimit_WithinMultiEventStep()
    {
        // . yields the integer and then the trailing space as separate
        // events; only the integer fits, so the whole step's output is
        // rolled back.
        var result = await FungeMcpTools.StepAsync("1.@", steps: 10, maxOutputBytes: 1);

        await Assert.That(result.Status).IsEqualTo("output_limit");
        await Assert.That(result.OutputText).IsEqualTo(string.Empty);
        await Assert.That(result.Steps).IsEqualTo(1);
        await Assert.That(result.Truncated).IsTrue();
    }

    [Test]
    public async Task StepAsync_StringOutput_Completes()
    {
        var result = await FungeMcpTools.StepAsync(
            "\"ESAB\"4(5B@", fingerprints: ["BASE"], steps: 100);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo("101");
    }

    [Test]
    public async Task StepAsync_SpaceChanges_Reported()
    {
        // Writes '@' (64) over the first cell.
        var result = await FungeMcpTools.StepAsync("88*000p@", steps: 7);

        await Assert.That(result.Status).IsEqualTo("paused");
        var state = result.State!;
        await Assert.That(state.SpaceChangeCount).IsEqualTo(1);
        await Assert.That(state.SpaceChanges[0].Position.X).IsEqualTo(0);
        await Assert.That(state.SpaceChanges[0].Cell).IsEqualTo(64);
        await Assert.That(state.SpaceChanges[0].CellChar).IsEqualTo("@");
    }

    [Test]
    public async Task StepAsync_NonPrintableCells_HaveNullCellChar()
    {
        // Writes 0 at (5,0), then executes it.
        var result = await FungeMcpTools.StepAsync("0500p  @", steps: 6);

        await Assert.That(result.Status).IsEqualTo("paused");
        await Assert.That(result.State!.LastStep!.Cell).IsEqualTo(0);
        await Assert.That(result.State.LastStep.CellChar).IsNull();
        await Assert.That(result.State.SpaceChanges[0].Cell).IsEqualTo(0);
        await Assert.That(result.State.SpaceChanges[0].CellChar).IsNull();
    }

    [Test]
    public async Task StepAsync_Split_ReportsBothInstructionPointers()
    {
        var result = await FungeMcpTools.StepAsync("t@", steps: 1);

        await Assert.That(result.Status).IsEqualTo("paused");
        var state = result.State!;
        await Assert.That(state.InstructionPointerCount).IsEqualTo(2);
        await Assert.That(state.InstructionPointers[0].Position.X).IsEqualTo(0);
        // The child starts moving from the t cell in its reflected
        // direction, wrapping to the @ cell.
        await Assert.That(state.InstructionPointers[1].Delta.X).IsEqualTo(-1);
        await Assert.That(state.InstructionPointers[1].Position.X).IsEqualTo(1);
    }

    [Test]
    public async Task StepAsync_ModeAndSemantics_Reported()
    {
        var result = await FungeMcpTools.StepAsync(
            "\"EDOM\"4(H@", fingerprints: ["MODE"], steps: 9);

        await Assert.That(result.Status).IsEqualTo("paused");
        var ip = result.State!.InstructionPointers[0];
        await Assert.That(ip.Modes).IsEquivalentTo(["hover"]);
        await Assert.That(ip.Semantics).Contains("H");
        await Assert.That(result.State.LastStep!.IsFingerprint).IsTrue();
    }

    [Test]
    public async Task StepAsync_StringMode_Reported()
    {
        var result = await FungeMcpTools.StepAsync("\"ab\"@", steps: 2);

        await Assert.That(result.Status).IsEqualTo("paused");
        var ip = result.State!.InstructionPointers[0];
        await Assert.That(ip.StringMode).IsTrue();
        await Assert.That(ip.StackStack[0]).IsEquivalentTo([(int)'a']);
    }

    [Test]
    public async Task StepAsync_InvalidRequests()
    {
        var negative = await FungeMcpTools.StepAsync("@", steps: -1);
        await Assert.That(negative.Status).IsEqualTo("invalid_request");
        await Assert.That(negative.RequestedSteps).IsEqualTo(0);
        await Assert.That(negative.State).IsNull();

        var blocked = await FungeMcpTools.StepAsync("@", fingerprints: ["FILE"], steps: 5);
        await Assert.That(blocked.Status).IsEqualTo("invalid_request");
        await Assert.That(blocked.RequestedSteps).IsEqualTo(5);
        await Assert.That(blocked.State).IsNull();

        var empty = await FungeMcpTools.StepAsync(string.Empty, steps: 5);
        await Assert.That(empty.Status).IsEqualTo("invalid_request");

        var badTimeout = await FungeMcpTools.StepAsync("@", steps: 5, timeoutMs: 0);
        await Assert.That(badTimeout.Status).IsEqualTo("invalid_request");
    }

    [Test]
    public async Task StepAsync_GatedInstruction_ReflectsWithWarning()
    {
        // '=' reflects west onto '0', then wraps to '@': the run
        // completes and the disabled gate is reported as a warning.
        var result = await FungeMcpTools.StepAsync("0=@", steps: 10);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.Steps).IsEqualTo(4);
        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.State).IsNotNull();
        await Assert.That(result.Error).IsNull();
        await Assert.That(result.Warnings.Length).IsEqualTo(1);
        await Assert.That(result.Warnings[0].Code)
            .IsEqualTo("SystemExecutionDisabled");
    }

    [Test]
    public async Task StepAsync_GatedReflectPaused_WarningTokenAndCleanResume()
    {
        // Pause right after the reflected '=' step: the warning is
        // reported, the token carries no enabled gates, and resuming
        // (west through '.+21' to '@') hits no gate and warns no more.
        var paused = await FungeMcpTools.StepAsync("=@12+.", steps: 1);
        await Assert.That(paused.Status).IsEqualTo("paused");
        await Assert.That(paused.Warnings.Length).IsEqualTo(1);
        await Assert.That(paused.Warnings[0].Code)
            .IsEqualTo("SystemExecutionDisabled");
        await Assert.That(paused.StateToken).IsNotNull();
        var (decoded, _) = Processor.FungeStateTokenCodec.Decode(
            paused.StateToken!, default);
        await Assert.That(decoded.Gates.AnyEnabled).IsFalse();

        var resumed = await FungeMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 100);
        await Assert.That(resumed.Status).IsEqualTo("completed");
        await Assert.That(resumed.Warnings.Length).IsEqualTo(0);
    }

    [Test]
    public async Task StepAsync_ResourceLimit_IsRuntimeErrorWithState()
    {
        // { with a huge negative count is rejected by the
        // per-instruction limit immediately.
        var result = await FungeMcpTools.StepAsync(
            "999999999********5*0-{", steps: 100, timeoutMs: 30_000);

        await Assert.That(result.Status).IsEqualTo("runtime_error");
        await Assert.That(result.Error).Contains("Resource limit");
        await Assert.That(result.ExitCode).IsNull();
        await Assert.That(result.State).IsNotNull();
        await Assert.That(result.StateToken).IsNull();
        await Assert.That(result.StateTokenUnavailableReason).IsNotNull();
        await Assert.That(result.Warnings.Length).IsEqualTo(0);
    }

    [Test]
    public async Task StepAsync_InfiniteLoop_TimesOutWithState()
    {
        // Real timeout by design: the program never terminates, so
        // the timer must fire and the outcome does not depend on
        // execution speed; token issuance at the cancelled boundary
        // is what is being verified.
        var result = await FungeMcpTools.StepAsync(
            ">", steps: FungeMcpTools.MaxStepsCap, timeoutMs: 100);

        await Assert.That(result.Status).IsEqualTo("timeout");
        await Assert.That(result.Steps).IsGreaterThan(0);
        await Assert.That(result.State).IsNotNull();
        await Assert.That(result.Error).Contains("100");
    }

    [Test]
    public async Task StepCore_PreCancelledTimeoutToken_ReportsTimeoutWithoutState()
    {
        using var timeout = new CancellationTokenSource();
        await timeout.CancelAsync();

        var result = await FungeMcpTools.StepCore(
            "@",
            string.Empty,
            [],
            requestedSteps: 10,
            inputClosed: false,
            timeoutMs: 1234,
            maxOutputBytes: 1024,
            cancellationToken: CancellationToken.None,
            timeoutToken: timeout.Token);

        await Assert.That(result.Status).IsEqualTo("timeout");
        await Assert.That(result.State).IsNull();
        await Assert.That(result.Error).Contains("1234");
    }

    [Test]
    public async Task StepAsync_PreCancelledHostToken_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            async () => await FungeMcpTools.StepAsync(
                "@", steps: 10, cancellationToken: cancellation.Token));
    }

    [Test]
    public async Task StepAsync_HostCancellationDuringRun_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        var stepTask = FungeMcpTools.StepAsync(
            ">", steps: FungeMcpTools.MaxStepsCap, timeoutMs: 30_000,
            cancellationToken: cancellation.Token);
        await Task.Delay(100);
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await stepTask);
    }

    // A fingerprint whose descriptor declares no input effect but whose
    // handler reads a line anyway: the processor does not publish a
    // waiting step for it, and output produced before the input wait
    // in the same step must not be reported.
    sealed class UndeclaredInputFingerprint : IFingerprint
    {
        public int Handprint => FingerprintHandprint.Compute("FAKE");
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions =>
            new Dictionary<char, FingerprintInstructionDefinition>
            {
                ['A'] = new(
                    static async ctx =>
                    {
                        if (ctx is IFungeOutputContext output)
                            await output.WriteStringAsync("X");
                        if (ctx is IFungeInputContext input)
                            await input.ReadLineAsync();
                    },
                    new FingerprintInstructionDescriptor([])),
            };
    }

    [Test]
    public async Task StepCore_UndeclaredInputWait_ReportsKindWithoutInstruction()
    {
        var result = await FungeMcpTools.StepCore(
            "\"EKAF\"4(A@",
            string.Empty,
            [new UndeclaredInputFingerprint()],
            requestedSteps: 100,
            inputClosed: false,
            timeoutMs: 5000,
            maxOutputBytes: 1024,
            cancellationToken: CancellationToken.None,
            timeoutToken: CancellationToken.None);

        await Assert.That(result.Status).IsEqualTo("waiting_input");
        await Assert.That(result.WaitingForInput!.Kind).IsEqualTo("line");
        await Assert.That(result.WaitingForInput.InstructionPointerId).IsNull();
        await Assert.That(result.WaitingForInput.Cell).IsNull();
        await Assert.That(result.WaitingForInput.Position).IsNull();
        // Output of the incomplete step is rolled back.
        await Assert.That(result.OutputText).IsEqualTo(string.Empty);
    }
}
