namespace Esolang.Funge.Interpreter.Mcp.Tests;

/// <summary>
/// The <c>funge_state</c> MCP tool: decode of a state token into
/// the short-key JSON envelope (the same shape the CLI <c>state</c>
/// subcommand prints). Nothing is executed and no host policy is
/// applied; a malformed or foreign token is
/// <c>invalid_request</c>. Fingerprint-internal state is shown
/// with a warning in the result's warnings field; there is no MCP
/// reverse tool.
/// </summary>
public class FungeMcpStateTests
{
    [Test]
    public async Task State_StepToken_DecodesEnvelope()
    {
        var stepped = await FungeMcpTools.StepAsync("12+.@", steps: 2);
        await Assert.That(stepped.StateToken).IsNotNull();

        var result = FungeMcpTools.State(stepped.StateToken);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.Error).IsNull();
        await Assert.That(result.State).IsNotNull();
        await Assert.That(result.State!.FormatVersion).IsEqualTo(1);
        await Assert.That(result.State.Language).IsEqualTo(3);
        await Assert.That(result.State.Source).IsEqualTo("12+.@");
        await Assert.That(result.State.SourceHash).IsNull();
        await Assert.That(result.State.Fingerprints).IsEmpty();
        await Assert.That(result.State.Gates.SystemExecution).IsNull();
        await Assert.That(result.State.Steps).IsEqualTo(2);
        await Assert.That(result.State.State.InstructionPointers)
            .IsNotNull();
        await Assert.That(result.Warnings).IsEmpty();
    }

    [Test]
    public async Task State_MissingToken_IsInvalidRequest()
    {
        var nullResult = FungeMcpTools.State();
        await Assert.That(nullResult.Status).IsEqualTo("invalid_request");
        await Assert.That(nullResult.Error).Contains("state is required");
        await Assert.That(nullResult.State).IsNull();

        var emptyResult = FungeMcpTools.State("");
        await Assert.That(emptyResult.Status).IsEqualTo("invalid_request");
        await Assert.That(emptyResult.State).IsNull();
    }

    [Test]
    public async Task State_MalformedToken_IsInvalidRequest()
    {
        var result = FungeMcpTools.State("not-a-token");

        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error).IsNotNull();
        await Assert.That(result.State).IsNull();
    }

    [Test]
    public async Task State_FingerprintState_WarningField()
    {
        // TIME with its GMT flag set captures fingerprint state.
        var stepped = await FungeMcpTools.StepAsync(
            "\"EMIT\"4(G@",
            fingerprints: ["TIME"], steps: 9);
        await Assert.That(stepped.StateToken).IsNotNull();

        var result = FungeMcpTools.State(stepped.StateToken);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.State!.State.FingerprintStates)
            .IsNotNull();
        await Assert.That(result.Warnings.Length).IsEqualTo(1);
        await Assert.That(result.Warnings[0].Code)
            .IsEqualTo("FingerprintStateNotRestorable");
        await Assert.That(result.Warnings[0].Message).IsNotEmpty();
    }

    [Test]
    public async Task State_Cancelled_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.That(() => FungeMcpTools.State(
                "whatever", cancellation.Token))
            .Throws<OperationCanceledException>();
    }
}
