using System.Text.Json;

namespace Esolang.Funge.Interpreter.Tests;

/// <summary>
/// The <c>state</c> subcommand: read-only state-token-to-JSON view
/// (the same short-key envelope as the MCP <c>funge_state</c> tool).
/// Nothing is executed and no host policy is applied, so a token
/// carrying host-access gates or fingerprints still prints for
/// audit; a rejected token exits 1 with the reason on stderr.
/// </summary>
public class StateCommandTests
{
    static string Token(
        Processor.FungeStateTokenGates? gates = null,
        IReadOnlyList<string>? fingerprints = null)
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
            FingerprintStates: []);
        var data = new Processor.FungeStateTokenData(
            "12+.@", null, fingerprints ?? [], 4, 0, false,
            gates ?? Processor.FungeStateTokenGates.None, state);
        return Processor.FungeStateTokenCodec.Encode(
            data, includeSource: true, default)!;
    }

    static (int ExitCode, string Stdout, string Stderr) Run(string token)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exitCode = FungeInterpreterExtensions.ExecuteState(
            token, stdout, stderr);
        return (exitCode, stdout.ToString(), stderr.ToString());
    }

    [Test]
    public async Task State_PrintsCompactJsonEnvelope()
    {
        var (exitCode, stdout, stderr) = Run(Token());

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
        var (exitCode, stdout, _) = Run(Token(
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
        var (exitCode, stdout, stderr) = Run("not-a-token");

        await Assert.That(exitCode).IsEqualTo(1);
        await Assert.That(stdout).IsEmpty();
        await Assert.That(stderr.Trim()).IsNotEmpty();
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
