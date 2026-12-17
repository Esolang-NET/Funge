using Esolang.Funge.Interpreter.Step;
using Esolang.Funge.Processor;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Esolang.Funge.Interpreter;

// Result reporting for core-engine CLI executions: program output to
// stdout, human state display to stderr, --json (step only) as the
// identical MCP funge_step result shape on stdout, and fingerprint
// state dump files.
static class CliReporting
{
    internal static async Task<int> ReportInvalidAsync(
        CliExecution execution, string error, TextWriter stdout, TextWriter stderr,
        FungeStateTokenData? data = null)
    {
        if (execution.StepMode && execution.Json)
        {
            var requestedSteps = data is not null
                ? FungeStepEngine.SaturatingAdd(data.Steps,
                    Math.Max(0, execution.AdvanceSteps ?? 1000))
                : Math.Max(0, execution.Steps ?? execution.AdvanceSteps ?? 1000);
            var result = new FungeStepResult(
                "invalid_request", string.Empty, data?.Steps ?? 0, requestedSteps,
                false, data?.InputConsumed ?? 0, null, null, null, error, null, null, [], []);
            await WriteJsonAsync(result, stdout).ConfigureAwait(false);
        }
        else
        {
            await stderr.WriteLineAsync($"error: {error}").ConfigureAwait(false);
        }
        return 1;
    }

    internal static async Task<int> ReportTimeoutAsync(
        CliExecution execution, TextWriter stdout, TextWriter stderr)
    {
        var error = $"Execution timed out after {execution.TimeoutMs} ms.";
        if (execution.StepMode && execution.Json)
        {
            var result = new FungeStepResult(
                "timeout", string.Empty, 0, execution.AdvanceSteps ?? 1000,
                false, 0, null, null, null, error, null,
                "No resumable state was captured before the timeout.", [], []);
            await WriteJsonAsync(result, stdout).ConfigureAwait(false);
        }
        else
        {
            await stderr.WriteLineAsync("status: timeout").ConfigureAwait(false);
            await stderr.WriteLineAsync($"error: {error}").ConfigureAwait(false);
        }
        return 124;
    }

    internal static async Task<int> ReportStepAsync(
        CliExecution execution, FungeStepResult result, TextWriter stdout, TextWriter stderr)
    {
        if (execution.Json)
        {
            await WriteJsonAsync(result, stdout).ConfigureAwait(false);
        }
        else
        {
            await stdout.WriteAsync(result.OutputText).ConfigureAwait(false);
            await stdout.FlushAsync().ConfigureAwait(false);
            await WriteStepDisplayAsync(result, stderr).ConfigureAwait(false);
        }
        // An invalid request never executed: do not clobber a dump
        // file with an empty dictionary.
        var dumpExit = result.Status == "invalid_request"
            ? null
            : await DumpFingerprintStateAsync(
                execution, result.FingerprintState, stdout, stderr).ConfigureAwait(false);
        return dumpExit ?? FungeInterpreterExtensions.ExitCodeFor(result.Status, result.ExitCode);
    }

    internal static async Task<int> ReportRunAsync(
        CliExecution execution, FungeRunResult result, TextWriter stdout, TextWriter stderr)
    {
        await stdout.WriteAsync(result.OutputText).ConfigureAwait(false);
        await stdout.FlushAsync().ConfigureAwait(false);
        if (result.Status != "completed")
        {
            await stderr.WriteLineAsync(
                $"status: {result.Status} (steps {result.Steps})").ConfigureAwait(false);
            if (result.Error is not null)
                await stderr.WriteLineAsync($"error: {result.Error}").ConfigureAwait(false);
            if (result.WaitingForInput is { } waiting)
                await stderr.WriteLineAsync($"waiting for input: {DescribeWaiting(waiting)}")
                    .ConfigureAwait(false);
            await stderr.WriteLineAsync(
                $"input consumed: {result.InputConsumed} chars").ConfigureAwait(false);
            if (result.StateToken is not null)
                await stderr.WriteLineAsync($"stateToken: {result.StateToken}")
                    .ConfigureAwait(false);
            else if (result.StateTokenUnavailableReason is not null)
                await stderr.WriteLineAsync(
                    $"stateToken unavailable: {result.StateTokenUnavailableReason}")
                    .ConfigureAwait(false);
        }
        foreach (var entry in result.FingerprintStateUnavailable)
        {
            await stderr.WriteLineAsync(
                $"fingerprint state unavailable: {entry.Handprint}: {entry.Reason}")
                .ConfigureAwait(false);
        }
        var dumpExit = result.Status == "invalid_request"
            ? null
            : await DumpFingerprintStateAsync(
                execution, result.FingerprintState, stdout, stderr).ConfigureAwait(false);
        return dumpExit ?? FungeInterpreterExtensions.ExitCodeFor(result.Status, result.ExitCode);
    }

    static async Task WriteJsonAsync(FungeStepResult result, TextWriter stdout)
    {
        var json = JsonSerializer.Serialize(result, FungeStepJsonContext.Default.FungeStepResult);
        await stdout.WriteLineAsync(json).ConfigureAwait(false);
    }

