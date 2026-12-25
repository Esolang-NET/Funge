using Esolang.Funge.Interpreter.Step;
using Esolang.Funge.Parser;
using Esolang.Funge.Processor;
using Esolang.Interpreter;
using System.Collections;
using System.CommandLine;

namespace Esolang.Funge.Interpreter;

/// <summary>
/// Extension methods that compose the dotnet-funge CLI commands:
/// the root run command, the <c>step</c> subcommand, the
/// <c>fingerprints</c> catalog subcommand, and the <c>state</c>
/// subcommand (state token &lt;-&gt; JSON conversion). The executing commands
/// through the shared engine in <c>Esolang.Funge.Interpreter.Step</c>
/// (the same engine behind <c>dotnet-funge-mcp</c>) whenever state
/// tokens, step limits, supplied input, or fingerprint state are
/// involved; a plain root run keeps the historical console-connected
/// behavior.
/// </summary>
public static class FungeInterpreterExtensions
{
    // CLI host policy: the user's own machine, so no fingerprint
    // allowlist, no resource limits, and loose fingerprint-state
    // caps. Host gates are opt-in per invocation (--allow-* flags,
    // default all disabled, like fingerprints): a resumed token's
    // stored gates are audit information and never enable host
    // access by themselves. MCP runs the same engine sandboxed.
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
    /// including the <c>step</c>, <c>fingerprints</c>, and
    /// <c>state</c> subcommands.
    /// </summary>
    public static T AddFungeCommands<T>(this T rootCommand)
        where T : Command
    {
        var root = new CliOptionSet(stepMode: false);
        rootCommand.Description =
            "Run Funge-98 (Befunge-98) programs. Use the step subcommand to " +
            "execute up to a step count and inspect the interpreter state, " +
            "the fingerprints subcommand to list the fingerprints that " +
            "can be enabled and what their instructions do, and the state " +
            "subcommand to print a state token as JSON or turn state JSON back into a token.";
        root.AddTo(rootCommand);
        rootCommand.SetAction(async (parseResult, cancellationToken) =>
        {
            var execution = root.Read(parseResult);
            if (!execution.UsesCoreEngine)
                return await RunLegacyAsync(execution, Console.Error, cancellationToken).ConfigureAwait(false);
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

        var fingerprintsNameArgument = new Argument<string?>("name")
        {
            Description = "Fingerprint name to explain in detail (for example BOOL); omit to list every fingerprint that can be enabled.",
            Arity = ArgumentArity.ZeroOrOne,
        };
        var fingerprintsJsonOption = new Option<bool>("--json")
        {
            Description = "Print the catalog as JSON (same shape as the MCP funge_fingerprints result) instead of the human display.",
        };
        var fingerprintsCommand = new Command("fingerprints",
            "List the fingerprints that can be enabled with --fingerprint-<name>, " +
            "or explain one fingerprint's instructions. The CLI can enable all " +
            "37 built-in fingerprints (the MCP server restricts itself to the " +
            "sandbox-safe 32).")
        {
            fingerprintsNameArgument,
            fingerprintsJsonOption,
        };
        fingerprintsCommand.SetAction(parseResult =>
            ExecuteFingerprints(
                parseResult.GetValue(fingerprintsNameArgument),
                parseResult.GetValue(fingerprintsJsonOption),
                Console.Out, Console.Error));
        rootCommand.Add(fingerprintsCommand);

        var stateTokenArgument = new Argument<string?>("token")
        {
            Description = "State token from a previous step/run result (or MCP funge_step/funge_run) to print as JSON. Nothing is executed. Omit it when using --from-json.",
            Arity = ArgumentArity.ZeroOrOne,
        };
        var stateFromJsonOption = new Option<string?>("--from-json")
        {
            Description = "Reverse direction: read a state JSON document (as printed by this subcommand, possibly edited) from this file (\"-\" reads standard input in full) and write the state token it describes to standard output. The document must embed the source (sr): a hash-only document (sh without sr), a truncated changed-cell list (x.sct), enabled host-access gates (gt), fingerprints outside the sandbox-safe allowlist (DIRF/EVAR/FILE/SOCK/TURT and unknown names), and a completed state (x.qt, or no live x.ip) are refused. Fingerprint-internal state (x.fs) is dropped with a warning unless --force is given. Cannot be combined with the token argument.",
        };
        var stateForceOption = new Option<bool>("--force")
        {
            Description = "With --from-json only: restore fingerprint-internal state (x.fs) into the issued token instead of dropping it with a warning. Force covers nothing else: gates, non-allowlist fingerprints, x.sct, hash-only and completed states are still refused, and structural validation still applies. MCP has no equivalent and never restores fingerprint state from JSON.",
        };
        var stateCommand = new Command("state",
            "Print a state token as compact JSON (the same envelope as the " +
            "MCP funge_state tool), or with --from-json turn a state JSON " +
            "document back into a state token: short keys, null/false/0 " +
            "omitted, the enabled fingerprints (fp) and host-access gates " +
            "(gt) always shown for audit. Fingerprint-internal state " +
            "(x.fs) is shown but not restored by the normal reverse path " +
            "(a warning is printed to stderr; --force restores it). " +
            "Nothing is executed.")
        {
            stateTokenArgument,
            stateFromJsonOption,
            stateForceOption,
        };
        stateCommand.SetAction(parseResult =>
            ExecuteState(
                parseResult.GetValue(stateTokenArgument),
                parseResult.GetValue(stateFromJsonOption),
                parseResult.GetValue(stateForceOption),
                Console.In, Console.Out, Console.Error));
        rootCommand.Add(stateCommand);

        return rootCommand;
    }

    // Fingerprint catalog display. Internal with explicit writers so
    // tests do not race on the global console. Without a name the
    // human display lists each fingerprint with its summary and
    // instruction letters; with a name it explains every instruction.
    // --json always prints the full structured catalog (the MCP
    // funge_fingerprints shape), narrowed to the named fingerprint
    // when one is given.
    internal static int ExecuteFingerprints(
        string? name, bool json, TextWriter stdout, TextWriter stderr)
    {
        var result = FingerprintCatalog.Build(FingerprintFactory.AllNames, name);
        if (json)
        {
            stdout.WriteLine(System.Text.Json.JsonSerializer.Serialize(
                result, FungeStepJsonContext.Default.FungeFingerprintsResult));
            return result.Status == "completed" ? 0 : 1;
        }
        if (result.Status != "completed")
        {
            stderr.WriteLine(result.Error);
            return 1;
        }
        foreach (var fingerprint in result.Fingerprints)
        {
            stdout.WriteLine(
                $"{fingerprint.Name} ({fingerprint.Handprint}): {fingerprint.Summary}");
            if (name is null)
            {
                stdout.WriteLine(
                    $"  instructions: {string.Join(" ", fingerprint.Instructions.Select(static i => i.Letter))}");
                continue;
            }
            foreach (var instruction in fingerprint.Instructions)
            {
                List<string> details = [];
                if (instruction.Operands.Length > 0)
                    details.Add($"operands: {string.Join(", ", instruction.Operands)}");
                if (instruction.Effects.Length > 0)
                    details.Add($"effects: {string.Join(", ", instruction.Effects)}");
                var suffix = details.Count > 0
                    ? $" ({string.Join("; ", details)})" : string.Empty;
                stdout.WriteLine(
                    $"  {instruction.Letter}  {instruction.Description ?? "(no description)"}{suffix}");
            }
        }
        return 0;
    }

    // State token <-> JSON conversion. Internal with explicit
    // streams so tests do not race on the global console. Decoding
    // applies no host policy: a token carrying host-access gates or
    // fingerprints the MCP server would reject still prints, because
    // seeing what a token carries is the point (nothing executes);
    // fingerprint-internal state (x.fs) is shown with a warning on
    // stderr, since the normal reverse path does not restore it.
    // Encoding (--from-json) reads the document from a file ("-" is
    // stdin in full), writes the token as the only stdout output,
    // and reports warnings/refusals on stderr with their codes;
    // --force restores x.fs and covers nothing else. Exit code 0 on
    // success, 1 on a refusal or a usage error.
    internal static int ExecuteState(
        string? token, string? fromJson, bool force,
        TextReader stdin, TextWriter stdout, TextWriter stderr)
    {
        if (fromJson is not null && token is not null)
        {
            stderr.WriteLine(
                "error: --from-json cannot be combined with a state token.");
            return 1;
        }
        if (fromJson is null && token is null)
        {
            stderr.WriteLine(
                "error: Specify either a state token to decode or --from-json to encode.");
            return 1;
        }
        if (force && fromJson is null)
        {
            stderr.WriteLine("error: --force requires --from-json.");
            return 1;
        }
        if (fromJson is not null && string.IsNullOrWhiteSpace(fromJson))
        {
            stderr.WriteLine(
                "error: --from-json requires a file path or \"-\" for standard input.");
            return 1;
        }
        if (fromJson is null)
        {
            if (!FungeStateJsonConversion.TryGetState(
                    token!, out var envelope, out var warnings))
            {
                WriteStateWarnings(warnings, success: false, stderr);
                return 1;
            }
            WriteStateWarnings(warnings, success: true, stderr);
            stdout.WriteLine(FungeStateTokenJson.Serialize(envelope));
            return 0;
        }
        string json;
        try
        {
            json = ReadStateJsonText(fromJson, stdin);
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException or ArgumentException
            or NotSupportedException)
        {
            stderr.WriteLine($"error: {ex.Message}");
            return 1;
        }
        var encoded = FungeStateJsonConversion.TrySetState(
            json, force, out var issued, out var encodeWarnings);
        WriteStateWarnings(encodeWarnings, encoded, stderr);
        if (!encoded)
            return 1;
        stdout.WriteLine(issued);
        return 0;
    }

    static void WriteStateWarnings(
        IReadOnlyList<FungeStateJsonWarning> warnings, bool success,
        TextWriter stderr)
    {
        foreach (var warning in warnings)
        {
            stderr.WriteLine(
                $"{(success ? "warning" : "error")}: [{warning.Code}] {warning.Message}");
        }
    }

    // Reads state JSON from a file ("-" is stdin), capping the read
    // just past the accepted document length so a huge file or
    // stream is refused by TrySetState instead of being buffered
    // whole first. A leading byte-order mark is stripped on both
    // paths (the file reader already consumes one; stdin text may
    // still carry it).
    static string ReadStateJsonText(string fromJson, TextReader stdin)
    {
        using var fileReader = fromJson == "-"
            ? null
            : new StreamReader(File.OpenRead(fromJson));
        var reader = fileReader ?? stdin;
        var builder = new System.Text.StringBuilder();
        var buffer = new char[8192];
        int read;
        while (builder.Length <= FungeStateJsonConversion.MaxJsonLength
            && (read = reader.Read(buffer, 0, Math.Min(
                buffer.Length,
                FungeStateJsonConversion.MaxJsonLength + 1 - builder.Length))) > 0)
        {
            builder.Append(buffer, 0, read);
        }
        var text = builder.ToString();
        return text.StartsWith('\uFEFF') ? text[1..] : text;
    }

    // Historical root run: console-connected stdin/stdout, exactly
    // one of --path/--source, exit code from q. Kept for invocations
    // that use none of the core-engine options (the --allow-* gate
    // flags alone stay on this path, so interactive console I/O is
    // preserved). Gates come from the flags, default disabled; a
    // disabled instruction reflects and warns on stderr once per
    // gate, naming the flag that enables it. Internal with an
    // explicit stderr so tests do not race on the global console.
    internal static async Task<int> RunLegacyAsync(
        CliExecution execution, TextWriter stderr, CancellationToken cancellationToken)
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

            var warned = new HashSet<char>();
            var proc = new FungeProcessor(space, new FungeProcessorOptions
            {
                CommandLineArguments = [inputArgument],
                EnvironmentVariables = env,
                Fingerprints = fingerprints is { Length: > 0 } ? fingerprints : null,
                EnableSystemExecution = execution.Gates.SystemExecution,
                EnableFileInput = execution.Gates.FileInput,
                EnableFileOutput = execution.Gates.FileOutput,
                DisabledInstructionBehavior =
                    FungeDisabledInstructionBehavior.Reflect,
                OnInstructionDisabled = disabled =>
                {
                    if (!warned.Add(disabled.Instruction))
                        return;
                    var warning = FungeGateWarnings.Create(disabled);
                    stderr.WriteLine($"warning: [{warning.Code}] {warning.Message}");
                },
            });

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
    // The timeout-token override lets tests pre-cancel the budget
    // deterministically instead of racing a 1 ms timer against
    // token decoding.
    internal static async Task<int> ExecuteAsync(
        CliExecution execution,
        TextReader stdin,
        TextWriter stdout,
        TextWriter stderr,
        CancellationToken cancellationToken = default,
        CancellationToken? timeoutTokenOverride = null)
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

            using var timeoutSource = timeoutTokenOverride is null
                && execution.TimeoutMs is { } timeoutMs
                ? new CancellationTokenSource(timeoutMs)
                : null;
            var timeoutToken = timeoutTokenOverride ?? timeoutSource?.Token;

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
                    timeoutToken ?? CancellationToken.None, cancellationToken,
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
                timeoutToken,
                Gates: execution.Gates,
                // Live stderr warning once per gate, so a long run
                // warns before it ends; step --json keeps stderr
                // clean and carries the warnings in the JSON instead.
                OnWarning: execution.Json
                    ? null
                    : warning => stderr.WriteLine(
                        $"warning: [{warning.Code}] {warning.Message}"));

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
    string[]? FingerprintNames,
    // Host-access gates from the --allow-* flags (default all
    // disabled). Applies to fresh runs and resumes alike; a resumed
    // token's stored gates never widen it.
    FungeStateTokenGates Gates)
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
    readonly Option<bool> allowSystemExecutionOption = new(name: "--allow-system-execution")
    {
        Description = "Allow the = instruction to execute host shell commands. Disabled by default: a disabled = reflects and warns once (stderr, or the JSON warnings field with step --json). Applies to this invocation only, including when resuming a state token.",
    };
    readonly Option<bool> allowFileInputOption = new(name: "--allow-file-input")
    {
        Description = "Allow the i instruction to read files from the host filesystem. Disabled by default: a disabled i reflects and warns once (stderr, or the JSON warnings field with step --json). Applies to this invocation only, including when resuming a state token.",
    };
    readonly Option<bool> allowFileOutputOption = new(name: "--allow-file-output")
    {
        Description = "Allow the o instruction to write files to the host filesystem. Disabled by default: a disabled o reflects and warns once (stderr, or the JSON warnings field with step --json). Applies to this invocation only, including when resuming a state token.",
    };
    readonly Option<bool> allowAllOption = new(name: "--allow-all")
    {
        Description = "Allow all host-access gates (= system execution, i file input, o file output), as if --allow-system-execution --allow-file-input --allow-file-output were given. Does not enable fingerprints; those stay opt-in via --fingerprint-<name>.",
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
        command.Add(allowSystemExecutionOption);
        command.Add(allowFileInputOption);
        command.Add(allowFileOutputOption);
        command.Add(allowAllOption);
        foreach (var option in fingerprintsOptions.Options)
            command.Add(option);
    }

    internal CliExecution Read(ParseResult parseResult)
    {
        var (names, instances) = fingerprintsOptions.GetSelected(parseResult);
        var allowAll = parseResult.GetValue(allowAllOption);
        var gates = new FungeStateTokenGates(
            allowAll || parseResult.GetValue(allowSystemExecutionOption),
            allowAll || parseResult.GetValue(allowFileInputOption),
            allowAll || parseResult.GetValue(allowFileOutputOption));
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
            FingerprintNames: names.Length > 0 ? names : null,
            Gates: gates);
    }
}
