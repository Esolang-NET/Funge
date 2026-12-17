namespace Esolang.Funge.Interpreter.Mcp.Tests;

public class FungeMcpFingerprintStateTests
{
    [Test]
    public async Task Step_CapturesHrtiState_StatelessOmitted()
    {
        var result = await FungeMcpTools.StepAsync(
            "\"ITRH\"4(M@", steps: 9, fingerprints: ["HRTI", "BOOL"]);

        await Assert.That(result.Status).IsEqualTo("paused");
        await Assert.That(result.FingerprintState.ContainsKey("HRTI")).IsTrue();
        await Assert.That(result.FingerprintState["HRTI"]).StartsWith("v1:0=");
        await Assert.That(result.FingerprintState.ContainsKey("BOOL")).IsFalse();
        await Assert.That(result.FingerprintStateUnavailable).IsEmpty();
    }

    [Test]
    public async Task Step_InjectHrtiState()
    {
        var result = await FungeMcpTools.StepAsync(
            "\"ITRH\"4(T.@", steps: 100, fingerprints: ["HRTI"],
            fingerprintState: new Dictionary<string, string> { ["HRTI"] = "v1:0=123456" });

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(long.Parse(result.OutputText.Trim()))
            .IsGreaterThanOrEqualTo(123456);
    }

    [Test]
    public async Task Run_CapturesAndRestoresFingerprintState()
    {
        var run = await FungeMcpTools.RunAsync(
            "\"ITRH\"4(T.@", fingerprints: ["HRTI"],
            fingerprintState: new Dictionary<string, string> { ["hrti"] = "v1:0=777" });

        await Assert.That(run.Status).IsEqualTo("completed");
        await Assert.That(long.Parse(run.OutputText.Trim())).IsGreaterThanOrEqualTo(777);
        await Assert.That(run.WaitingForInput).IsNull();
    }

    [Test]
    public async Task FingerprintState_OverridesTokenState()
    {
        var paused = await FungeMcpTools.StepAsync(
            "\"ITRH\"4(MT.@", steps: 9, fingerprints: ["HRTI"]);
        await Assert.That(paused.StateToken).IsNotNull();

        var resumed = await FungeMcpTools.StepAsync(
            source: null, state: paused.StateToken, advanceSteps: 100,
            fingerprintState: new Dictionary<string, string> { ["HRTI"] = "v1:0=555000" });

        await Assert.That(resumed.Status).IsEqualTo("completed");
        await Assert.That(long.Parse(resumed.OutputText.Trim()))
            .IsGreaterThanOrEqualTo(555000);
    }

    [Test]
    public async Task FingerprintState_InvalidCases()
    {
        var cases = new (Dictionary<string, string> State, string[]? Fingerprints)[]
        {
            // Not enabled.
            (new() { ["HRTI"] = "v1:0=1" }, null),
            // Stateless fingerprint.
            (new() { ["BOOL"] = "v1:0=1" }, ["BOOL"]),
            // Malformed generic encoding.
            (new() { ["HRTI"] = "bogus" }, ["HRTI"]),
            // Fingerprint-side validation (negative mark age).
            (new() { ["HRTI"] = "v1:0=-5" }, ["HRTI"]),
            // Duplicate after normalization.
            (new() { ["hrti"] = "v1:0=1", ["HRTI"] = "v1:0=2" }, ["HRTI"]),
            // Null value.
            (new() { ["HRTI"] = null! }, ["HRTI"]),
            // Empty key.
            (new() { [" "] = "v1:" }, ["HRTI"]),
        };
        foreach (var (state, fingerprints) in cases)
        {
            var result = await FungeMcpTools.StepAsync(
                "@", steps: 1, fingerprints: fingerprints, fingerprintState: state);
            await Assert.That(result.Status).IsEqualTo("invalid_request");
            await Assert.That(result.Error).Contains("fingerprintState");
        }
    }

    [Test]
    public async Task FingerprintState_CapsEnforced()
    {
        var tooMany = new Dictionary<string, string>();
        for (var i = 0; i < 65; i++)
            tooMany[$"F{i}"] = "v1:";
        var entries = await FungeMcpTools.StepAsync("@", steps: 1, fingerprintState: tooMany);
        await Assert.That(entries.Status).IsEqualTo("invalid_request");
        await Assert.That(entries.Error).Contains("at most 64 entries");

        var tooLong = await FungeMcpTools.StepAsync(
            "@", steps: 1, fingerprints: ["HRTI"],
            fingerprintState: new Dictionary<string, string>
            {
                ["HRTI"] = new string('x', 1_000_001),
            });
        await Assert.That(tooLong.Status).IsEqualTo("invalid_request");
        await Assert.That(tooLong.Error).Contains("must be at most 1000000 characters");
    }

    [Test]
    public async Task SuppliedFingerprintsMismatch_TokenErrorTakesPrecedence()
    {
        // Invalid supplied names + invalid token: token error reported.
        var badToken = await FungeMcpTools.StepAsync(
            source: null, state: "not-a-token", advanceSteps: 1,
            fingerprints: ["NOPE"]);
        await Assert.That(badToken.Status).IsEqualTo("invalid_request");
        await Assert.That(badToken.Error).Contains("state token");

        // Invalid supplied names + valid token: supplied-name error.
        var paused = await FungeMcpTools.StepAsync("12+.@", steps: 1);
        var badSupplied = await FungeMcpTools.StepAsync(
            source: null, state: paused.StateToken, advanceSteps: 1,
            fingerprints: ["NOPE"]);
        await Assert.That(badSupplied.Status).IsEqualTo("invalid_request");
        await Assert.That(badSupplied.Error).Contains("unknown fingerprint 'NOPE'");

        // Valid but mismatched supplied names.
        var mismatched = await FungeMcpTools.StepAsync(
            source: null, state: paused.StateToken, advanceSteps: 1,
            fingerprints: ["BOOL"]);
        await Assert.That(mismatched.Status).IsEqualTo("invalid_request");
        await Assert.That(mismatched.Error).Contains("do not match");
    }
}
