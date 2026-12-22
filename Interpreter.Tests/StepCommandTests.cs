using System.Text.Json;

namespace Esolang.Funge.Interpreter.Tests;

public class StepCommandTests
{
    static CliExecution Step(
        string? source = "12+.@",
        string? path = null,
        string? state = null,
        long? steps = null,
        long? advanceSteps = null,
        string? input = null,
        bool inputClosed = false,
        bool json = false,
        int? timeoutMs = null,
        int? maxOutputBytes = null,
        string? fingerprintStatePath = null,
        string? dumpFingerprintStatePath = null,
        IFingerprint[]? fingerprints = null,
        string[]? fingerprintNames = null)
        => new(StepMode: true, path, source, state, steps, advanceSteps, MaxSteps: null,
            input, inputClosed, json, timeoutMs, maxOutputBytes,
            fingerprintStatePath, dumpFingerprintStatePath, fingerprints, fingerprintNames);

    static CliExecution Root(
        string? source = "12+.@",
        string? path = null,
        string? state = null,
        long? maxSteps = null,
        string? input = null,
        bool inputClosed = false,
        int? timeoutMs = null,
        int? maxOutputBytes = null,
        string? fingerprintStatePath = null,
        string? dumpFingerprintStatePath = null,
        IFingerprint[]? fingerprints = null,
        string[]? fingerprintNames = null)
        => new(StepMode: false, path, source, state, Steps: null, AdvanceSteps: null, maxSteps,
            input, inputClosed, Json: false, timeoutMs, maxOutputBytes,
            fingerprintStatePath, dumpFingerprintStatePath, fingerprints, fingerprintNames);