    // Writes the captured fingerprint state as a JSON object
    // (handprint name -> string), the same shape
    // --fingerprint-state reads. "-" writes to stdout after the
    // program output (in step --json mode the dictionary is already
    // in the result, so nothing extra is written). Unavailable
    // fingerprints are reported on stderr; a write failure returns
    // exit code 1.
    static async Task<int?> DumpFingerprintStateAsync(
        CliExecution execution,
        Dictionary<string, string> fingerprintState,
        TextWriter stdout,
        TextWriter stderr)
    {
        if (execution.DumpFingerprintStatePath is not { } path)
            return null;
        var sorted = new Dictionary<string, string>(
            fingerprintState.OrderBy(static pair => pair.Key, StringComparer.Ordinal),
            StringComparer.Ordinal);
        var json = JsonSerializer.Serialize(sorted,
            FungeStepJsonContext.Default.DictionaryStringString);
        if (path == "-")
        {
            if (!(execution.StepMode && execution.Json))
                await stdout.WriteLineAsync(json).ConfigureAwait(false);
            return null;
        }
        try
        {
            await File.WriteAllTextAsync(path, json + "\n").ConfigureAwait(false);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            await stderr.WriteLineAsync(
                $"error: cannot write fingerprint state file '{path}': {ex.Message}")
                .ConfigureAwait(false);
            return 1;
        }
    }

    internal static async Task<(Dictionary<string, string>? State, string? Error)>
        ReadFingerprintStateAsync(string path, TextReader stdin, CancellationToken cancellationToken)
    {
        string text;
        try
        {
            text = path == "-"
                ? await stdin.ReadToEndAsync(cancellationToken).ConfigureAwait(false)
                : await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return (null, $"cannot read fingerprint state file '{path}': {ex.Message}");
        }
        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return (null, "fingerprint state must be a JSON object mapping handprint names to strings.");
            var state = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.String)
                    return (null, $"fingerprint state '{property.Name}' must be a string.");
                if (!state.TryAdd(property.Name, property.Value.GetString()!))
                    return (null, $"fingerprint state contains duplicate entry '{property.Name}'.");
            }
            return (state, null);
        }
        catch (JsonException ex)
        {
            return (null, $"fingerprint state is not valid JSON: {ex.Message}");
        }
    }

    static async Task WriteStepDisplayAsync(FungeStepResult result, TextWriter stderr)
    {
        var builder = new StringBuilder();
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"status: {result.Status} (steps {result.Steps}/{result.RequestedSteps})");
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"output: {Encoding.UTF8.GetByteCount(result.OutputText)} bytes (stdout)");
        if (result.Error is not null)
            builder.AppendLine($"error: {result.Error}");
        if (result.WaitingForInput is { } waiting)
            builder.AppendLine($"waiting for input: {DescribeWaiting(waiting)}");
        if (result.ExitCode is { } exitCode)
            builder.AppendLine(CultureInfo.InvariantCulture, $"exit code: {exitCode}");
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"input consumed: {result.InputConsumed} chars");
        if (result.State is { } state)
        {
            builder.AppendLine(state.LastStep is { } last
                ? $"last step: IP {last.InstructionPointerId} {DescribeCell(last.Cell, last.CellChar)} at {DescribePosition(last.Position)}"
                : "last step: -");
            builder.AppendLine(CultureInfo.InvariantCulture,
                $"instruction pointers ({state.InstructionPointers.Length} of {state.InstructionPointerCount}):");
            foreach (var ip in state.InstructionPointers)
            {
                var modes = new List<string>(ip.Modes);
                if (ip.StringMode)
                    modes.Add("string");
                if (ip.IsStopped)
                    modes.Add("stopped");
                builder.AppendLine(CultureInfo.InvariantCulture,
                    $"  #{ip.Id} pos {DescribePosition(ip.Position)} delta {DescribePosition(ip.Delta)} " +
                    $"offset {DescribePosition(ip.Offset)} modes: {(modes.Count > 0 ? string.Join(", ", modes) : "-")} " +
                    $"semantics: {(ip.Semantics.Length > 0 ? string.Join(", ", ip.Semantics) : "-")}");
                builder.AppendLine(CultureInfo.InvariantCulture,
                    $"     stack stack ({ip.StackCount} {(ip.StackCount == 1 ? "stack" : "stacks")}" +
                    $"{(ip.StackTruncated ? ", truncated" : string.Empty)}): " +
                    $"[{string.Join(", ", ip.StackStack.Select(static stack => $"[{string.Join(", ", stack)}]"))}]");
            }
            builder.AppendLine(CultureInfo.InvariantCulture,
                $"space changes ({state.SpaceChanges.Length} of {state.SpaceChangeCount}):");
            foreach (var change in state.SpaceChanges)
            {
                builder.AppendLine(
                    $"  {DescribePosition(change.Position)} = {DescribeCell(change.Cell, change.CellChar)}");
            }
        }
        builder.AppendLine(result.FingerprintState.Count > 0
            ? $"fingerprint state: {string.Join(", ", result.FingerprintState.Keys.OrderBy(static key => key, StringComparer.Ordinal))}"
            : "fingerprint state: -");
        foreach (var unavailable in result.FingerprintStateUnavailable)
            builder.AppendLine($"fingerprint state unavailable: {unavailable.Handprint}: {unavailable.Reason}");
        if (result.StateToken is not null)
            builder.AppendLine($"stateToken: {result.StateToken}");
        else if (result.StateTokenUnavailableReason is not null)
            builder.AppendLine($"stateToken unavailable: {result.StateTokenUnavailableReason}");
        await stderr.WriteAsync(builder.ToString()).ConfigureAwait(false);
    }

    static string DescribeWaiting(FungeStepWaitingForInput waiting)
        => waiting.InstructionPointerId is { } id
            ? $"{waiting.Kind} at IP {id} {DescribePosition(waiting.Position!)} {DescribeCell(waiting.Cell!.Value, waiting.CellChar)}"
            : waiting.Kind;

    static string DescribePosition(FungeStepPosition position)
        => $"({position.X}, {position.Y}, {position.Z})";

    static string DescribeCell(int cell, string? cellChar)
        => cellChar is not null ? $"'{cellChar}' ({cell})" : cell.ToString(CultureInfo.InvariantCulture);
}
