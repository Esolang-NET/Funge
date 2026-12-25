using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.IO.Pipes;

namespace Esolang.Funge.Interpreter.Mcp.Tests;

public class FungeMcpToolsTests
{
    [Test]
    public async Task RunAsync_HelloWorld_Completes()
    {
        var result = await FungeMcpTools.RunAsync("64+\"!dlroW ,olleH\">:#,_@");

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo("Hello, World!\n");
        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.Steps).IsGreaterThan(0);
        await Assert.That(result.Truncated).IsFalse();
        await Assert.That(result.Error).IsNull();
    }

    [Test]
    public async Task RunAsync_Quit_ReportsExitCode()
    {
        var result = await FungeMcpTools.RunAsync("7q");

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.ExitCode).IsEqualTo(7);
    }

    [Test]
    public async Task RunAsync_Stop_ReportsExitCodeZero()
    {
        var result = await FungeMcpTools.RunAsync("@");

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.ExitCode).IsEqualTo(0);
    }

    [Test]
    public async Task RunAsync_EchoCharInput_Completes()
    {
        var result = await FungeMcpTools.RunAsync("~,@", input: "Z");

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo("Z");
    }

    [Test]
    public async Task RunAsync_EchoIntInput_Completes()
    {
        var result = await FungeMcpTools.RunAsync("&.@", input: "123\n");

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo("123 ");
    }

    [Test]
    public async Task RunAsync_CharInputAtEof_Reflects()
    {
        // ~ at EOF reflects west and wraps around to @, producing no output.
        var result = await FungeMcpTools.RunAsync("~.@");

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task RunAsync_UnparsableIntInput_Reflects()
    {
        var result = await FungeMcpTools.RunAsync("&.@", input: "abc\n");

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task RunAsync_SystemExecution_ReflectsWithWarning()
    {
        // '=' is disabled: it reflects west and wraps to @ instead
        // of executing, and the gate is reported as a warning.
        var result = await FungeMcpTools.RunAsync("=@");

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.Warnings.Length).IsEqualTo(1);
        await Assert.That(result.Warnings[0].Code)
            .IsEqualTo("SystemExecutionDisabled");
    }

    [Test]
    public async Task RunAsync_FileInput_ReflectsWithWarning()
    {
        var result = await FungeMcpTools.RunAsync("i@");

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.Warnings.Length).IsEqualTo(1);
        await Assert.That(result.Warnings[0].Code)
            .IsEqualTo("FileInputDisabled");
    }

    [Test]
    public async Task RunAsync_FileOutput_ReflectsWithWarning()
    {
        var result = await FungeMcpTools.RunAsync("o@");

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.Warnings.Length).IsEqualTo(1);
        await Assert.That(result.Warnings[0].Code)
            .IsEqualTo("FileOutputDisabled");
    }

    [Test]
    public async Task RunAsync_InfiniteLoop_TimesOut()
    {
        // Real timeout by design: the program never terminates, so
        // the timer must fire and the outcome does not depend on
        // execution speed; token issuance at the cancelled boundary
        // is what is being verified.
        var result = await FungeMcpTools.RunAsync(">", timeoutMs: 300);

        await Assert.That(result.Status).IsEqualTo("timeout");
        await Assert.That(result.ExitCode).IsNull();
    }

    [Test]
    public async Task RunAsync_OutputOverLimit_HitsOutputLimit()
    {
        var result = await FungeMcpTools.RunAsync("12+.@", maxOutputBytes: 1);

        await Assert.That(result.Status).IsEqualTo("output_limit");
        await Assert.That(result.OutputText).IsEqualTo("3");
        await Assert.That(result.Truncated).IsTrue();
    }

    [Test]
    public async Task RunAsync_ExactlyAtOutputLimit_Completes()
    {
        var result = await FungeMcpTools.RunAsync("12+.@", maxOutputBytes: 2);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo("3 ");
    }

    [Test]
    public async Task RunAsync_EmptySource_IsInvalidRequest()
    {
        var result = await FungeMcpTools.RunAsync(string.Empty);

        await Assert.That(result.Status).IsEqualTo("invalid_request");
    }

    [Test]
    public async Task RunAsync_NonPositiveLimit_IsInvalidRequest()
    {
        var result = await FungeMcpTools.RunAsync("@", timeoutMs: 0);

        await Assert.That(result.Status).IsEqualTo("invalid_request");
    }

    [Test]
    public async Task RunAsync_ModeFingerprint_Completes()
    {
        var result = await FungeMcpTools.RunAsync(
            "\"EDOM\"4($$123Q...@",
            fingerprints: ["MODE"]);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo("1 2 3 ");
    }

    [Test]
    public async Task RunAsync_FingerprintNamesAreCaseInsensitiveAndDeduplicated()
    {
        var result = await FungeMcpTools.RunAsync(
            "\"EDOM\"4($$123Q...@",
            fingerprints: ["mode", "MODE"]);

        await Assert.That(result.Status).IsEqualTo("completed");
    }

    [Test]
    public async Task RunAsync_BlockedFingerprint_IsInvalidRequest()
    {
        var result = await FungeMcpTools.RunAsync("@", fingerprints: ["FILE"]);

        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error).Contains("cannot be enabled");
    }

    [Test]
    public async Task RunAsync_UnknownFingerprint_IsInvalidRequest()
    {
        var result = await FungeMcpTools.RunAsync("@", fingerprints: ["NOPE"]);

        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error).Contains("unknown fingerprint");
    }

    [Test]
    public async Task RunAsync_BeginBlockHugeNegativeCount_IsRuntimeError()
    {
        // { with n = -(9^9 * 5) would push ~1.9 billion zeroes in one
        // instruction; the per-instruction limit rejects it immediately.
        var result = await FungeMcpTools.RunAsync("999999999********5*0-{", timeoutMs: 30_000);

        await Assert.That(result.Status).IsEqualTo("runtime_error");
        await Assert.That(result.Error).Contains("Resource limit");
        await Assert.That(result.ExitCode).IsNull();
    }

    [Test]
    public async Task RunAsync_LoadSemanticsHugeCount_IsRuntimeError()
    {
        var result = await FungeMcpTools.RunAsync("999999999********5*(", timeoutMs: 30_000);

        await Assert.That(result.Status).IsEqualTo("runtime_error");
        await Assert.That(result.Error).Contains("Resource limit");
    }

    [Test]
    public async Task RunAsync_JumpHugeCount_IsRuntimeError()
    {
        var result = await FungeMcpTools.RunAsync("999999999********5*j", timeoutMs: 30_000);

        await Assert.That(result.Status).IsEqualTo("runtime_error");
        await Assert.That(result.Error).Contains("Resource limit");
    }

    [Test]
    public async Task RunAsync_SplitExplosion_HitsInstructionPointerQuota()
    {
        // A lone t doubles the IP count every tick.
        var result = await FungeMcpTools.RunAsync("t", timeoutMs: 30_000);

        await Assert.That(result.Status).IsEqualTo("runtime_error");
        await Assert.That(result.Error).Contains("MaxInstructionPointers");
    }

    [Test]
    public async Task RunAsync_ToysReplicateHugeCount_IsRuntimeError()
    {
        // TOYS A replicates a value n times inside one fingerprint
        // instruction; the operation budget / stack limit stops it.
        var result = await FungeMcpTools.RunAsync(
            "\"SYOT\"4($$1999999999********5*A@",
            fingerprints: ["TOYS"],
            timeoutMs: 30_000);

        await Assert.That(result.Status).IsEqualTo("runtime_error");
        await Assert.That(result.Error).Contains("Resource limit");
    }

    [Test]
    public async Task RunAsync_TooManyFingerprintNames_IsInvalidRequest()
    {
        var result = await FungeMcpTools.RunAsync("@", fingerprints: [.. Enumerable.Repeat("MODE", 65)]);

        await Assert.That(result.Status).IsEqualTo("invalid_request");
    }

    [Test]
    public async Task Protocol_ListToolsAndCall_RoundTrips()
    {
        using var clientToServer = new AnonymousPipeServerStream(PipeDirection.In);
        using var serverToClient = new AnonymousPipeServerStream(PipeDirection.Out);
        using var clientWrite = new AnonymousPipeClientStream(PipeDirection.Out, clientToServer.ClientSafePipeHandle);
        using var clientRead = new AnonymousPipeClientStream(PipeDirection.In, serverToClient.ClientSafePipeHandle);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        var options = FungeMcpServer.CreateOptions();
        var transport = new StreamServerTransport(clientToServer, serverToClient, "dotnet-funge-mcp", loggerFactory: null);
        var serverTask = FungeMcpServer.RunAsync(transport, options, cancellation.Token);
        try
        {
            await using var client = await McpClient.CreateAsync(
                new StreamClientTransport(clientWrite, clientRead, loggerFactory: null),
                cancellationToken: cancellation.Token);

            await Assert.That(client.ServerInfo?.Name).IsEqualTo("dotnet-funge-mcp");
            await Assert.That(client.ServerInfo?.Version).DoesNotEndWith(".0.0.0");

            var tools = await client.ListToolsAsync(cancellationToken: cancellation.Token);
            await Assert.That(tools.Count).IsEqualTo(4);
            await Assert.That(tools[0].Name).IsEqualTo("funge_run");
            await Assert.That(tools[1].Name).IsEqualTo("funge_step");
            await Assert.That(tools[2].Name).IsEqualTo("funge_fingerprints");
            await Assert.That(tools[3].Name).IsEqualTo("funge_state");
            var stateSchema = tools[3].ReturnJsonSchema?.GetRawText() ?? string.Empty;
            await Assert.That(stateSchema).Contains("status");
            await Assert.That(tools[3].ProtocolTool.InputSchema.GetRawText())
                .Contains("state");
            var fingerprintsSchema = tools[2].ReturnJsonSchema?.GetRawText() ?? string.Empty;
            await Assert.That(fingerprintsSchema).Contains("fingerprints");
            await Assert.That(fingerprintsSchema).Contains("description");
            await Assert.That(tools[2].ProtocolTool.InputSchema.GetRawText())
                .Contains("name");

            var catalogResult = await client.CallToolAsync(
                "funge_fingerprints",
                new Dictionary<string, object?> { ["name"] = "BOOL" },
                cancellationToken: cancellation.Token);
            var catalogStructured = catalogResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(catalogStructured.GetProperty("status").GetString())
                .IsEqualTo("completed");
            await Assert.That(catalogStructured.GetProperty("fingerprints")
                .GetArrayLength()).IsEqualTo(1);
            await Assert.That(catalogStructured.GetProperty("fingerprints")[0]
                .GetProperty("instructions")[0].GetProperty("description")
                .GetString()).Contains("Logical AND");

            var steppedForState = await client.CallToolAsync(
                "funge_step",
                new Dictionary<string, object?>
                {
                    ["source"] = "12+.@",
                    ["steps"] = 2,
                },
                cancellationToken: cancellation.Token);
            var steppedStructured = steppedForState.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            var steppedToken = steppedStructured.GetProperty("stateToken")
                .GetString();
            await Assert.That(steppedToken).IsNotNull();
            var stateResult = await client.CallToolAsync(
                "funge_state",
                new Dictionary<string, object?> { ["state"] = steppedToken },
                cancellationToken: cancellation.Token);
            var stateStructured = stateResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(stateStructured.GetProperty("status").GetString())
                .IsEqualTo("completed");
            var envelope = stateStructured.GetProperty("state");
            await Assert.That(envelope.GetProperty("v").GetInt32()).IsEqualTo(1);
            await Assert.That(envelope.GetProperty("lg").GetInt32()).IsEqualTo(3);
            await Assert.That(envelope.GetProperty("sr").GetString())
                .IsEqualTo("12+.@");
            await Assert.That(envelope.GetProperty("fp").GetArrayLength())
                .IsEqualTo(0);
            await Assert.That(envelope.GetProperty("st").GetInt64()).IsEqualTo(2);

            var stepSchema = tools[1].ReturnJsonSchema?.GetRawText() ?? string.Empty;
            await Assert.That(stepSchema).Contains("paused");
            await Assert.That(stepSchema).Contains("waiting_input");
            await Assert.That(stepSchema).Contains("requestedSteps");
            await Assert.That(stepSchema).Contains("instructionPointers");
            await Assert.That(stepSchema).Contains("spaceChanges");
            await Assert.That(stepSchema).Contains("stateToken");
            await Assert.That(stepSchema).Contains("stateTokenUnavailableReason");
            var stepInputSchema = tools[1].ProtocolTool.InputSchema.GetRawText();
            await Assert.That(stepSchema).Contains("fingerprintState");
            await Assert.That(stepSchema).Contains("fingerprintStateUnavailable");
            await Assert.That(stepInputSchema).Contains("advanceSteps");
            await Assert.That(stepInputSchema).Contains("fingerprintState");
            await Assert.That(stepInputSchema).Contains("includeStateSource");

            var outputSchema = tools[0].ReturnJsonSchema?.GetRawText() ?? string.Empty;
            await Assert.That(outputSchema).Contains("completed");
            await Assert.That(outputSchema).Contains("output_limit");
            await Assert.That(outputSchema).Contains("exitCode");
            await Assert.That(outputSchema).Contains("step_limit");
            await Assert.That(outputSchema).Contains("steps");
            await Assert.That(outputSchema).Contains("inputConsumed");
            await Assert.That(outputSchema).Contains("stateToken");
            await Assert.That(outputSchema).Contains("stateTokenUnavailableReason");
            var runInputSchema = tools[0].ProtocolTool.InputSchema.GetRawText();
            await Assert.That(runInputSchema).Contains("state");
            await Assert.That(outputSchema).Contains("fingerprintState");
            await Assert.That(outputSchema).Contains("fingerprintStateUnavailable");
            await Assert.That(runInputSchema).Contains("includeStateSource");
            await Assert.That(runInputSchema).Contains("fingerprintState");

            var callResult = await client.CallToolAsync(
                "funge_run",
                new Dictionary<string, object?> { ["source"] = "7q" },
                cancellationToken: cancellation.Token);
            var structured = callResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(structured.GetProperty("status").GetString()).IsEqualTo("completed");
            await Assert.That(structured.GetProperty("exitCode").GetInt32()).IsEqualTo(7);
            await Assert.That(structured.GetProperty("steps").GetInt64()).IsEqualTo(2);

            var stepResult = await client.CallToolAsync(
                "funge_step",
                new Dictionary<string, object?> { ["source"] = "12+.@", ["steps"] = 2 },
                cancellationToken: cancellation.Token);
            var stepStructured = stepResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(stepStructured.GetProperty("status").GetString()).IsEqualTo("paused");
            await Assert.That(stepStructured.GetProperty("steps").GetInt64()).IsEqualTo(2);
            await Assert.That(stepStructured.GetProperty("state")
                .GetProperty("instructionPointers")[0]
                .GetProperty("stackStack")[0][1].GetInt32()).IsEqualTo(2);

            // State token round trip over the protocol: resume the
            // paused execution incrementally to completion.
            var stateToken = stepStructured.GetProperty("stateToken").GetString();
            await Assert.That(steppedToken).IsNotNull();
            var resumeResult = await client.CallToolAsync(
                "funge_step",
                new Dictionary<string, object?>
                {
                    ["state"] = steppedToken,
                    ["advanceSteps"] = 100,
                },
                cancellationToken: cancellation.Token);
            var resumeStructured = resumeResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(resumeStructured.GetProperty("status").GetString())
                .IsEqualTo("completed");
            await Assert.That(resumeStructured.GetProperty("outputText").GetString())
                .IsEqualTo("3 ");
            await Assert.That(resumeStructured.GetProperty("stateToken").ValueKind)
                .IsEqualTo(System.Text.Json.JsonValueKind.Null);

            // An initial token from funge_step steps 0 runs in
            // funge_run without repeating the source.
            var initialResult = await client.CallToolAsync(
                "funge_step",
                new Dictionary<string, object?> { ["source"] = "12+.@", ["steps"] = 0 },
                cancellationToken: cancellation.Token);
            var initialStructured = initialResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            var initialToken = initialStructured.GetProperty("stateToken").GetString();
            await Assert.That(initialToken).IsNotNull();
            var runResumeResult = await client.CallToolAsync(
                "funge_run",
                new Dictionary<string, object?> { ["state"] = initialToken },
                cancellationToken: cancellation.Token);
            var runResumeStructured = runResumeResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(runResumeStructured.GetProperty("status").GetString())
                .IsEqualTo("completed");
            await Assert.That(runResumeStructured.GetProperty("outputText").GetString())
                .IsEqualTo("3 ");
            await Assert.That(runResumeStructured.GetProperty("steps").GetInt64())
                .IsEqualTo(5);
            await Assert.That(runResumeStructured.GetProperty("stateToken").ValueKind)
                .IsEqualTo(System.Text.Json.JsonValueKind.Null);

            // A tampered token is invalid_request, not a protocol error.
            var tamperedResult = await client.CallToolAsync(
                "funge_step",
                new Dictionary<string, object?>
                {
                    ["state"] = steppedToken + "1",
                    ["advanceSteps"] = 1,
                },
                cancellationToken: cancellation.Token);
            await Assert.That(tamperedResult.IsError ?? false).IsFalse();
            var tamperedStructured = tamperedResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(tamperedStructured.GetProperty("status").GetString())
                .IsEqualTo("invalid_request");

            var waitingResult = await client.CallToolAsync(
                "funge_step",
                new Dictionary<string, object?> { ["source"] = "~,@", ["steps"] = 10 },
                cancellationToken: cancellation.Token);
            var waitingStructured = waitingResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(waitingStructured.GetProperty("status").GetString())
                .IsEqualTo("waiting_input");
            await Assert.That(waitingStructured.GetProperty("waitingForInput")
                .GetProperty("kind").GetString()).IsEqualTo("char");

            // Fingerprint state round trip over the protocol: inject
            // an HRTI mark age and read it back; the result carries
            // the captured dictionary and the unavailable list.
            var fingerprintResult = await client.CallToolAsync(
                "funge_step",
                new Dictionary<string, object?>
                {
                    ["source"] = "\"ITRH\"4(T.@",
                    ["steps"] = 10,
                    ["fingerprints"] = new[] { "HRTI" },
                    ["fingerprintState"] = new Dictionary<string, string>
                    {
                        ["HRTI"] = "v1:0=424242",
                    },
                },
                cancellationToken: cancellation.Token);
            var fingerprintStructured = fingerprintResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(fingerprintStructured.GetProperty("status").GetString())
                .IsEqualTo("paused");
            await Assert.That(fingerprintStructured.GetProperty("fingerprintState")
                .GetProperty("HRTI").GetString()).StartsWith("v1:0=");
            await Assert.That(fingerprintStructured
                .GetProperty("fingerprintStateUnavailable").GetArrayLength()).IsEqualTo(0);
        }
        finally
        {
            await cancellation.CancelAsync();
            await serverTask;
        }
    }

    [Test]
    public async Task RunAsync_StepLimit_ReportsStepLimitAndSteps()
    {
        var result = await FungeMcpTools.RunAsync("1.1.1.@", maxSteps: 3);

        await Assert.That(result.Status).IsEqualTo("step_limit");
        await Assert.That(result.OutputText).IsEqualTo("1 ");
        await Assert.That(result.ExitCode).IsNull();
        await Assert.That(result.Steps).IsEqualTo(3);
        await Assert.That(result.Error).Contains("3");
    }

    [Test]
    public async Task RunAsync_StepsCountedOnCompletion()
    {
        var result = await FungeMcpTools.RunAsync("12+.@");

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.Steps).IsEqualTo(5);
    }

    [Test]
    public async Task RunAsync_NonPositiveMaxSteps_IsInvalidRequest()
    {
        var result = await FungeMcpTools.RunAsync("@", maxSteps: 0);

        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Steps).IsEqualTo(0);
    }

    [Test]
    public async Task RunAsync_MaxStepsAboveCap_IsCapped()
    {
        var result = await FungeMcpTools.RunAsync("@", maxSteps: long.MaxValue);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.Steps).IsEqualTo(1);
    }

    [Test]
    public async Task Fingerprints_ListsSandboxSafe32WithDescriptions()
    {
        var result = FungeMcpTools.Fingerprints();
        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.Error).IsNull();
        await Assert.That(result.Fingerprints.Length).IsEqualTo(32);
        var names = result.Fingerprints.Select(static f => f.Name).ToArray();
        foreach (var blocked in new[] { "DIRF", "EVAR", "FILE", "SOCK", "TURT" })
            await Assert.That(names.Contains(blocked)).IsFalse();
        var total = 0;
        foreach (var fingerprint in result.Fingerprints)
        {
            await Assert.That(string.IsNullOrWhiteSpace(fingerprint.Summary)).IsFalse();
            foreach (var instruction in fingerprint.Instructions)
            {
                total++;
                await Assert.That(string.IsNullOrWhiteSpace(
                    instruction.Description)).IsFalse();
            }
        }
        // 322 standard instructions minus the excluded five's
        // (DIRF 3 + EVAR 4 + FILE 9 + SOCK 10 + TURT 15), plus NULL's 26.
        await Assert.That(total).IsEqualTo(322 - 41 + 26);
    }

    [Test]
    public async Task Fingerprints_NameNarrowsCaseInsensitively()
    {
        var result = FungeMcpTools.Fingerprints(" mode ");
        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.Fingerprints.Length).IsEqualTo(1);
        await Assert.That(result.Fingerprints[0].Name).IsEqualTo("MODE");
        await Assert.That(result.Fingerprints[0].Handprint).IsEqualTo("0x4D4F4445");
        await Assert.That(result.Fingerprints[0].Instructions
            .Select(static i => i.Letter).ToArray())
            .IsEquivalentTo(["H", "I", "Q", "S"]);
        await Assert.That(result.Fingerprints[0].Instructions[0].Effects)
            .Contains("Mode");
    }

    [Test]
    public async Task Fingerprints_BlockedAndUnknownNamesAreInvalidRequest()
    {
        foreach (var blocked in new[] { "DIRF", "EVAR", "FILE", "SOCK", "TURT", "file" })
        {
            var result = FungeMcpTools.Fingerprints(blocked);
            await Assert.That(result.Status).IsEqualTo("invalid_request");
            await Assert.That(result.Fingerprints.Length).IsEqualTo(0);
            await Assert.That(result.Error).Contains("cannot be enabled through MCP");
            await Assert.That(result.Error).Contains("Allowed:");
        }
        var unknown = FungeMcpTools.Fingerprints("NOPE");
        await Assert.That(unknown.Status).IsEqualTo("invalid_request");
        await Assert.That(unknown.Fingerprints.Length).IsEqualTo(0);
        await Assert.That(unknown.Error).Contains("unknown fingerprint 'NOPE'. Allowed:");
    }
}
