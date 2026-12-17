using Esolang.Funge.Interpreter.Step;
using Esolang.Funge.Parser;
using Esolang.Funge.Processor;
using Esolang.Interpreter;
using System.Collections;
using System.CommandLine;

namespace Esolang.Funge.Interpreter;

/// <summary>
/// Extension methods that compose the dotnet-funge CLI commands:
/// the root run command and the <c>step</c> subcommand. Both execute
/// through the shared engine in <c>Esolang.Funge.Interpreter.Step</c>
/// (the same engine behind <c>dotnet-funge-mcp</c>) whenever state
/// tokens, step limits, supplied input, or fingerprint state are
/// involved; a plain root run keeps the historical console-connected
/// behavior.
/// </summary>
public static class FungeInterpreterExtensions
{
    // CLI host policy: the user's own machine, so no fingerprint
    // allowlist, no resource limits, host gates enabled (a resumed
    // token's stored gates are applied as-is), and loose
    // fingerprint-state caps. MCP runs the same engine sandboxed.
    static readonly FungeHostPolicy Policy = new(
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

    /// <summary>
    /// Builds and returns the root command for the dotnet-funge tool,
    /// including the <c>step</c> subcommand.
    /// </summary>
    public static T AddFungeCommands<T>(this T rootCommand)
        where T : Command
    {
        var root = new CliOptionSet(stepMode: false);
        rootCommand.Description =
            "Run Funge-98 (Befunge-98) programs. Use the step subcommand to " +
            "execute up to a step count and inspect the interpreter state.";
        root.AddTo(rootCommand);
        rootCommand.SetAction(async (parseResult, cancellationToken) =>
        {
            var execution = root.Read(parseResult);
            if (!execution.UsesCoreEngine)
                return await RunLegacyAsync(execution, cancellationToken).ConfigureAwait(false);
            return await ExecuteAsync(execution, Console.In, Console.Out, Console.Error,
                cancellationToken).ConfigureAwait(false);
        });

        var step = new CliOptionSet(stepMode: true);
        var stepCommand = new Command("step",
            "Execute up to a step count and show the interpreter state " +
            "(same semantics and --json shape as the MCP funge_step tool). " +
            "Program output goes to stdout, the state display to stderr.");
        step.AddTo(stepCommand);
        stepCommand.SetAction(async (parseResult, cancellationToken) =>
            await ExecuteAsync(step.Read(parseResult), Console.In, Console.Out, Console.Error,
                cancellationToken).ConfigureAwait(false));
        rootCommand.Add(stepCommand);

        return rootCommand;
    }

    // Historical root run: console-connected stdin/stdout, exactly
    // one of --path/--source, exit code from q. Kept for invocations
    // that use none of the core-engine options.
    static async Task<int> RunLegacyAsync(CliExecution execution, CancellationToken cancellationToken)
    {
        var fingerprints = execution.Fingerprints;
        try
        {
            var hasPath = !string.IsNullOrWhiteSpace(execution.Path);
            var hasSource = execution.Source is not null;
            if (hasPath == hasSource)
            {
                Console.Error.WriteLine("Specify exactly one of --path/-p or --source/-s.");
                return 1;
            }

            var space = hasPath
                ? FungeParser.ParseFile(execution.Path!, cancellationToken)
                : FungeParser.Parse(execution.Source!, cancellationToken);
            var env = Environment.GetEnvironmentVariables()
                .Cast<DictionaryEntry>()
                .Select(static entry => $"{entry.Key}={entry.Value}");
            var inputArgument = hasPath ? execution.Path! : "<inline-source>";

            var proc = new FungeProcessor(
                space,
                commandLineArguments: [inputArgument],
                environmentVariables: env,
                fingerprints: fingerprints is { Length: > 0 } ? fingerprints : null);

            return await proc.RunToConsoleAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await DisposeFingerprintsAsync(fingerprints).ConfigureAwait(false);
        }
    }

    // Core-engine execution for the step subcommand and for root
    // runs using --state/--max-steps/--input/--fingerprint-state and
    // friends. Internal with explicit streams so tests do not race
    // on the global console.
    internal static async Task<int> ExecuteAsync(
        CliExecution execution,
        TextReader stdin,
        TextWriter stdout,
        TextWriter stderr,
        CancellationToken cancellationToken = default)
    {
        var suppliedFingerprints = execution.Fingerprints ?? [];
        var engineOwnsSupplied = false;
        try
        {
            if (Validate(execution) is { } validationError)
                return await CliReporting.ReportInvalidAsync(execution, validationError, stdout, stderr)
                    .ConfigureAwait(false);

            var source = execution.Source;
            if (execution.Path is not null)
            {
                try
                {
                    source = await File.ReadAllTextAsync(execution.Path, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                    or ArgumentException or NotSupportedException)
                {
                    return await CliReporting.ReportInvalidAsync(execution,
                        $"cannot read source file '{execution.Path}': {ex.Message}", stdout, stderr)
                        .ConfigureAwait(false);
                }
            }
            if (source is { Length: 0 })
            {
                return await CliReporting.ReportInvalidAsync(execution,
                    "source must not be empty.", stdout, stderr).ConfigureAwait(false);
            }

            var input = execution.Input ?? string.Empty;
            if (input == "-")
                input = await stdin.ReadToEndAsync(cancellationToken).ConfigureAwait(false);

            Dictionary<string, string>? fingerprintState = null;
            if (execution.FingerprintStatePath is { } fingerprintStatePath)
            {
                var (parsed, parseError) = await CliReporting.ReadFingerprintStateAsync(
                    fingerprintStatePath, stdin, cancellationToken).ConfigureAwait(false);
                if (parseError is not null)
                    return await CliReporting.ReportInvalidAsync(execution, parseError, stdout, stderr)
                        .ConfigureAwait(false);
                fingerprintState = parsed;
            }

            using var timeoutSource = execution.TimeoutMs is { } timeoutMs
                ? new CancellationTokenSource(timeoutMs)
                : null;

            FungeStateTokenData? resume = null;
            var fingerprintNames = execution.FingerprintNames;
            var fingerprints = suppliedFingerprints;
            var inputClosed = execution.InputClosed;
            if (execution.State is { } state)
            {
                // The --input-closed flag can only declare closure,
                // never reopen: absent means "not declared by this
                // call" (null), so a token's stored declaration
                // stands unless the flag closes it now.
                var resolved = FungeStepEngine.ResolveStateToken(
                    state, source, input, execution.FingerprintNames,
                    execution.InputClosed ? true : null,
                    Policy, validateSource: static source => source.Length == 0 ? "source must not be empty." : null,
                    timeoutSource?.Token ?? CancellationToken.None, cancellationToken,
                    execution.TimeoutMs);
                if (resolved.TimedOut)
                {
                    return await CliReporting.ReportTimeoutAsync(execution, stdout, stderr)
                        .ConfigureAwait(false);
                }
                if (resolved.Error is { } resolveError)
                {
                    return await CliReporting.ReportInvalidAsync(execution, resolveError, stdout, stderr,
                        resolved.Data).ConfigureAwait(false);
                }
                resume = resolved.Data;
                source = resolved.Source;
                fingerprints = resolved.Fingerprints!;
                fingerprintNames = resolved.FingerprintNames;
                inputClosed = resolved.EffectiveInputClosed;
            }
            else
            {
                engineOwnsSupplied = true;
            }

            var env = Environment.GetEnvironmentVariables()
                .Cast<DictionaryEntry>()
                .Select(static entry => $"{entry.Key}={entry.Value}")
                .ToArray();
            var inputArgument = execution.Path
                ?? (execution.Source is not null ? "<inline-source>" : "<state-token>");
            var request = new FungeExecutionRequest(
                source!, input, fingerprints, fingerprintNames, inputClosed,
                execution.TimeoutMs, execution.MaxOutputBytes,
                IncludeStateSource: true, resume, fingerprintState,
                [inputArgument], env, Policy, cancellationToken,
                timeoutSource?.Token);

            if (execution.StepMode)
            {
                var requestedSteps = resume is null
                    ? execution.Steps ?? 1000
                    : FungeStepEngine.SaturatingAdd(
                        resume.Steps, execution.AdvanceSteps ?? 1000);
                var result = await FungeStepEngine.StepAsync(request, requestedSteps)
                    .ConfigureAwait(false);
                return await CliReporting.ReportStepAsync(execution, result, stdout, stderr)
                    .ConfigureAwait(false);
            }
            var runResult = await FungeStepEngine.RunAsync(request, execution.MaxSteps)
                .ConfigureAwait(false);
            return await CliReporting.ReportRunAsync(execution, runResult, stdout, stderr)
                .ConfigureAwait(false);
        }
        finally
        {
            if (!engineOwnsSupplied)
                await DisposeFingerprintsAsync(suppliedFingerprints).ConfigureAwait(false);
        }
    }

    static string? Validate(CliExecution execution)
    {
        if (execution.Path is not null && execution.Source is not null)
            return "Specify at most one of --path/-p or --source/-s.";
        if (execution.State is null && execution.Path is null && execution.Source is null)
            return "Specify exactly one of --path/-p or --source/-s (or --state to resume a state token).";
        if (execution.Steps is < 0 || execution.AdvanceSteps is < 0)
            return "--steps and --advance-steps must not be negative.";
        if (execution.State is not null && execution.Steps is not null)
            return "--steps and --state are mutually exclusive: pass --steps to re-execute " +
                "from the start, or --state with --advance-steps to resume.";
        if (execution.State is null && execution.AdvanceSteps is not null)
            return "--advance-steps requires --state.";
        if (execution.MaxSteps is <= 0)
            return "--max-steps must be positive when specified.";
        if (execution.TimeoutMs is <= 0)
            return "--timeout-ms must be positive when specified.";
        if (execution.MaxOutputBytes is <= 0)
            return "--max-output-bytes must be positive when specified.";
        if (execution.Input == "-" && execution.FingerprintStatePath == "-")
            return "--input - and --fingerprint-state - both read stdin; supply one of them another way.";
        return null;
    }

    // Exit codes: completed = q value, paused/step_limit/output_limit
    // = 0, waiting_input = 3, timeout = 124, invalid/runtime = 1.
    // A completed q value can collide with 3/124/1; --json status
    // disambiguates.
    internal static int ExitCodeFor(string status, int? exitCode) => status switch
    {
        "completed" => exitCode ?? 0,
        "waiting_input" => 3,
        "timeout" => 124,
        "invalid_request" or "runtime_error" => 1,
        _ => 0,
    };

    // Internal seam so both disposal shapes stay covered: the CLI's
    // own fingerprint set currently has no IAsyncDisposable-only
    // member, but the disposal contract must not silently drop one.
    internal static async Task DisposeFingerprintsAsync(IEnumerable<IFingerprint>? fingerprints)
    {
        if (fingerprints is not null)
            await FingerprintFactory.DisposeAsync(fingerprints).ConfigureAwait(false);
    }
}

// Parsed CLI values for one invocation, separated from
// System.CommandLine so execution can be tested with explicit
// streams and fingerprint instances.
sealed record CliExecution(
    bool StepMode,
    string? Path,
    string? Source,
    string? State,
    long? Steps,
    long? AdvanceSteps,
    long? MaxSteps,
    string? Input,
    bool InputClosed,
    bool Json,
    int? TimeoutMs,
    int? MaxOutputBytes,
    string? FingerprintStatePath,
    string? DumpFingerprintStatePath,
    IFingerprint[]? Fingerprints,
    string[]? FingerprintNames)
{
    // Root runs use the core engine only when an option that needs
    // it is present; otherwise the historical console path applies.
    internal bool UsesCoreEngine =>
        StepMode || State is not null || MaxSteps is not null || Input is not null
        || InputClosed || TimeoutMs is not null || MaxOutputBytes is not null
        || FingerprintStatePath is not null || DumpFingerprintStatePath is not null;
}

// One command's option set. Root and step each get their own option
// objects (System.CommandLine options belong to one command).
sealed class CliOptionSet(bool stepMode)
{
    readonly Option<string?> pathOption = new(name: "--path", aliases: ["-p"])
    {
        Description = "Path to a Funge-98 source file (.b98).",
    };
    readonly Option<string?> sourceOption = new(name: "--source", aliases: ["-s"])
    {
        Description = "Inline Funge-98 source code. Newlines are supported.",
    };
    readonly Option<string?> stateOption = new(name: "--state")
    {
        Description = "State token from a previous step/run result (or MCP funge_step/funge_run) to resume from; source may then be omitted.",
    };
    readonly Option<long?> stepsOption = new(name: "--steps")
    {
        Description = "Total step count to reach from the start (default 1000; 0 shows the initial state). Mutually exclusive with --state.",
    };
    readonly Option<long?> advanceStepsOption = new(name: "--advance-steps")
    {
        Description = "Steps to execute from --state (default 1000; 0 re-observes the token state).",
    };
    readonly Option<long?> maxStepsOption = new(name: "--max-steps")
    {
        Description = "Maximum steps executed by this run; on step_limit a resumable stateToken is printed to stderr.",
    };
    readonly Option<string?> inputOption = new(name: "--input")
    {
        Description = "Input text in full (or, with --state, from the token's inputConsumed offset). \"-\" reads stdin to end. Exhausting it stops with waiting_input unless --input-closed.",
    };
    readonly Option<bool> inputClosedOption = new(name: "--input-closed")
    {
        Description = "Declare the input complete: reads past the end reflect instead of waiting_input.",
    };
    readonly Option<bool> jsonOption = new(name: "--json")
    {
        Description = "Print the result as JSON (same shape as the MCP funge_step result, including stateToken) instead of the human display.",
    };
    readonly Option<int?> timeoutMsOption = new(name: "--timeout-ms")
    {
        Description = "Execution timeout in milliseconds (default: none; Ctrl+C stops).",
    };
    readonly Option<int?> maxOutputBytesOption = new(name: "--max-output-bytes")
    {
        Description = "Maximum output bytes (default: unlimited).",
    };
    readonly Option<string?> fingerprintStateOption = new(name: "--fingerprint-state")
    {
        Description = "JSON file mapping handprint names to fingerprint state strings to restore before execution (\"-\" reads stdin). Overrides a resumed token's fingerprint state.",
    };
    readonly Option<string?> dumpFingerprintStateOption = new(name: "--dump-fingerprint-state")
    {
        Description = "Write captured fingerprint state as JSON to this file (\"-\" writes to stdout after the program output).",
    };
    readonly FingerprintsOptions fingerprintsOptions = new();

    internal void AddTo(Command command)
    {
        command.Add(pathOption);
        command.Add(sourceOption);
        command.Add(stateOption);
        if (stepMode)
        {
            command.Add(stepsOption);
            command.Add(advanceStepsOption);
        }
        else
        {
            command.Add(maxStepsOption);
        }
        command.Add(inputOption);
        command.Add(inputClosedOption);
        if (stepMode)
            command.Add(jsonOption);
        command.Add(timeoutMsOption);
        command.Add(maxOutputBytesOption);
        command.Add(fingerprintStateOption);
        command.Add(dumpFingerprintStateOption);
        foreach (var option in fingerprintsOptions.Options)
            command.Add(option);
    }

    internal CliExecution Read(ParseResult parseResult)
    {
        var (names, instances) = fingerprintsOptions.GetSelected(parseResult);
        return new CliExecution(
            StepMode: stepMode,
            Path: parseResult.GetValue(pathOption),
            Source: parseResult.GetValue(sourceOption),
            State: parseResult.GetValue(stateOption),
            Steps: stepMode ? parseResult.GetValue(stepsOption) : null,
            AdvanceSteps: stepMode ? parseResult.GetValue(advanceStepsOption) : null,
            MaxSteps: stepMode ? null : parseResult.GetValue(maxStepsOption),
            Input: parseResult.GetValue(inputOption),
            InputClosed: parseResult.GetValue(inputClosedOption),
            Json: stepMode && parseResult.GetValue(jsonOption),
            TimeoutMs: parseResult.GetValue(timeoutMsOption),
            MaxOutputBytes: parseResult.GetValue(maxOutputBytesOption),
            FingerprintStatePath: parseResult.GetValue(fingerprintStateOption),
            DumpFingerprintStatePath: parseResult.GetValue(dumpFingerprintStateOption),
            Fingerprints: instances.Length > 0 ? instances : null,
            FingerprintNames: names.Length > 0 ? names : null);
    }
}
