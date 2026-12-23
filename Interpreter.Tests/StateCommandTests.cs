using System.Text.Json;

namespace Esolang.Funge.Interpreter.Tests;

/// <summary>
/// The <c>state</c> subcommand: state token to JSON (the same
/// short-key envelope as the MCP <c>funge_state</c> tool) and, with
/// <c>--from-json</c>, JSON back to a token. Nothing is executed;
/// decoding applies no host policy, so a token carrying host-access
/// gates or fingerprints still prints for audit, while encoding
/// refuses gates, non-allowlist fingerprints, hash-only and
/// completed states, and drops fingerprint-internal state unless
/// <c>--force</c> restores it. Refusals exit 1 with the reason on
/// stderr.
/// </summary>
public class StateCommandTests
{
    static string Token(
        Processor.FungeStateTokenGates? gates = null,
        IReadOnlyList<string>? fingerprints = null,
        IReadOnlyList<Processor.FungeFingerprintState>? fingerprintStates = null)
    {
        var state = new Processor.FungeExecutionState(
            Steps: 4,
            NextInstructionPointerId: 1,
            Quit: false,
            ExitCode: 0,
            RandomSeed: 1,
            RandomDraws: 0,
            InstructionPointers:
            [
                new Processor.FungeInstructionPointerState(
                    0, new Parser.FungeVector(4, 0, 0), Parser.FungeVector.East,
                    new Parser.FungeVector(0, 0, 0),
                    false, false, false, false, false, [[3]], []),
            ],
            SpaceChanges: [],
            HasSpaceBounds: true,
            SpaceMin: new Parser.FungeVector(0, 0, 0),
            SpaceMax: new Parser.FungeVector(4, 0, 0),
            FingerprintStates: fingerprintStates ?? []);
        var data = new Processor.FungeStateTokenData(
            "12+.@", null, fingerprints ?? [], 4, 0, false,
            gates ?? Processor.FungeStateTokenGates.None, state);
        return Processor.FungeStateTokenCodec.Encode(
            data, includeSource: true, default)!;
    }