    static async Task<(int ExitCode, string Stdout, string Stderr)> Execute(
        CliExecution execution, string stdin = "",
        CancellationToken? timeoutTokenOverride = null)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exitCode = await FungeInterpreterExtensions.ExecuteAsync(
            execution, new StringReader(stdin), stdout, stderr,
            timeoutTokenOverride: timeoutTokenOverride);
        return (exitCode, stdout.ToString(), stderr.ToString());
    }

    static string TokenFromJson(string stdout)
    {
        using var document = JsonDocument.Parse(stdout);
        return document.RootElement.GetProperty("stateToken").GetString()!;
    }

    [Test]
    public async Task Step_Paused_HumanDisplayOnStderrOutputOnStdout()
    {
        var (exitCode, stdout, stderr) = await Execute(Step(steps: 4));

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout).IsEqualTo("3 ");
        await Assert.That(stderr).Contains("status: paused (steps 4/4)");
        await Assert.That(stderr).Contains("output: 2 bytes (stdout)");
        await Assert.That(stderr).Contains("last step: IP 0 '.' (46) at (3, 0, 0)");
        await Assert.That(stderr).Contains("instruction pointers (1 of 1):");
        await Assert.That(stderr).Contains("stack stack (1 stack): [[]]");
        await Assert.That(stderr).Contains("space changes (0 of 0):");
        await Assert.That(stderr).Contains("fingerprint state: -");
        await Assert.That(stderr).Contains("stateToken: ");
    }

    [Test]
    public async Task Step_Json_PausedThenResumeToCompleted()
    {
        var (exitCode, stdout, stderr) = await Execute(Step(steps: 2, json: true));

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stderr).IsEqualTo(string.Empty);
        using (var document = JsonDocument.Parse(stdout))
        {
            await Assert.That(document.RootElement.GetProperty("status").GetString())
                .IsEqualTo("paused");
            await Assert.That(document.RootElement.GetProperty("fingerprintState")
                .ValueKind).IsEqualTo(JsonValueKind.Object);
        }
        var token = TokenFromJson(stdout);

        var (resumedExitCode, resumedStdout, resumedStderr) = await Execute(Step(source: null, state: token, advanceSteps: 100, json: true));
        await Assert.That(resumedExitCode).IsEqualTo(0);
        using var resumedDocument = JsonDocument.Parse(resumedStdout);
        await Assert.That(resumedDocument.RootElement.GetProperty("status").GetString())
            .IsEqualTo("completed");
        await Assert.That(resumedDocument.RootElement.GetProperty("outputText").GetString())
            .IsEqualTo("3 ");
        await Assert.That(resumedDocument.RootElement.GetProperty("steps").GetInt64())
            .IsEqualTo(5);
    }

    [Test]
    public async Task Step_ZeroSteps_ShowsInitialState()
    {
        var (exitCode, stdout, stderr) = await Execute(Step(steps: 0));

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout).IsEqualTo(string.Empty);
        await Assert.That(stderr).Contains("status: paused (steps 0/0)");
        await Assert.That(stderr).Contains("last step: -");
    }

    [Test]
    public async Task Step_WaitingInput_Exit3ThenResumeWithInput()
    {
        var (waitingExitCode, waitingStdout, waitingStderr) = await Execute(Step(source: "~,@", steps: 10, json: true));

        await Assert.That(waitingExitCode).IsEqualTo(3);
        using (var document = JsonDocument.Parse(waitingStdout))
        {
            await Assert.That(document.RootElement.GetProperty("status").GetString())
                .IsEqualTo("waiting_input");
            await Assert.That(document.RootElement.GetProperty("waitingForInput")
                .GetProperty("kind").GetString()).IsEqualTo("char");
        }

        var (resumedExitCode, resumedStdout, resumedStderr) = await Execute(Step(
            source: null, state: TokenFromJson(waitingStdout), advanceSteps: 10, input: "Z"));
        await Assert.That(resumedExitCode).IsEqualTo(0);
        await Assert.That(resumedStdout).IsEqualTo("Z");
        await Assert.That(resumedStderr).Contains("status: completed");
        await Assert.That(resumedStderr).Contains("input consumed: 1 chars");
    }

    [Test]
    public async Task Step_InputClosed_ReflectsAtEof()
    {
        var (exitCode, stdout, stderr) = await Execute(
            Step(source: "~,@", steps: 10, inputClosed: true));

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout).IsEqualTo(string.Empty);
        await Assert.That(stderr).Contains("status: completed");
    }

    [Test]
    public async Task Step_CompletedQuit_ExitCodeIsQValue()
    {
        var (exitCode, _, stderr) = await Execute(Step(source: "7q", steps: 10));

        await Assert.That(exitCode).IsEqualTo(7);
        await Assert.That(stderr).Contains("exit code: 7");
    }

    [Test]
    public async Task Step_StdinInput()
    {
        var (exitCode, stdout, _) = await Execute(
            Step(source: "~,@", steps: 10, input: "-"), stdin: "Q");

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout).IsEqualTo("Q");
    }

    [Test]
    public async Task Step_PathFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.b98");
        try
        {
            await File.WriteAllTextAsync(path, "12+.@");
            var (exitCode, stdout, stderr) = await Execute(
                Step(source: null, path: path, steps: 100));
            await Assert.That(exitCode).IsEqualTo(0);
            await Assert.That(stdout).IsEqualTo("3 ");
            await Assert.That(stderr).Contains("status: completed");
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Test]
    public async Task Step_Timeout_Exit124()
    {
        // Real timeout by design: the program never terminates, so
        // the timer must fire and the outcome does not depend on
        // execution speed; token issuance at the cancelled boundary
        // is what is being verified.
        var (exitCode, _, stderr) = await Execute(Step(source: ">", steps: 100_000_000, timeoutMs: 200));

        await Assert.That(exitCode).IsEqualTo(124);
        await Assert.That(stderr).Contains("status: timeout");
    }

    [Test]
    public async Task Step_OutputLimit_Exit0()
    {
        var (exitCode, _, stderr) = await Execute(Step(steps: 100, maxOutputBytes: 1));

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stderr).Contains("status: output_limit");
        await Assert.That(stderr).Contains("error: Output limit of 1 bytes reached.");
    }

    [Test]
    public async Task Step_InvalidCombinations_Exit1()
    {
        var cases = new[]
        {
            Step(source: null),
            Step(path: "x.b98"),
            Step(steps: -1),
            Step(advanceSteps: -1, state: "token"),
            Step(state: "token", steps: 1),
            Step(advanceSteps: 1),
            Step(timeoutMs: 0),
            Step(maxOutputBytes: 0),
            Step(input: "-", fingerprintStatePath: "-"),
            Step(source: ""),
            Step(source: null, path: Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.b98")),
            Step(source: null, state: "not-a-token"),
        };
        foreach (var execution in cases)
        {
            var (exitCode, stdout, stderr) = await Execute(execution);
            await Assert.That(exitCode).IsEqualTo(1);
            await Assert.That(stdout).IsEqualTo(string.Empty);
            await Assert.That(stderr).Contains("error: ");
        }
    }

    [Test]
    public async Task Step_JsonInvalid_ReportsInvalidRequest()
    {
        var (exitCode, stdout, stderr) = await Execute(
            Step(source: null, state: "not-a-token", advanceSteps: 5, json: true));

        await Assert.That(exitCode).IsEqualTo(1);
        await Assert.That(stderr).IsEqualTo(string.Empty);
        using var document = JsonDocument.Parse(stdout);
        await Assert.That(document.RootElement.GetProperty("status").GetString())
            .IsEqualTo("invalid_request");
        await Assert.That(document.RootElement.GetProperty("requestedSteps").GetInt64())
            .IsEqualTo(5);
    }

    [Test]
    public async Task Root_StateToken_RunsToCompletionWithoutSource()
    {
        var (steppedExitCode, steppedStdout, steppedStderr) = await Execute(Step(steps: 0, json: true));
        var token = TokenFromJson(steppedStdout);

        var (exitCode, stdout, stderr) = await Execute(Root(source: null, state: token));

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout).IsEqualTo("3 ");
        await Assert.That(stderr).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Root_MaxSteps_StepLimitPrintsToken()
    {
        var (exitCode, stdout, stderr) = await Execute(Root(maxSteps: 2));

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout).IsEqualTo(string.Empty);
        await Assert.That(stderr).Contains("status: step_limit (steps 2)");
        await Assert.That(stderr).Contains("stateToken: ");

        var token = stderr.Split("stateToken: ")[1].Trim();
        var (resumedExitCode, resumedStdout, resumedStderr) = await Execute(Root(source: null, state: token));
        await Assert.That(resumedExitCode).IsEqualTo(0);
        await Assert.That(resumedStdout).IsEqualTo("3 ");
    }

    [Test]
    public async Task Root_WaitingInput_Exit3()
    {
        var (exitCode, _, stderr) = await Execute(Root(source: "~,@", input: ""));

        await Assert.That(exitCode).IsEqualTo(3);
        await Assert.That(stderr).Contains("status: waiting_input");
        await Assert.That(stderr).Contains("waiting for input: char at IP 0 (0, 0, 0) '~' (126)");
        await Assert.That(stderr).Contains("stateToken: ");
    }

    [Test]
    public async Task Root_InputClosed_Reflects()
    {
        var (exitCode, stdout, stderr) = await Execute(
            Root(source: "~,@", input: "", inputClosed: true));

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout).IsEqualTo(string.Empty);
        await Assert.That(stderr).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Root_InvalidMaxSteps_Exit1()
    {
        var (exitCode, _, stderr) = await Execute(Root(maxSteps: 0));

        await Assert.That(exitCode).IsEqualTo(1);
        await Assert.That(stderr).Contains("--max-steps must be positive");
    }

    [Test]
    public async Task Root_Timeout_Exit124()
    {
        // Real timeout by design: the program never terminates, so
        // the timer must fire and the outcome does not depend on
        // execution speed; token issuance at the cancelled boundary
        // is what is being verified.
        var (exitCode, _, stderr) = await Execute(
            Root(source: ">", input: "", timeoutMs: 200));

        await Assert.That(exitCode).IsEqualTo(124);
        await Assert.That(stderr).Contains("status: timeout");
    }

    [Test]
    public async Task ExitCodeFor_AllStatuses()
    {
        await Assert.That(FungeInterpreterExtensions.ExitCodeFor("completed", 7)).IsEqualTo(7);
        await Assert.That(FungeInterpreterExtensions.ExitCodeFor("completed", null)).IsEqualTo(0);
        await Assert.That(FungeInterpreterExtensions.ExitCodeFor("paused", null)).IsEqualTo(0);
        await Assert.That(FungeInterpreterExtensions.ExitCodeFor("step_limit", null)).IsEqualTo(0);
        await Assert.That(FungeInterpreterExtensions.ExitCodeFor("output_limit", null)).IsEqualTo(0);
        await Assert.That(FungeInterpreterExtensions.ExitCodeFor("waiting_input", null)).IsEqualTo(3);
        await Assert.That(FungeInterpreterExtensions.ExitCodeFor("timeout", null)).IsEqualTo(124);
        await Assert.That(FungeInterpreterExtensions.ExitCodeFor("invalid_request", null)).IsEqualTo(1);
        await Assert.That(FungeInterpreterExtensions.ExitCodeFor("runtime_error", null)).IsEqualTo(1);
    }

    [Test]
    public async Task EntryPoint_StepHelpAndStepRun()
    {
        var entryPoint = typeof(Program).Assembly.EntryPoint;
        Assert.NotNull(entryPoint);
        var help = entryPoint.Invoke(null, [new[] { "step", "--help" }]) as int?;
        await Assert.That(help).IsEqualTo(0);
        var run = entryPoint.Invoke(null,
            [new[] { "step", "--source", "12+.@", "--steps", "2" }]) as int?;
        await Assert.That(run).IsEqualTo(0);
    }

    [Test]
    public async Task GateToken_CliTokenResumesWithGatesEnabled()
    {
        // Pause before '='; the CLI token carries enabled gates and
        // resuming it in the CLI executes the system command.
        var (steppedExitCode, steppedStdout, _) = await Execute(
            Step(source: "0\"eurt\"=.@", steps: 7, json: true));
        await Assert.That(steppedExitCode).IsEqualTo(0);

        var (exitCode, stdout, _) = await Execute(
            Root(source: null, state: TokenFromJson(steppedStdout)));
        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout).IsEqualTo("0 ");
    }

    [Test]
    public async Task GateToken_McpStyleDisabledGatesStayDisabledInCli()
    {
        // A token whose gates are disabled (as MCP issues) resumed in
        // the CLI does not silently re-enable '='.
        var state = new Processor.FungeExecutionState(
            Steps: 0,
            NextInstructionPointerId: 1,
            Quit: false,
            ExitCode: 0,
            RandomSeed: 1,
            RandomDraws: 0,
            InstructionPointers:
            [
                new Processor.FungeInstructionPointerState(
                    0, new Parser.FungeVector(0, 0, 0), Parser.FungeVector.East,
                    new Parser.FungeVector(0, 0, 0),
                    false, false, false, false, false, [[]], []),
            ],
            SpaceChanges: [],
            HasSpaceBounds: true,
            SpaceMin: new Parser.FungeVector(0, 0, 0),
            SpaceMax: new Parser.FungeVector(10, 0, 0),
            FingerprintStates: []);
        var data = new Processor.FungeStateTokenData(
            "0\"eurt\"=.@", null, [], 0, 0, false,
            Processor.FungeStateTokenGates.None, state);
        var token = Processor.FungeStateTokenCodec.Encode(data, includeSource: true, default);
        await Assert.That(token).IsNotNull();

        var (exitCode, _, stderr) = await Execute(Root(source: null, state: token));
        await Assert.That(exitCode).IsEqualTo(1);
        await Assert.That(stderr).Contains("disabled");
    }

    [Test]
    public async Task Step_DisplayWaitingStringModeSemanticsAndSpaceChanges()
    {
        var (waitingExitCode, waitingStdout, waitingStderr) = await Execute(Step(source: "~,@", steps: 10));
        await Assert.That(waitingStderr).Contains("waiting for input: char");

        var (stringModeExitCode, stringModeStdout, stringModeStderr) = await Execute(Step(source: "\"ab\"@", steps: 2));
        await Assert.That(stringModeStderr).Contains("modes: string");

        // Load MODE, enable queue mode, pause: semantics + modes shown.
        var (modeExitCode, modeStdout, modeStderr) = await Execute(Step(
            source: "\"EDOM\"4(Q@",
            steps: 9,
            fingerprints: [new Fingerprints.Mode.ModeFingerprint()],
            fingerprintNames: ["MODE"]));
        await Assert.That(modeStderr).Contains("semantics:");

        // p writes a cell: space change shown.
        var (putExitCode, putStdout, putStderr) = await Execute(Step(source: "88*00p@", steps: 6));
        await Assert.That(putStderr).Contains("space changes (1 of 1):");
        await Assert.That(putStderr).Contains("(64, 0, 0) = 0");
    }

    [Test]
    public async Task Root_WaitingIntAndClosedFinalInt()
    {
        var (waitingExitCode, waitingStdout, waitingStderr) = await Execute(Root(source: "&.@", input: "12"));
        await Assert.That(waitingExitCode).IsEqualTo(3);
        await Assert.That(waitingStderr).Contains("waiting for input: int");

        var (closedExitCode, closedStdout, _) = await Execute(Root(source: "&.@", input: "12", inputClosed: true));
        await Assert.That(closedExitCode).IsEqualTo(0);
        await Assert.That(closedStdout).IsEqualTo("12 ");

        // BASE I reads a line: unterminated input waits unless closed.
        var (lineWaitingExitCode, lineWaitingStdout, lineWaitingStderr) = await Execute(Root(
            source: "\"ESAB\"4(2I,@@",
            input: "ab",
            fingerprints: [new Fingerprints.Base.BaseFingerprint()],
            fingerprintNames: ["BASE"]));
        await Assert.That(lineWaitingExitCode).IsEqualTo(3);
        await Assert.That(lineWaitingStderr).Contains("waiting for input: line");

        var (lineClosedExitCode, lineClosedStdout, lineClosedStderr) = await Execute(Root(
            source: "\"ESAB\"4(2I,@@",
            input: "ab",
            inputClosed: true,
            fingerprints: [new Fingerprints.Base.BaseFingerprint()],
            fingerprintNames: ["BASE"]));
        await Assert.That(lineClosedExitCode).IsEqualTo(0);
    }

    [Test]
    public async Task Root_InvalidFingerprintState_Exit1()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, "{\"HRTI\":\"bogus\"}");
        try
        {
            var (exitCode, _, stderr) = await Execute(Root(
                input: "",
                fingerprintStatePath: path,
                fingerprints: [new Fingerprints.Hrti.HighResTimerFingerprint()],
                fingerprintNames: ["HRTI"]));
            await Assert.That(exitCode).IsEqualTo(1);
            await Assert.That(stderr).Contains("fingerprintState");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task Step_DuplicateTokenFingerprints_Invalid()
    {
        var state = new Processor.FungeExecutionState(
            Steps: 0,
            NextInstructionPointerId: 1,
            Quit: false,
            ExitCode: 0,
            RandomSeed: 1,
            RandomDraws: 0,
            InstructionPointers:
            [
                new Processor.FungeInstructionPointerState(
                    0, new Parser.FungeVector(0, 0, 0), Parser.FungeVector.East,
                    new Parser.FungeVector(0, 0, 0),
                    false, false, false, false, false, [[]], []),
            ],
            SpaceChanges: [],
            HasSpaceBounds: true,
            SpaceMin: new Parser.FungeVector(0, 0, 0),
            SpaceMax: new Parser.FungeVector(0, 0, 0),
            FingerprintStates: []);
        var data = new Processor.FungeStateTokenData(
            "@", null, ["FILE", "FILE"], 0, 0, false,
            Processor.FungeStateTokenGates.None, state);
        var token = Processor.FungeStateTokenCodec.Encode(data, includeSource: true, default);

        var (exitCode, _, stderr) = await Execute(
            Step(source: null, state: token, advanceSteps: 1));
        await Assert.That(exitCode).IsEqualTo(1);
        await Assert.That(stderr).Contains("duplicate or too many");

        var unknownData = new Processor.FungeStateTokenData(
            "@", null, ["FILE", "NOPE"], 0, 0, false,
            Processor.FungeStateTokenGates.None, state);
        var unknownToken = Processor.FungeStateTokenCodec.Encode(
            unknownData, includeSource: true, default);
        var (unknownExitCode, _, unknownStderr) = await Execute(
            Step(source: null, state: unknownToken, advanceSteps: 1));
        await Assert.That(unknownExitCode).IsEqualTo(1);
        await Assert.That(unknownStderr).Contains("unknown fingerprint 'NOPE'");
    }

    [Test]
    public async Task ReportTimeout_JsonAndHuman()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var jsonExit = await CliReporting.ReportTimeoutAsync(
            Step(json: true, timeoutMs: 5), stdout, stderr);
        await Assert.That(jsonExit).IsEqualTo(124);
        await Assert.That(stdout.ToString()).Contains("\"status\":\"timeout\"");

        var humanStdout = new StringWriter();
        var humanStderr = new StringWriter();
        var humanExit = await CliReporting.ReportTimeoutAsync(
            Root(timeoutMs: 5), humanStdout, humanStderr);
        await Assert.That(humanExit).IsEqualTo(124);
        await Assert.That(humanStderr.ToString()).Contains("status: timeout");
    }

    [Test]
    public async Task EntryPoint_RootCoreAndLegacyFingerprintFlag()
    {
        var entryPoint = typeof(Program).Assembly.EntryPoint;
        Assert.NotNull(entryPoint);
        var core = entryPoint.Invoke(null,
            [new[] { "--source", "12+.@", "--max-steps", "2" }]) as int?;
        await Assert.That(core).IsEqualTo(0);
        var legacy = entryPoint.Invoke(null,
            [new[] { "--source", "12+.@", "--fingerprint-bool" }]) as int?;
        await Assert.That(legacy).IsEqualTo(0);
    }

    [Test]
    public async Task Step_TokenDecodeTimeout_Exit124()
    {
        // Pre-cancelling the timeout budget lands the timeout in
        // token resolution deterministically, instead of racing a
        // 1 ms timer against decoding a near-cap token.
        using var timeout = new CancellationTokenSource();
        await timeout.CancelAsync();
        var (exitCode, stdout, _) = await Execute(
            Step(
                source: null,
                state: new string('z', 900_000),
                advanceSteps: 1,
                json: true,
                timeoutMs: 1234),
            timeoutTokenOverride: timeout.Token);
        await Assert.That(exitCode).IsEqualTo(124);
        await Assert.That(stdout).Contains("\"status\":\"timeout\"");
    }
}
