using Esolang.Funge.Interpreter.Step;
using Esolang.Funge.Parser;
using Esolang.Funge.Processor;

namespace Esolang.Funge.Interpreter.Mcp.Tests;

/// <summary>
/// State token round trips through <c>funge_step</c> and <c>funge_run</c>: issuance,
/// incremental resume, hash-only tokens, and rejection of tampered,
/// foreign, and mismatched tokens.
/// </summary>
public class FungeMcpStateTokenTests
{
    [Test]
    public async Task Step_IssueToken_ResumeToCompletion()
    {
        var paused = await FungeMcpTools.StepAsync("12+34+*.@", steps: 3);
        await Assert.That(paused.Status).IsEqualTo("paused");
        await Assert.That(paused.StateToken).IsNotNull();
        await Assert.That(paused.StateTokenUnavailableReason).IsNull();

        var resumed = await FungeMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 100);
        await Assert.That(resumed.Status).IsEqualTo("completed");
        await Assert.That(resumed.Steps).IsEqualTo(9);
        await Assert.That(resumed.RequestedSteps).IsEqualTo(103);
        await Assert.That(resumed.OutputText).IsEqualTo("21 ");
        await Assert.That(resumed.ExitCode).IsEqualTo(0);
        await Assert.That(resumed.StateToken).IsNull();
        await Assert.That(resumed.StateTokenUnavailableReason).IsNull();
    }

    [Test]
    public async Task Step_Resume_OutputIsIncremental_StepsCumulative()
    {
        var first = await FungeMcpTools.StepAsync("1.2.3.@", steps: 2);
        await Assert.That(first.OutputText).IsEqualTo("1 ");
        var second = await FungeMcpTools.StepAsync(
            state: first.StateToken, advanceSteps: 2);
        await Assert.That(second.Status).IsEqualTo("paused");
        await Assert.That(second.OutputText).IsEqualTo("2 ");
        await Assert.That(second.Steps).IsEqualTo(4);
        var third = await FungeMcpTools.StepAsync(
            state: second.StateToken, advanceSteps: 100);
        await Assert.That(third.Status).IsEqualTo("completed");
        await Assert.That(third.OutputText).IsEqualTo("3 ");
    }

    [Test]
    public async Task Step_WaitingInput_TokenResumesWithAppendedInput()
    {
        var waiting = await FungeMcpTools.StepAsync("~,@", steps: 10);
        await Assert.That(waiting.Status).IsEqualTo("waiting_input");
        await Assert.That(waiting.StateToken).IsNotNull();

        var resumed = await FungeMcpTools.StepAsync(
            state: waiting.StateToken, input: "Z", advanceSteps: 10);
        await Assert.That(resumed.Status).IsEqualTo("completed");
        await Assert.That(resumed.OutputText).IsEqualTo("Z");
        await Assert.That(resumed.InputConsumed).IsEqualTo(1);
    }

    [Test]
    public async Task Step_WaitingInt_PartialLineCompletedOnResume()
    {
        var waiting = await FungeMcpTools.StepAsync("&.@", input: "12", steps: 10);
        await Assert.That(waiting.Status).IsEqualTo("waiting_input");
        await Assert.That(waiting.InputConsumed).IsEqualTo(0);

        // The partial line was supplied but not consumed, and the
        // token carries only the cumulative inputConsumed, so the
        // resume input starts at that offset: the unconsumed tail
        // ("12") is supplied again, completed to "123\n".
        var resumed = await FungeMcpTools.StepAsync(
            state: waiting.StateToken, input: "123\n", advanceSteps: 10);
        await Assert.That(resumed.Status).IsEqualTo("completed");
        await Assert.That(resumed.OutputText).IsEqualTo("123 ");
        await Assert.That(resumed.InputConsumed).IsEqualTo(4);
    }

    [Test]
    public async Task Step_HashOnlyToken_RequiresMatchingSource()
    {
        var paused = await FungeMcpTools.StepAsync(
            "12+@", steps: 1, includeStateSource: false);
        await Assert.That(paused.StateToken).IsNotNull();

        var missing = await FungeMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 10);
        await Assert.That(missing.Status).IsEqualTo("invalid_request");
        await Assert.That(missing.Error).Contains("source is required");

        var mismatched = await FungeMcpTools.StepAsync(
            source: "99+@", state: paused.StateToken, advanceSteps: 10);
        await Assert.That(mismatched.Status).IsEqualTo("invalid_request");
        await Assert.That(mismatched.Error).Contains("hash");

        var resumed = await FungeMcpTools.StepAsync(
            source: "12+@", state: paused.StateToken, advanceSteps: 10);
        await Assert.That(resumed.Status).IsEqualTo("completed");
    }

    [Test]
    public async Task Step_EmbeddedSource_MismatchRejected_MatchAccepted()
    {
        var paused = await FungeMcpTools.StepAsync("12+@", steps: 1);
        var mismatched = await FungeMcpTools.StepAsync(
            source: "99+@", state: paused.StateToken, advanceSteps: 10);
        await Assert.That(mismatched.Status).IsEqualTo("invalid_request");
        await Assert.That(mismatched.Error).Contains("does not match");

        var resumed = await FungeMcpTools.StepAsync(
            source: "12+@", state: paused.StateToken, advanceSteps: 10);
        await Assert.That(resumed.Status).IsEqualTo("completed");
    }

    [Test]
    public async Task Step_FingerprintsRestoredFromToken_MismatchRejected()
    {
        var paused = await FungeMcpTools.StepAsync(
            "\"EDOM\"4($$H1.@", steps: 11, fingerprints: ["MODE"]);
        await Assert.That(paused.StateToken).IsNotNull();

        var mismatched = await FungeMcpTools.StepAsync(
            state: paused.StateToken, fingerprints: ["BOOL"], advanceSteps: 10);
        await Assert.That(mismatched.Status).IsEqualTo("invalid_request");
        await Assert.That(mismatched.Error).Contains("fingerprints do not match");

        var blocked = await FungeMcpTools.StepAsync(
            state: paused.StateToken, fingerprints: ["FILE"], advanceSteps: 10);
        await Assert.That(blocked.Status).IsEqualTo("invalid_request");
        await Assert.That(blocked.Error).Contains("cannot be enabled");

        var resumed = await FungeMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 100);
        await Assert.That(resumed.Status).IsEqualTo("completed");
        await Assert.That(resumed.OutputText).IsEqualTo("1 ");
    }

    [Test]
    public async Task Step_StateAndStepsMutuallyExclusive()
    {
        var paused = await FungeMcpTools.StepAsync("12+@", steps: 1);
        var both = await FungeMcpTools.StepAsync(
            state: paused.StateToken, steps: 5);
        await Assert.That(both.Status).IsEqualTo("invalid_request");
        await Assert.That(both.Error).Contains("mutually exclusive");

        var advanceOnly = await FungeMcpTools.StepAsync(
            source: "12+@", advanceSteps: 5);
        await Assert.That(advanceOnly.Status).IsEqualTo("invalid_request");
        await Assert.That(advanceOnly.Error).Contains("advanceSteps requires state");

        var negative = await FungeMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: -1);
        await Assert.That(negative.Status).IsEqualTo("invalid_request");
    }

    [Test]
    public async Task Step_TamperedToken_Rejected()
    {
        var paused = await FungeMcpTools.StepAsync("12+34+*.@", steps: 3);
        var token = paused.StateToken!;
        // Flip a character in the middle (keeping it in the alphabet).
        var chars = token.ToCharArray();
        var middle = chars.Length / 2;
        chars[middle] = chars[middle] == '2' ? '3' : '2';
        var tampered = await FungeMcpTools.StepAsync(
            state: new string(chars), advanceSteps: 10);
        await Assert.That(tampered.Status).IsEqualTo("invalid_request");
        await Assert.That(tampered.Error).Contains("malformed or corrupted");

        var garbage = await FungeMcpTools.StepAsync(
            state: "not a token!!", advanceSteps: 10);
        await Assert.That(garbage.Status).IsEqualTo("invalid_request");

        var empty = await FungeMcpTools.StepAsync(state: "", advanceSteps: 10);
        await Assert.That(empty.Status).IsEqualTo("invalid_request");

        var truncated = await FungeMcpTools.StepAsync(
            state: token[..^3], advanceSteps: 10);
        await Assert.That(truncated.Status).IsEqualTo("invalid_request");
    }

    [Test]
    public async Task Step_AdvanceZero_ObservesTokenState()
    {
        var paused = await FungeMcpTools.StepAsync("12+@", steps: 2);
        var observed = await FungeMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 0);
        await Assert.That(observed.Status).IsEqualTo("paused");
        await Assert.That(observed.Steps).IsEqualTo(2);
        await Assert.That(observed.RequestedSteps).IsEqualTo(2);
        await Assert.That(observed.StateToken).IsNotNull();
        await Assert.That(observed.State!.InstructionPointerCount).IsEqualTo(1);
        // Position is the next cell to execute.
        await Assert.That(observed.State.InstructionPointers[0].Position.X).IsEqualTo(2);
        await Assert.That(observed.State.InstructionPointers[0].StackStack[0])
            .IsEquivalentTo([1, 2]);
    }

    [Test]
    public async Task Step_RandomContinuityAcrossToken()
    {
        const string source = "\"DNAR\"4($$66*SaI.aI.aI.aI.@";
        var direct = await FungeMcpTools.StepAsync(
            source, steps: 1000, fingerprints: ["RAND"]);
        await Assert.That(direct.Status).IsEqualTo("completed");

        var paused = await FungeMcpTools.StepAsync(
            source, steps: 16, fingerprints: ["RAND"]);
        await Assert.That(paused.StateToken).IsNotNull();
        var resumed = await FungeMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 1000);
        await Assert.That(resumed.Status).IsEqualTo("completed");
        await Assert.That(paused.OutputText + resumed.OutputText)
            .IsEqualTo(direct.OutputText);
    }

    [Test]
    public async Task Step_CompletedExactlyAtPause_ResumeCompletes()
    {
        var paused = await FungeMcpTools.StepAsync("7q", steps: 2);
        await Assert.That(paused.Status).IsEqualTo("paused");
        await Assert.That(paused.StateToken).IsNotNull();
        var resumed = await FungeMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 1);
        await Assert.That(resumed.Status).IsEqualTo("completed");
        await Assert.That(resumed.ExitCode).IsEqualTo(7);
    }

    [Test]
    public async Task Step_OutputLimitNoToken_GatedReflectsWithWarning()
    {
        var limited = await FungeMcpTools.StepAsync(
            "99*67*+.@", steps: 100, maxOutputBytes: 2);
        await Assert.That(limited.Status).IsEqualTo("output_limit");
        await Assert.That(limited.StateToken).IsNull();
        await Assert.That(limited.StateTokenUnavailableReason).IsNotNull();
        await Assert.That(limited.Warnings.Length).IsEqualTo(0);

        // A disabled gate reflects instead of failing the run, and
        // warns once in the result warnings field.
        var gated = await FungeMcpTools.StepAsync("3k=@", steps: 10);
        await Assert.That(gated.Status).IsEqualTo("completed");
        await Assert.That(gated.ExitCode).IsEqualTo(0);
        await Assert.That(gated.StateToken).IsNull();
        await Assert.That(gated.Warnings.Length).IsEqualTo(1);
        await Assert.That(gated.Warnings[0].Code)
            .IsEqualTo("SystemExecutionDisabled");
        await Assert.That(gated.Warnings[0].Message)
            .Contains("--allow-system-execution");
    }

    [Test]
    public async Task Step_PausedInsideK_NoTokenWithReason()
    {
        var paused = await FungeMcpTools.StepAsync("31k1.@", steps: 3);
        await Assert.That(paused.Status).IsEqualTo("paused");
        await Assert.That(paused.StateToken).IsNull();
        await Assert.That(paused.StateTokenUnavailableReason).Contains("nested k");
    }

    [Test]
    public async Task Step_Timeout_IssuesToken_ResumeContinues()
    {
        // Real timeout by design: the program never terminates, so
        // the timer must fire and the outcome does not depend on
        // execution speed; token issuance at the cancelled boundary
        // is what is being verified.
        var timedOut = await FungeMcpTools.StepAsync(
            ">v\n^<", steps: FungeMcpTools.MaxStepsCap, timeoutMs: 200);
        await Assert.That(timedOut.Status).IsEqualTo("timeout");
        await Assert.That(timedOut.StateToken).IsNotNull();

        var resumed = await FungeMcpTools.StepAsync(
            state: timedOut.StateToken, advanceSteps: 10);
        await Assert.That(resumed.Status).IsEqualTo("paused");
        await Assert.That(resumed.Steps).IsEqualTo(timedOut.Steps + 10);
    }

    [Test]
    public async Task Step_CraftedTokenWithBlockedFingerprint_Rejected()
    {
        // A token naming FILE in its fingerprint list is rejected by
        // the allowlist even though its format is valid.
        var data = new FungeStateTokenData(
            "@", null, ["FILE"], 0, 0, false, FungeStateTokenGates.None, InitialExecutionState());
        var token = FungeStateTokenCodec.Encode(data, includeSource: true, default);
        var result = await FungeMcpTools.StepAsync(state: token, advanceSteps: 1);
        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error).Contains("cannot be enabled");
    }

    [Test]
    public async Task Step_CraftedTokenWithFileSemantics_Rejected()
    {
        // Semantics referencing FILE while only MODE is enabled cannot
        // be restored: the allowlist is re-applied on restore.
        var ip = new FungeInstructionPointerState(
            0, new FungeVector(0, 0, 0), FungeVector.East, new FungeVector(0, 0, 0),
            false, false, false, false, false,
            [[]],
            [new FungeSemanticsStack('A',
                [new FungeSemanticsInstruction(
                    FingerprintHandprint.Compute("FILE"), 'A')])]);
        var state = InitialExecutionState() with { InstructionPointers = [ip] };
        var data = new FungeStateTokenData("@", null, ["MODE"], 0, 0, false, FungeStateTokenGates.None, state);
        var token = FungeStateTokenCodec.Encode(data, includeSource: true, default);
        var result = await FungeMcpTools.StepAsync(state: token, advanceSteps: 1);
        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error).Contains("cannot be restored");
    }

    static FungeExecutionState InitialExecutionState()
        => new(
            Steps: 0,
            NextInstructionPointerId: 1,
            Quit: false,
            ExitCode: 0,
            RandomSeed: 1,
            RandomDraws: 0,
            InstructionPointers:
            [
                new FungeInstructionPointerState(
                    0, new FungeVector(0, 0, 0), FungeVector.East,
                    new FungeVector(0, 0, 0),
                    false, false, false, false, false, [[]], []),
            ],
            SpaceChanges: [],
            HasSpaceBounds: true,
            SpaceMin: new FungeVector(0, 0, 0),
            SpaceMax: new FungeVector(0, 0, 0),
            FingerprintStates: []);

    [Test]
    public async Task Step_RoundTripsLargeAndIncompressibleStates()
    {
        // Repetitive source: Brotli territory.
        var repetitive = new string('>', 50_000) + "@";
        var paused = await FungeMcpTools.StepAsync(repetitive, steps: 10);
        await Assert.That(paused.StateToken).IsNotNull();
        await Assert.That(paused.StateToken!.Length).IsLessThan(5_000);
        var resumed = await FungeMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 5);
        await Assert.That(resumed.Status).IsEqualTo("paused");
        await Assert.That(resumed.Steps).IsEqualTo(15);

        // Incompressible source: falls back to the smallest encoding.
        var random = new Random(42);
        var chars = new char[5_000];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = (char)random.Next(33, 127);
        chars[0] = '>';
        var source = new string(chars);
        var pausedRandom = await FungeMcpTools.StepAsync(source, steps: 1);
        await Assert.That(pausedRandom.StateToken).IsNotNull();
        var resumedRandom = await FungeMcpTools.StepAsync(
            state: pausedRandom.StateToken, advanceSteps: 1);
        await Assert.That(resumedRandom.Status).IsEqualTo("paused");
    }

    [Test]
    public async Task Step_Resume_SwitchIncludeStateSource()
    {
        var paused = await FungeMcpTools.StepAsync(
            "123.@", steps: 1, includeStateSource: false);
        var resumed = await FungeMcpTools.StepAsync(
            source: "123.@", state: paused.StateToken, advanceSteps: 1,
            includeStateSource: true);
        await Assert.That(resumed.Status).IsEqualTo("paused");
        // The new token embeds the source again.
        var completed = await FungeMcpTools.StepAsync(
            state: resumed.StateToken, advanceSteps: 100);
        await Assert.That(completed.Status).IsEqualTo("completed");
    }

    [Test]
    public async Task Step_Resume_MatchingFingerprintsAccepted_AdvanceClamped()
    {
        var paused = await FungeMcpTools.StepAsync(
            "\"EDOM\"4($$H1.@", steps: 11, fingerprints: ["mode"]);
        var resumed = await FungeMcpTools.StepAsync(
            state: paused.StateToken, fingerprints: ["MODE"],
            advanceSteps: long.MaxValue);
        await Assert.That(resumed.Status).IsEqualTo("completed");
        await Assert.That(resumed.RequestedSteps)
            .IsEqualTo(11 + FungeMcpTools.MaxStepsCap);
    }

    [Test]
    public async Task Step_WaitingLineToken_ResumeWithLine()
    {
        const string source = "\"ESAB\"4(2I.@";
        var waiting = await FungeMcpTools.StepAsync(
            source, steps: 100, fingerprints: ["BASE"]);
        await Assert.That(waiting.Status).IsEqualTo("waiting_input");
        await Assert.That(waiting.WaitingForInput!.Kind).IsEqualTo("line");
        await Assert.That(waiting.StateToken).IsNotNull();

        var resumed = await FungeMcpTools.StepAsync(
            state: waiting.StateToken, input: "101\n", advanceSteps: 100);
        await Assert.That(resumed.Status).IsEqualTo("completed");
        await Assert.That(resumed.OutputText).IsEqualTo("5 ");
    }

    [Test]
    public async Task Step_InvalidSourceWithState_RejectedBeforeDecode()
    {
        var result = await FungeMcpTools.StepAsync(
            source: "", state: "whatever", advanceSteps: 1);
        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error).Contains("source must not be empty");
    }

    [Test]
    public async Task Step_HugeCraftedToken_TimesOutDuringDecode()
    {
        // Pre-cancelling the timeout budget exercises the decode
        // timeout deterministically instead of racing a 1 ms timer
        // against base58 conversion of a maximum-length token.
        using var timeout = new CancellationTokenSource();
        await timeout.CancelAsync();
        var result = await FungeMcpTools.StepWithStateCore(
            new string('z', FungeStateTokenCodec.MaxTokenLength),
            source: null, input: string.Empty, fingerprints: null,
            advanceSteps: 1, inputClosed: null, timeoutMs: 1234,
            maxOutputBytes: 1024, includeStateSource: true,
            fingerprintState: null,
            cancellationToken: CancellationToken.None,
            timeoutTokenOverride: timeout.Token);
        await Assert.That(result.Status).IsEqualTo("timeout");
        await Assert.That(result.StateToken).IsNull();
        await Assert.That(result.StateTokenUnavailableReason).IsNotNull();
    }

    [Test]
    public async Task Step_CraftedTokenDuplicateIpIds_Rejected()
    {
        var ip = InitialExecutionState().InstructionPointers[0];
        var state = InitialExecutionState() with
        {
            InstructionPointers = [ip, ip],
            NextInstructionPointerId = 2,
        };
        var data = new FungeStateTokenData("@", null, [], 0, 0, false, FungeStateTokenGates.None, state);
        var token = FungeStateTokenCodec.Encode(data, includeSource: true, default);
        var result = await FungeMcpTools.StepAsync(state: token, advanceSteps: 1);
        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error).Contains("cannot be restored");
    }

    [Test]
    public async Task Step_CraftedTokenUnknownFingerprint_Rejected()
    {
        var data = new FungeStateTokenData(
            "@", null, ["NOPE"], 0, 0, false, FungeStateTokenGates.None, InitialExecutionState());
        var token = FungeStateTokenCodec.Encode(data, includeSource: true, default);
        var result = await FungeMcpTools.StepAsync(state: token, advanceSteps: 1);
        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error).Contains("not allowed");

        var paused = await FungeMcpTools.StepAsync("12+@", steps: 1);
        var supplied = await FungeMcpTools.StepAsync(
            state: paused.StateToken, fingerprints: ["NOPE"], advanceSteps: 1);
        await Assert.That(supplied.Status).IsEqualTo("invalid_request");
        await Assert.That(supplied.Error).Contains("unknown fingerprint");
    }

    [Test]
    public async Task Step_AdvanceZero_TruncatedDisplayState()
    {
        IReadOnlyList<int>[] stacks =
            [.. Enumerable.Range(0, 40)
                .Select(i => (IReadOnlyList<int>)[.. Enumerable.Range(0, i == 39 ? 300 : 1)])];
        var ip = new FungeInstructionPointerState(
            0, new FungeVector(1, 2, 0), FungeVector.East, new FungeVector(0, 0, 0),
            StringMode: true, HoverMode: true, InvertMode: true,
            QueueMode: true, SwitchMode: true,
            stacks,
            [new FungeSemanticsStack('H',
                [new FungeSemanticsInstruction(
                    FingerprintHandprint.Compute("MODE"), 'H')])]);
        var changes = Enumerable.Range(0, 300)
            .Select(i => new FungeSpaceChange(new FungeVector(i, 5, 0), 'X'))
            .ToArray();
        var state = InitialExecutionState() with
        {
            InstructionPointers = [ip],
            SpaceChanges = changes,
            SpaceMax = new FungeVector(299, 5, 0),
        };
        var data = new FungeStateTokenData("@", null, ["MODE"], 5, 0, false, FungeStateTokenGates.None, state);
        var token = FungeStateTokenCodec.Encode(data, includeSource: true, default);

        var observed = await FungeMcpTools.StepAsync(state: token, advanceSteps: 0);
        await Assert.That(observed.Status).IsEqualTo("paused");
        var display = observed.State!.InstructionPointers[0];
        await Assert.That(display.Modes).IsEquivalentTo(
            ["hover", "invert", "queue", "switch"]);
        await Assert.That(display.StackCount).IsEqualTo(40);
        await Assert.That(display.StackStack.Length).IsEqualTo(32);
        await Assert.That(display.StackTruncated).IsTrue();
        await Assert.That(display.Semantics).IsEquivalentTo(["H"]);
        await Assert.That(observed.State.SpaceChangeCount).IsEqualTo(300);
        await Assert.That(observed.State.SpaceChanges.Length).IsEqualTo(256);
    }



    [Test]
    public async Task Step_SourceRequiredWithoutState()
    {
        var result = await FungeMcpTools.StepAsync(steps: 1);
        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error).Contains("source is required");
        await Assert.That(FungeMcpTools.CreateFingerprint("NOPE")).IsNull();
    }

    [Test]
    public async Task Step_Timeout_LargeState_IssuesToken()
    {
        // Incompressible padding makes the token several KB, past the
        // base58 cancellation-check interval: issuance after the
        // execution timeout must still complete. Real timeout by
        // design: the loop never terminates, so the outcome does
        // not depend on execution speed.
        var random = new Random(11);
        var padding = new char[20_000];
        for (var i = 0; i < padding.Length; i++)
            padding[i] = (char)random.Next(33, 127);
        var source = ">v\n^<\n" + new string(padding);
        var timedOut = await FungeMcpTools.StepAsync(
            source, steps: FungeMcpTools.MaxStepsCap, timeoutMs: 200);
        await Assert.That(timedOut.Status).IsEqualTo("timeout");
        await Assert.That(timedOut.StateToken).IsNotNull();
        await Assert.That(timedOut.StateTokenUnavailableReason).IsNull();
        var resumed = await FungeMcpTools.StepAsync(
            state: timedOut.StateToken, advanceSteps: 4);
        await Assert.That(resumed.Steps).IsEqualTo(timedOut.Steps + 4);
    }

    [Test]
    public async Task Step_RestoreTimeout_NoToken_StepsPreserved()
    {
        // A pre-cancelled budget stops the resume before the state
        // is restored (the replay of a billion random draws honoring
        // cancellation is covered at the processor level), instead
        // of racing a 500 ms timer against that replay. The
        // cumulative step count is preserved and no token is issued.
        var state = InitialExecutionState() with { RandomDraws = 1_000_000_000 };
        var data = new FungeStateTokenData("@", null, [], 5, 0, false, FungeStateTokenGates.None, state);
        using var timeout = new CancellationTokenSource();
        await timeout.CancelAsync();
        var result = await FungeMcpTools.StepCore(
            "@", string.Empty, [], requestedSteps: 6, inputClosed: false,
            timeoutMs: 1234, maxOutputBytes: 1024,
            cancellationToken: CancellationToken.None,
            timeoutToken: timeout.Token, resume: data);
        await Assert.That(result.Status).IsEqualTo("timeout");
        await Assert.That(result.StateToken).IsNull();
        await Assert.That(result.Steps).IsEqualTo(5);
    }

    [Test]
    public async Task Step_EmptyEmbeddedSource_Rejected()
    {
        var data = new FungeStateTokenData(
            "", null, [], 0, 0, false, FungeStateTokenGates.None, InitialExecutionState());
        var token = FungeStateTokenCodec.Encode(data, includeSource: true, default);
        var result = await FungeMcpTools.StepAsync(state: token, advanceSteps: 1);
        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error).Contains("source is invalid");
    }

    // A fingerprint whose only instruction exhausts the timeout
    // budget from inside the handler and then emits output, so the
    // timeout surfaces mid-instruction deterministically, with no
    // timer racing the execution speed.
    sealed class CancellingFingerprint(CancellationTokenSource timeout)
        : IFingerprint
    {
        public int Handprint => FingerprintHandprint.Compute("CNCL");
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition>
            Instructions { get; } =
            new Dictionary<char, FingerprintInstructionDefinition>
            {
                ['A'] = new(async ctx =>
                {
                    await timeout.CancelAsync();
                    if (ctx is IFungeOutputContext output)
                        await output.WriteCharAsync('x');
                }),
            };
    }

    [Test]
    public async Task Step_Timeout_MidInstruction_NoTokenWithReason()
    {
        // The handler cancels the budget and emits output before
        // completing, so the engine stops at the output event
        // inside the fingerprint instruction, where capture
        // declines: no resumable state exists mid-instruction.
        using var timeout = new CancellationTokenSource();
        var result = await FungeMcpTools.StepCore(
            "\"LCNC\"4($$A@", string.Empty,
            [new CancellingFingerprint(timeout)],
            requestedSteps: 100, inputClosed: false,
            timeoutMs: 1234, maxOutputBytes: 1024,
            cancellationToken: CancellationToken.None,
            timeoutToken: timeout.Token);
        await Assert.That(result.Status).IsEqualTo("timeout");
        await Assert.That(result.StateToken).IsNull();
        await Assert.That(result.StateTokenUnavailableReason).IsNotNull();
    }

    [Test]
    public async Task Step_InputClosedStoredInToken()
    {
        var paused = await FungeMcpTools.StepAsync(
            "~,@", input: "A", steps: 1, inputClosed: true);
        await Assert.That(paused.Status).IsEqualTo("paused");
        await Assert.That(paused.StateToken).IsNotNull();

        var appended = await FungeMcpTools.StepAsync(
            state: paused.StateToken, input: "B", advanceSteps: 10);
        await Assert.That(appended.Status).IsEqualTo("invalid_request");
        await Assert.That(appended.Error).Contains("declared closed");

        var reopened = await FungeMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 10, inputClosed: false);
        await Assert.That(reopened.Status).IsEqualTo("invalid_request");
        await Assert.That(reopened.Error).Contains("cannot be reopened");

        var completed = await FungeMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 10);
        await Assert.That(completed.Status).IsEqualTo("completed");
        await Assert.That(completed.OutputText).IsEqualTo("A");
    }

    [Test]
    public async Task Step_TokenWithGatesEnabled_Rejected()
    {
        var data = new FungeStateTokenData(
            "@", null, [], 5, 3, false,
            new FungeStateTokenGates(true, false, false),
            InitialExecutionState());
        var token = FungeStateTokenCodec.Encode(data, includeSource: true, default);
        var result = await FungeMcpTools.StepAsync(state: token, advanceSteps: 1);
        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error).Contains("host-access gates");
        // Cumulative counters from the decoded token are reported.
        await Assert.That(result.Steps).IsEqualTo(5);
        await Assert.That(result.InputConsumed).IsEqualTo(3);
        await Assert.That(result.RequestedSteps).IsEqualTo(6);
    }

    [Test]
    public async Task Step_CliTokenIssuedWithoutGates_ResumesInMcp()
    {
        // A token issued by the CLI without --allow-* flags (same
        // shared engine, CLI policy, gates none) carries gt empty
        // and resumes in MCP instead of being rejected.
        var cliPolicy = new FungeHostPolicy(
            RejectEnabledGates: false,
            AllowedFingerprintNames: null,
            FingerprintNotAllowedError: null,
            MaxStackCells: null,
            MaxSpaceCells: null,
            MaxInstructionPointers: null,
            MaxCellsPerInstruction: null,
            MaxFingerprintStateEntries: 1024,
            MaxFingerprintStateValueLength: 16_777_216,
            MaxFingerprintStateTotalLength: 67_108_864,
            MaxFingerprintStateEntryCount: 1_000_000,
            MaxFingerprintStateValueCount: 16_000_000);
        var paused = await FungeStepEngine.StepAsync(
            new FungeExecutionRequest(
                "12+.@", string.Empty, [], null, InputClosed: false,
                TimeoutMs: null, MaxOutputBytes: null,
                IncludeStateSource: true, Resume: null,
                FingerprintState: null, CommandLineArguments: ["<inline-source>"],
                EnvironmentVariables: [], cliPolicy, CancellationToken.None,
                TimeoutToken: null, Gates: FungeStateTokenGates.None),
            requestedSteps: 2);
        await Assert.That(paused.Status).IsEqualTo("paused");
        await Assert.That(paused.StateToken).IsNotNull();
        var (decoded, _) = FungeStateTokenCodec.Decode(paused.StateToken!, default);
        await Assert.That(decoded.Gates.AnyEnabled).IsFalse();

        var resumed = await FungeMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 100);
        await Assert.That(resumed.Status).IsEqualTo("completed");
        await Assert.That(resumed.OutputText).IsEqualTo("3 ");
        await Assert.That(resumed.Warnings.Length).IsEqualTo(0);
    }

    [Test]
    public async Task Run_StepZeroToken_RunsWithoutSource()
    {
        // The flow the run state argument exists for: take an initial
        // token from funge_step steps 0, then run it without
        // repeating the source.
        var initial = await FungeMcpTools.StepAsync("12+34+*.@", steps: 0);
        await Assert.That(initial.Status).IsEqualTo("paused");
        await Assert.That(initial.StateToken).IsNotNull();

        var result = await FungeMcpTools.RunAsync(state: initial.StateToken);
        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo("21 ");
        await Assert.That(result.Steps).IsEqualTo(9);
        await Assert.That(result.InputConsumed).IsEqualTo(0);
        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.StateToken).IsNull();
        await Assert.That(result.StateTokenUnavailableReason).IsNull();
    }

    [Test]
    public async Task Run_StepLimit_IssuesToken_ResumeIncremental()
    {
        var first = await FungeMcpTools.RunAsync("1.2.3.@", maxSteps: 2);
        await Assert.That(first.Status).IsEqualTo("step_limit");
        await Assert.That(first.OutputText).IsEqualTo("1 ");
        await Assert.That(first.Steps).IsEqualTo(2);
        await Assert.That(first.StateToken).IsNotNull();
        await Assert.That(first.StateTokenUnavailableReason).IsNull();

        // maxSteps bounds this call only; steps/output stay
        // cumulative/incremental across resumes.
        var second = await FungeMcpTools.RunAsync(
            state: first.StateToken, maxSteps: 2);
        await Assert.That(second.Status).IsEqualTo("step_limit");
        await Assert.That(second.OutputText).IsEqualTo("2 ");
        await Assert.That(second.Steps).IsEqualTo(4);
        await Assert.That(second.StateToken).IsNotNull();

        var third = await FungeMcpTools.RunAsync(
            state: second.StateToken, maxSteps: 100);
        await Assert.That(third.Status).IsEqualTo("completed");
        await Assert.That(third.OutputText).IsEqualTo("3 ");
        await Assert.That(third.Steps).IsEqualTo(7);
        await Assert.That(third.StateToken).IsNull();

        // A run-issued token also resumes in funge_step.
        var stepped = await FungeMcpTools.StepAsync(
            state: first.StateToken, advanceSteps: 2);
        await Assert.That(stepped.Status).IsEqualTo("paused");
        await Assert.That(stepped.OutputText).IsEqualTo("2 ");
        await Assert.That(stepped.Steps).IsEqualTo(4);
    }

    [Test]
    public async Task Run_Resume_AppendedInput_InputConsumedCumulative()
    {
        var paused = await FungeMcpTools.StepAsync(
            "~,~,@", input: "A", steps: 2);
        await Assert.That(paused.InputConsumed).IsEqualTo(1);

        var result = await FungeMcpTools.RunAsync(
            state: paused.StateToken, input: "B");
        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo("B");
        await Assert.That(result.Steps).IsEqualTo(5);
        await Assert.That(result.InputConsumed).IsEqualTo(2);
    }

    [Test]
    public async Task Run_IssuedToken_StoresInputClosed()
    {
        // Input supplied to funge_run is always declared complete, so
        // its token accepts no appended input in either tool.
        var limited = await FungeMcpTools.RunAsync(
            "~,@", input: "A", maxSteps: 1);
        await Assert.That(limited.Status).IsEqualTo("step_limit");
        await Assert.That(limited.StateToken).IsNotNull();

        var appendedRun = await FungeMcpTools.RunAsync(
            state: limited.StateToken, input: "B");
        await Assert.That(appendedRun.Status).IsEqualTo("invalid_request");
        await Assert.That(appendedRun.Error).Contains("declared closed");
        await Assert.That(appendedRun.Steps).IsEqualTo(1);
        await Assert.That(appendedRun.InputConsumed).IsEqualTo(1);

        var appendedStep = await FungeMcpTools.StepAsync(
            state: limited.StateToken, input: "B", advanceSteps: 10);
        await Assert.That(appendedStep.Status).IsEqualTo("invalid_request");
        await Assert.That(appendedStep.Error).Contains("declared closed");

        var completed = await FungeMcpTools.RunAsync(state: limited.StateToken);
        await Assert.That(completed.Status).IsEqualTo("completed");
        await Assert.That(completed.OutputText).IsEqualTo("A");
        await Assert.That(completed.Steps).IsEqualTo(3);
    }

    [Test]
    public async Task Run_HashOnlyToken_RequiresMatchingSource()
    {
        var initial = await FungeMcpTools.StepAsync(
            "12+@", steps: 0, includeStateSource: false);

        var missing = await FungeMcpTools.RunAsync(state: initial.StateToken);
        await Assert.That(missing.Status).IsEqualTo("invalid_request");
        await Assert.That(missing.Error).Contains("source is required");

        var mismatched = await FungeMcpTools.RunAsync(
            source: "99+@", state: initial.StateToken);
        await Assert.That(mismatched.Status).IsEqualTo("invalid_request");
        await Assert.That(mismatched.Error).Contains("hash");

        var result = await FungeMcpTools.RunAsync(
            source: "12+@", state: initial.StateToken);
        await Assert.That(result.Status).IsEqualTo("completed");

        // includeStateSource false on a step_limit run token too.
        var limited = await FungeMcpTools.RunAsync(
            "1.2.@", maxSteps: 2, includeStateSource: false);
        await Assert.That(limited.StateToken).IsNotNull();
        var resumed = await FungeMcpTools.RunAsync(
            source: "1.2.@", state: limited.StateToken);
        await Assert.That(resumed.Status).IsEqualTo("completed");
        await Assert.That(resumed.OutputText).IsEqualTo("2 ");
    }

    [Test]
    public async Task Run_EmbeddedSource_MismatchRejected()
    {
        var initial = await FungeMcpTools.StepAsync("12+@", steps: 0);
        var mismatched = await FungeMcpTools.RunAsync(
            source: "99+@", state: initial.StateToken);
        await Assert.That(mismatched.Status).IsEqualTo("invalid_request");
        await Assert.That(mismatched.Error).Contains("does not match");

        var matched = await FungeMcpTools.RunAsync(
            source: "12+@", state: initial.StateToken);
        await Assert.That(matched.Status).IsEqualTo("completed");
    }

    [Test]
    public async Task Run_FingerprintsRestoredFromToken_MismatchRejected()
    {
        var initial = await FungeMcpTools.StepAsync(
            "\"EDOM\"4($$H1.@", steps: 0, fingerprints: ["MODE"]);

        var mismatched = await FungeMcpTools.RunAsync(
            state: initial.StateToken, fingerprints: ["BOOL"]);
        await Assert.That(mismatched.Status).IsEqualTo("invalid_request");
        await Assert.That(mismatched.Error).Contains("fingerprints do not match");

        var blocked = await FungeMcpTools.RunAsync(
            state: initial.StateToken, fingerprints: ["FILE"]);
        await Assert.That(blocked.Status).IsEqualTo("invalid_request");
        await Assert.That(blocked.Error).Contains("cannot be enabled");

        var result = await FungeMcpTools.RunAsync(state: initial.StateToken);
        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo("1 ");
    }

    [Test]
    public async Task Run_InvalidRequests()
    {
        var noSource = await FungeMcpTools.RunAsync();
        await Assert.That(noSource.Status).IsEqualTo("invalid_request");
        await Assert.That(noSource.Error).Contains("source is required");
        await Assert.That(noSource.StateToken).IsNull();

        var garbage = await FungeMcpTools.RunAsync(state: "not a token!!");
        await Assert.That(garbage.Status).IsEqualTo("invalid_request");
        await Assert.That(garbage.Steps).IsEqualTo(0);

        var emptySource = await FungeMcpTools.RunAsync(
            source: "", state: "whatever");
        await Assert.That(emptySource.Status).IsEqualTo("invalid_request");
        await Assert.That(emptySource.Error).Contains("source must not be empty");
    }

    [Test]
    public async Task Run_CraftedTokenWithGatesOrBlockedFingerprint_Rejected()
    {
        var gated = new FungeStateTokenData(
            "@", null, [], 0, 0, false,
            new FungeStateTokenGates(true, false, false),
            InitialExecutionState());
        var gatedResult = await FungeMcpTools.RunAsync(
            state: FungeStateTokenCodec.Encode(gated, includeSource: true, default));
        await Assert.That(gatedResult.Status).IsEqualTo("invalid_request");
        await Assert.That(gatedResult.Error).Contains("host-access gates");

        var blocked = new FungeStateTokenData(
            "@", null, ["FILE"], 0, 0, false,
            FungeStateTokenGates.None, InitialExecutionState());
        var blockedResult = await FungeMcpTools.RunAsync(
            state: FungeStateTokenCodec.Encode(blocked, includeSource: true, default));
        await Assert.That(blockedResult.Status).IsEqualTo("invalid_request");
        await Assert.That(blockedResult.Error).Contains("cannot be enabled");
    }

    [Test]
    public async Task Run_CraftedTokenDuplicateIpIds_Rejected()
    {
        var ip = InitialExecutionState().InstructionPointers[0];
        var state = InitialExecutionState() with
        {
            InstructionPointers = [ip, ip],
            NextInstructionPointerId = 2,
        };
        var data = new FungeStateTokenData(
            "@", null, [], 0, 0, false, FungeStateTokenGates.None, state);
        var result = await FungeMcpTools.RunAsync(
            state: FungeStateTokenCodec.Encode(data, includeSource: true, default));
        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error).Contains("cannot be restored");
    }

    [Test]
    public async Task Run_Timeout_IssuesToken_ResumeContinues()
    {
        // Real timeout by design: the program never terminates, so
        // the timer must fire and the outcome does not depend on
        // execution speed; token issuance at the cancelled boundary
        // is what is being verified.
        var timedOut = await FungeMcpTools.RunAsync(
            ">v\n^<", maxSteps: FungeMcpTools.MaxStepsCap, timeoutMs: 200);
        await Assert.That(timedOut.Status).IsEqualTo("timeout");
        await Assert.That(timedOut.StateToken).IsNotNull();
        await Assert.That(timedOut.StateTokenUnavailableReason).IsNull();

        var resumed = await FungeMcpTools.RunAsync(
            state: timedOut.StateToken, maxSteps: 4);
        await Assert.That(resumed.Status).IsEqualTo("step_limit");
        await Assert.That(resumed.Steps).IsEqualTo(timedOut.Steps + 4);
    }

    [Test]
    public async Task Run_OutputLimitGatedReflectAndNestedK_NoTokenWithReason()
    {
        var limited = await FungeMcpTools.RunAsync(
            "99*67*+.@", maxOutputBytes: 2);
        await Assert.That(limited.Status).IsEqualTo("output_limit");
        await Assert.That(limited.OutputText).IsEqualTo("12");
        await Assert.That(limited.StateToken).IsNull();
        await Assert.That(limited.StateTokenUnavailableReason).IsNotNull();

        var gated = await FungeMcpTools.RunAsync("=@");
        await Assert.That(gated.Status).IsEqualTo("completed");
        await Assert.That(gated.StateToken).IsNull();
        await Assert.That(gated.Warnings.Length).IsEqualTo(1);
        await Assert.That(gated.Warnings[0].Code)
            .IsEqualTo("SystemExecutionDisabled");

        // The file gates warn with their own codes.
        var fileInput = await FungeMcpTools.RunAsync("i@");
        await Assert.That(fileInput.Status).IsEqualTo("completed");
        await Assert.That(fileInput.Warnings.Length).IsEqualTo(1);
        await Assert.That(fileInput.Warnings[0].Code)
            .IsEqualTo("FileInputDisabled");
        await Assert.That(fileInput.Warnings[0].Message)
            .Contains("--allow-file-input");
        var fileOutput = await FungeMcpTools.RunAsync("o@");
        await Assert.That(fileOutput.Status).IsEqualTo("completed");
        await Assert.That(fileOutput.Warnings.Length).IsEqualTo(1);
        await Assert.That(fileOutput.Warnings[0].Code)
            .IsEqualTo("FileOutputDisabled");
        await Assert.That(fileOutput.Warnings[0].Message)
            .Contains("--allow-file-output");

        // The limit stops the run inside nested k iteration: the
        // enclosing k has not completed, so steps is below maxSteps
        // and no token can be issued.
        var nested = await FungeMcpTools.RunAsync("31k1.@", maxSteps: 3);
        await Assert.That(nested.Status).IsEqualTo("step_limit");
        await Assert.That(nested.Steps).IsEqualTo(2);
        await Assert.That(nested.StateToken).IsNull();
        await Assert.That(nested.StateTokenUnavailableReason).Contains("nested k");
    }

    [Test]
    public async Task Run_HugeCraftedToken_TimesOutDuringDecode()
    {
        // Pre-cancelled budget, as in the step variant above.
        using var timeout = new CancellationTokenSource();
        await timeout.CancelAsync();
        var result = await FungeMcpTools.RunWithStateCore(
            new string('z', FungeStateTokenCodec.MaxTokenLength),
            source: null, input: string.Empty, fingerprints: null,
            timeoutMs: 1234, maxOutputBytes: 1024, maxSteps: 1000,
            includeStateSource: true, fingerprintState: null,
            cancellationToken: CancellationToken.None,
            timeoutTokenOverride: timeout.Token);
        await Assert.That(result.Status).IsEqualTo("timeout");
        await Assert.That(result.StateToken).IsNull();
        await Assert.That(result.StateTokenUnavailableReason).IsNotNull();
    }

    [Test]
    public async Task Run_RestoreTimeout_NoToken_StepsPreserved()
    {
        // Pre-cancelled budget, as in the step variant above.
        var state = InitialExecutionState() with { RandomDraws = 1_000_000_000 };
        var data = new FungeStateTokenData(
            "@", null, [], 5, 0, false, FungeStateTokenGates.None, state);
        using var timeout = new CancellationTokenSource();
        await timeout.CancelAsync();
        var result = await FungeMcpTools.RunCore(
            "@", string.Empty, [], timeoutMs: 1234, maxOutputBytes: 1024,
            maxSteps: 1000, cancellationToken: CancellationToken.None,
            timeoutToken: timeout.Token, resume: data);
        await Assert.That(result.Status).IsEqualTo("timeout");
        await Assert.That(result.StateToken).IsNull();
        await Assert.That(result.Steps).IsEqualTo(5);
    }

    [Test]
    public async Task IssueStateToken_EncodeTimeout_NoTokenWithReason()
    {
        // A zero encode budget on a large incompressible source:
        // base58 conversion observes the cancellation and issuance
        // declines instead of throwing.
        var random = new Random(7);
        var chars = new char[100_000];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = (char)random.Next(33, 127);
        var source = new string(chars);
        var processor = new FungeProcessor(
            new FungeContext(FungeParser.Parse(source), new FungeProcessorOptions()));
        var (token, reason) = FungeMcpTools.IssueStateToken(
            processor, source, [], includeStateSource: true,
            inputConsumed: 0, inputClosed: false,
            CancellationToken.None, TimeSpan.Zero);
        await Assert.That(token).IsNull();
        await Assert.That(reason).Contains("timed out while issuing");
    }

    [Test]
    public async Task Run_StepLimitBeforeInputConsumed_TailResuppliable()
    {
        // The token carries only inputConsumed, not the unconsumed
        // tail, so a step_limit stop before the input instruction
        // must not store the input as closed: the tail is
        // re-supplied on resume.
        var limited = await FungeMcpTools.RunAsync(
            "1~,@", input: "A", maxSteps: 1);
        await Assert.That(limited.Status).IsEqualTo("step_limit");
        await Assert.That(limited.InputConsumed).IsEqualTo(0);
        await Assert.That(limited.StateToken).IsNotNull();

        var completed = await FungeMcpTools.RunAsync(
            state: limited.StateToken, input: "A");
        await Assert.That(completed.Status).IsEqualTo("completed");
        await Assert.That(completed.OutputText).IsEqualTo("A");
        await Assert.That(completed.InputConsumed).IsEqualTo(1);
    }

    [Test]
    public async Task Step_InputClosedWithUnconsumedTail_TailResuppliable()
    {
        var paused = await FungeMcpTools.StepAsync(
            "1~,@", input: "A", steps: 1, inputClosed: true);
        await Assert.That(paused.Status).IsEqualTo("paused");
        await Assert.That(paused.InputConsumed).IsEqualTo(0);

        var completed = await FungeMcpTools.StepAsync(
            state: paused.StateToken, input: "A",
            advanceSteps: 10, inputClosed: true);
        await Assert.That(completed.Status).IsEqualTo("completed");
        await Assert.That(completed.OutputText).IsEqualTo("A");
        await Assert.That(completed.InputConsumed).IsEqualTo(1);
    }
}