    static (int ExitCode, string Stdout, string Stderr) Run(
        string? token = null, string? fromJson = null, bool force = false,
        string stdin = "")
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exitCode = FungeInterpreterExtensions.ExecuteState(
            token, fromJson, force, new StringReader(stdin), stdout, stderr);
        return (exitCode, stdout.ToString(), stderr.ToString());
    }

    const string ValidJson =
        """{"v":1,"lg":3,"sr":"12+.@","fp":[],"gt":{},"x":{"ni":1,"hb":true,"mn":[0,0,0],"mx":[4,0,0],"ip":[{"p":[0,0,0],"d":[1,0,0],"o":[0,0,0],"ss":[[]]}]}}""";
    const string FingerprintStateJson =
        """{"v":1,"lg":3,"sr":"12+.@","fp":["TIME"],"gt":{},"x":{"ni":1,"hb":true,"mn":[0,0,0],"mx":[4,0,0],"ip":[{"p":[0,0,0],"d":[1,0,0],"o":[0,0,0],"ss":[[]]}],"fs":[{"h":1414090053,"e":[{"v":[1]}]}]}}""";

    [Test]
    public async Task State_PrintsCompactJsonEnvelope()
    {
        var (exitCode, stdout, stderr) = Run(token: Token());

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stderr).IsEmpty();
        await Assert.That(stdout.Trim()).IsEqualTo(
            """{"v":1,"lg":3,"sr":"12+.@","fp":[],"gt":{},"st":4,"x":{"ni":1,"rs":1,"hb":true,"mn":[0,0,0],"mx":[4,0,0],"ip":[{"p":[4,0,0],"d":[1,0,0],"o":[0,0,0],"ss":[[3]]}]}}""");
        using var document = JsonDocument.Parse(stdout);
        await Assert.That(document.RootElement.GetProperty("lg").GetInt32())
            .IsEqualTo(3);
    }

    [Test]
    public async Task State_GatesAndFingerprints_ShownForAudit()
    {
        // A token the MCP server would reject on resume (host-access
        // gates enabled, FILE fingerprint) still decodes here:
        // seeing what a token carries is the point.
        var (exitCode, stdout, _) = Run(token: Token(
            gates: new Processor.FungeStateTokenGates(true, true, true),
            fingerprints: ["FILE", "SOCK"]));

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout).Contains("\"fp\":[\"FILE\",\"SOCK\"]");
        await Assert.That(stdout).Contains(
            "\"gt\":{\"se\":true,\"fi\":true,\"fo\":true}");
    }

    [Test]
    public async Task State_InvalidToken_ExitsOneWithReason()
    {
        var (exitCode, stdout, stderr) = Run(token: "not-a-token");

        await Assert.That(exitCode).IsEqualTo(1);
        await Assert.That(stdout).IsEmpty();
        await Assert.That(stderr.Trim()).IsNotEmpty();
    }

    [Test]
    public async Task State_FingerprintState_WarnsOnStderr()
    {
        var (exitCode, stdout, stderr) = Run(token: Token(
            fingerprints: ["TIME"],
            fingerprintStates:
            [
                new Processor.FungeFingerprintState(1414090053,
                    [new FingerprintStateEntry(0, [1])]),
            ]));

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout).Contains("\"fs\"");
        await Assert.That(stderr).Contains(
            "warning: [FingerprintStateNotRestorable]");
    }

    [Test]
    public async Task FromJson_Stdin_IssuesToken()
    {
        var (exitCode, stdout, stderr) = Run(fromJson: "-", stdin: ValidJson);

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stderr).IsEmpty();
        var decoded = Processor.FungeStateTokenCodec.Decode(
            stdout.Trim(), default).Data;
        await Assert.That(decoded.Source).IsEqualTo("12+.@");
    }

    [Test]
    public async Task FromJson_File_IssuesToken()
    {
        var path = Path.Combine(
            Path.GetTempPath(), $"funge-state-{Guid.NewGuid():N}.json");
        try
        {
            await File.WriteAllTextAsync(path, "\uFEFF" + ValidJson);
            var (exitCode, stdout, stderr) = Run(fromJson: path);
            await Assert.That(exitCode).IsEqualTo(0);
            await Assert.That(stderr).IsEmpty();
            await Assert.That(stdout.Trim()).IsNotEmpty();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task FromJson_FingerprintState_DroppedThenForced()
    {
        var (exitCode, stdout, stderr) = Run(
            fromJson: "-", stdin: FingerprintStateJson);
        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stderr).Contains(
            "warning: [FingerprintStateNotRestorable]");
        var dropped = Processor.FungeStateTokenCodec.Decode(
            stdout.Trim(), default).Data;
        await Assert.That(dropped.ExecutionState.FingerprintStates).IsEmpty();

        (exitCode, stdout, stderr) = Run(
            fromJson: "-", force: true, stdin: FingerprintStateJson);
        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stderr).Contains(
            "warning: [FingerprintStateRestored]");
        var restored = Processor.FungeStateTokenCodec.Decode(
            stdout.Trim(), default).Data;
        await Assert.That(restored.ExecutionState.FingerprintStates.Count)
            .IsEqualTo(1);
    }

    [Test]
    public async Task FromJson_Refusals_ExitOneWithCode()
    {
        var (exitCode, stdout, stderr) = Run(
            fromJson: "-",
            stdin: ValidJson.Replace("\"sr\":\"12+.@\"", "\"sh\":\"00\""));
        await Assert.That(exitCode).IsEqualTo(1);
        await Assert.That(stdout).IsEmpty();
        await Assert.That(stderr).Contains("error: [HashOnlySource]");

        (exitCode, stdout, stderr) = Run(
            fromJson: Path.Combine(
                Path.GetTempPath(), $"funge-missing-{Guid.NewGuid():N}.json"));
        await Assert.That(exitCode).IsEqualTo(1);
        await Assert.That(stdout).IsEmpty();
        await Assert.That(stderr).Contains("error:");
    }

    [Test]
    public async Task State_UsageErrors()
    {
        foreach (var (token, fromJson, force) in new (string?, string?, bool)[]
        {
            ("token", "-", false),
            (null, null, false),
            ("token", null, true),
            (null, " ", false),
        })
        {
            var (exitCode, stdout, stderr) = Run(token, fromJson, force);
            await Assert.That(exitCode).IsEqualTo(1);
            await Assert.That(stdout).IsEmpty();
            await Assert.That(stderr).Contains("error:");
        }
    }

    [Test]
    public async Task EntryPoint_StateHelpAndStateRun()
    {
        var entryPoint = typeof(Program).Assembly.EntryPoint;
        Assert.NotNull(entryPoint);
        var help = entryPoint.Invoke(null, [new[] { "state", "--help" }]) as int?;
        await Assert.That(help).IsEqualTo(0);
        var run = entryPoint.Invoke(null, [new[] { "state", Token() }]) as int?;
        await Assert.That(run).IsEqualTo(0);
        var invalid = entryPoint.Invoke(null, [new[] { "state", "nope" }]) as int?;
        await Assert.That(invalid).IsEqualTo(1);
    }
}
