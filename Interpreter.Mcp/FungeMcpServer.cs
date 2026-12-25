using Esolang.Funge.Interpreter.Step;
using Esolang.Funge.Processor;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json;

namespace Esolang.Funge.Interpreter.Mcp;

// MCP host over the shared run/step engine (Interpreter.Step): this
// file owns the tool surface, validation, clamping, and the sandbox
// policy; execution semantics and result shapes are shared with the
// dotnet-funge CLI.

/// <summary>
/// MCP tools exposed by <c>dotnet-funge-mcp</c>.
/// </summary>
[McpServerToolType]
public static class FungeMcpTools
{
    /// <summary>Default execution timeout in milliseconds.</summary>
    public const int DefaultTimeoutMs = 5_000;
    /// <summary>Server-side cap for the execution timeout in milliseconds.</summary>
    public const int TimeoutMsCap = 30_000;
    /// <summary>Default maximum number of output bytes returned.</summary>
    public const int DefaultMaxOutputBytes = 65_536;
    /// <summary>Server-side cap for the maximum number of output bytes returned.</summary>
    public const int MaxOutputBytesCap = 1_048_576;
    /// <summary>Default maximum number of executed steps.</summary>
    public const long DefaultMaxSteps = 10_000_000;
    /// <summary>Server-side cap for the maximum number of executed steps.</summary>
    public const long MaxStepsCap = 100_000_000;
    /// <summary>Maximum accepted source length in characters.</summary>
    public const int MaxSourceLength = FungeStateTokenCodec.MaxSourceLength;
    /// <summary>Maximum accepted input length in characters.</summary>
    public const int MaxInputLength = 65_536;
    /// <summary>Default total step count for <c>funge_step</c>.</summary>
    public const long DefaultSteps = 1_000;
    /// <summary>Maximum instruction pointers reported in a <c>funge_step</c> state.</summary>
    public const int MaxStateInstructionPointers = FungeStepEngine.MaxStateInstructionPointers;
    /// <summary>Maximum stacks per instruction pointer reported in a <c>funge_step</c> state.</summary>
    public const int MaxStateStacksPerInstructionPointer = FungeStepEngine.MaxStateStacksPerInstructionPointer;
    /// <summary>Maximum elements per stack reported in a <c>funge_step</c> state.</summary>
    public const int MaxStateStackElementsPerStack = FungeStepEngine.MaxStateStackElementsPerStack;
    /// <summary>Maximum changed funge-space cells reported in a <c>funge_step</c> state.</summary>
    public const int MaxStateSpaceChanges = FungeStepEngine.MaxStateSpaceChanges;
    /// <summary>Maximum entries in a <c>fingerprintState</c> dictionary.</summary>
    public const int MaxFingerprintStateEntries = 64;
    /// <summary>Maximum length of one <c>fingerprintState</c> value in characters.</summary>
    public const int MaxFingerprintStateValueLength = 1_000_000;
    /// <summary>Maximum total length of <c>fingerprintState</c> values in characters.</summary>
    public const int MaxFingerprintStateTotalLength = 1_000_000;

    // Resource limits applied to every run (not client-adjustable). A short
    // program must not amplify into unbounded memory: single instructions
    // loop over stack-controlled counts ({ with a negative count pushes
    // that many zeroes, t doubles the IP count every tick), so time and
    // output limits alone do not bound memory. The cell caps align with
    // the 1,000,000-character source cap; the space cap additionally
    // leaves room for p rewrites on top of a maximum-size source.
    /// <summary>Maximum total stack cells across all instruction pointers.</summary>
    public const int MaxStackCells = 1_000_000;
    /// <summary>Maximum stored (non-space) funge-space cells.</summary>
    public const int MaxSpaceCells = 2_000_000;
    /// <summary>Maximum concurrently live instruction pointers.</summary>
    public const int MaxInstructionPointers = 10_000;
    /// <summary>Maximum cells/iterations processed by a single instruction.</summary>
    public const int MaxCellsPerInstruction = 1_000_000;
    /// <summary>Maximum number of fingerprint names accepted per request.</summary>
    public const int MaxFingerprintNames = 64;

    // Fingerprints that may be enabled through the MCP parameter. This is
    // the sandbox-safe set (StandardFingerprints.CreateSandboxSafe):
    // fingerprints performing filesystem, environment, or network I/O
    // (DIRF, EVAR, FILE, SOCK, TURT) are excluded and cannot be enabled
    // by the client. Names match the dotnet-funge --fingerprint-<name>
    // switches.
    static readonly string[] AllowedFingerprintNames =
        FingerprintFactory.SandboxSafeNames;

    static readonly string[] BlockedFingerprintNames =
        FingerprintFactory.BlockedNames;

    // Sandbox policy for the shared engine: host gates off (and
    // rejected inside state tokens), sandbox-safe fingerprint
    // allowlist, fixed resource limits, strict fingerprint-state
    // caps. The CLI runs the same engine with gates opt-in per
    // invocation (--allow-* flags) and no allowlist or limits.
    static readonly FungeHostPolicy Policy = new(
        RejectEnabledGates: true,
        AllowedFingerprintNames: new HashSet<string>(AllowedFingerprintNames, StringComparer.Ordinal),
        FingerprintNotAllowedError: static name => BlockedFingerprintNames.Contains(name)
            ? $"fingerprint '{name}' cannot be enabled through MCP " +
                "(it performs filesystem, environment, or network I/O)."
            : $"unknown fingerprint '{name}'. Allowed: {string.Join(", ", AllowedFingerprintNames)}.",
        MaxStackCells: MaxStackCells,
        MaxSpaceCells: MaxSpaceCells,
        MaxInstructionPointers: MaxInstructionPointers,
        MaxCellsPerInstruction: MaxCellsPerInstruction,
        MaxFingerprintStateEntries: MaxFingerprintStateEntries,
        MaxFingerprintStateValueLength: MaxFingerprintStateValueLength,
        MaxFingerprintStateTotalLength: MaxFingerprintStateTotalLength,
        MaxFingerprintStateEntryCount: 100_000,
        MaxFingerprintStateValueCount: 1_000_000);

    static FungeExecutionRequest Request(
        string source,
        string input,
        IFingerprint[] fingerprints,
        string[]? fingerprintNames,
        bool inputClosed,
        int timeoutMs,
        int maxOutputBytes,
        bool includeStateSource,
        FungeStateTokenData? resume,
        Dictionary<string, string>? fingerprintState,
        CancellationToken cancellationToken,
        CancellationToken? timeoutToken = null)
        => new(source, input, fingerprints, fingerprintNames, inputClosed,
            timeoutMs, maxOutputBytes, includeStateSource, resume, fingerprintState,
            // y must not leak host arguments or environment.
            CommandLineArguments: [], EnvironmentVariables: [],
            Policy, cancellationToken, timeoutToken,
            // Host gates are never enabled through MCP; a disabled
            // instruction reflects and warns in the result.
            Gates: FungeStateTokenGates.None);

    /// <summary>
    /// Runs a Funge-98 program once and returns its output, or resumes
    /// from a state token and runs from there up to the step limit.
    /// </summary>
    /// <param name="source">Funge-98 source code. Required without <paramref name="state"/>; with a source-embedding token it may be omitted or must match, and with a hash-only token it is required and must match the hash. Newlines separate rows; form feeds separate planes.</param>
    /// <param name="input">Optional input text: in full without <paramref name="state"/>, or the logical input starting at the token's cumulative inputConsumed offset when resuming. Character input (~) consumes one character; integer input (&amp;) consumes one line. Reads past the end reflect: input supplied to <c>funge_run</c> is always declared complete.</param>
    /// <param name="fingerprints">Optional fingerprint names to enable (sandbox-safe set only). When resuming, they are restored from the token; if also supplied they must match the token.</param>
    /// <param name="timeoutMs">Execution timeout in milliseconds (default 5000, capped at 30000).</param>
    /// <param name="maxOutputBytes">Maximum output bytes returned by this call, counted as UTF-8 bytes (default 65536, capped at 1048576).</param>
    /// <param name="maxSteps">Maximum steps executed by this call, including when resuming from <paramref name="state"/> (default 10000000, capped at 100000000). The reported steps count is cumulative.</param>
    /// <param name="state">State token from a previous <c>funge_run</c> or <c>funge_step</c> result to resume from, without repeating the source when the token embeds it.</param>
    /// <param name="includeStateSource">Whether a state token issued by this call embeds the source (default true); false embeds only a source hash, making the token smaller but requiring the source again on resume.</param>
    /// <param name="fingerprintState">Optional fingerprint-internal state to restore before execution, keyed by handprint name; overrides the token's fingerprint state when resuming.</param>
    /// <param name="cancellationToken">Cancellation token supplied by the MCP host.</param>
    /// <returns>The structured run result.</returns>
    [McpServerTool(
        Name = "funge_run",
        Title = "Run Funge-98",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false,
        UseStructuredContent = true,
        OutputSchemaType = typeof(FungeRunResult))]
    [Description("Run a Funge-98 (Befunge-98) program and return its output and exit code. " +
        "Without state, source is required and execution starts from the beginning. " +
        "With state (the stateToken from a previous funge_run or funge_step result), execution resumes from that exact state " +
        "and runs for up to maxSteps more steps in this call, so for example an initial token from funge_step with steps 0 can be run here " +
        "without repeating the source; source may be omitted when the token embeds it, a hash-only token requires the same source again " +
        "(hash-checked), a supplied source or fingerprints that do not match the token are invalid_request, and the enabled fingerprints " +
        "are restored from the token and re-checked against the allowlist. " +
        "Input is supplied up front and always declared complete in funge_run: character input (~) consumes one character from input, " +
        "integer input (&) consumes one line and parses it as an integer; reads past the end (or an unparsable integer line) reflect, " +
        "matching the console interpreter. When resuming, input is the logical input stream starting at the token's cumulative " +
        "inputConsumed offset (usually just the appended increment; any supplied-but-unconsumed tail must be included again), and input " +
        "cannot be appended to a token whose input was declared closed; a token issued by funge_run stores the input as closed once the supplied input was fully consumed, and stays open while unconsumed input remains so the remainder can be re-supplied on resume. " +
        "Output is the full output without state and only this call's increment with state; steps and inputConsumed are cumulative " +
        "across resumes, while maxSteps bounds this call only. " +
        "Continuable results (step_limit, and a timeout landing on a step boundary) carry a fresh stateToken for resuming in funge_run " +
        "or funge_step; completed carries none, and a stop that cannot be resumed carries null with stateTokenUnavailableReason. " +
        "The result also carries fingerprintState: fingerprint-internal state captured at the stop point as a dictionary keyed by handprint name " +
        "(for example HRTI) with fingerprint-defined string values, omitting fingerprints with no state; fingerprintStateUnavailable lists any " +
        "fingerprint whose state could not be captured, with the reason. Pass fingerprintState back (with the same fingerprints enabled) to restore " +
        "that state before execution, or edit values to inject state such as a fixed HRTI mark; when resuming from a state token it overrides the " +
        "token's fingerprint state. Values use the generic encoding v1:<key>=<value>,<value>;<key>=... of the fingerprint's integer state entries " +
        "unless the fingerprint defines its own string form. " +
        "Integer output (.) is appended as decimal digits followed by a space; character output (,) as-is. " +
        "Character I/O is BMP-only: characters outside the Basic Multilingual Plane do not round-trip. " +
        "The host-touching core instructions are disabled in this execution mode: = (system execution) and i/o (file access) reflect instead of executing, " +
        "each gate reported once in the result warnings field (SystemExecutionDisabled, FileInputDisabled, FileOutputDisabled), " +
        "and y exposes no command-line arguments or environment variables; a state token carrying enabled host-access gates is rejected, " +
        "so gates cannot be smuggled in through a token. The dotnet-funge CLI can enable gates per invocation with --allow-system-execution, " +
        "--allow-file-input, --allow-file-output, or --allow-all, and a CLI token issued without those flags carries no enabled gates and resumes here. " +
        "Fingerprints are disabled unless named in the fingerprints parameter (or restored from a state token); only the sandbox-safe set can be enabled " +
        "(DIRF, EVAR, FILE, SOCK, and TURT are rejected, including inside a state token). " +
        "Execution is bounded by maxSteps, timeoutMs, and maxOutputBytes (server-side caps apply). One step is one instruction execution by one instruction pointer, totaled over all instruction pointers; a fingerprint call counts as one step. " +
        "Resource limits also apply and fail with runtime_error when exceeded: at most 1000000 stack cells in total, " +
        "2000000 stored funge-space cells, 10000 concurrent instruction pointers, and 1000000 cells or iterations per single instruction. " +
        "There is no interactive I/O or session state; without a state token the source space is parsed fresh for every run, so p rewrites do not persist. " +
        "Check the status field of the result for the outcome.")]
    public static async Task<FungeRunResult> RunAsync(
        [Description("Funge-98 source code, at most 1000000 characters. Newlines separate rows and form feeds separate planes. Required when state is not supplied. With a state token that embeds the source it may be omitted (if supplied it must match the token); with a hash-only token (includeStateSource was false) it is required and must match the embedded hash.")] string? source = null,
        [Description("Optional input text (at most 65536 characters). Without state, pass the whole input; with state, pass the logical input starting at the cumulative inputConsumed offset reported with the token (usually only the appended increment, but include any supplied-but-unconsumed tail again). Input supplied to funge_run is always declared complete, so reads past the end reflect, and input cannot be appended to a token whose input was declared closed. Character input consumes one character (BMP only; non-BMP characters do not round-trip); integer input consumes one line and parses it as an integer.")] string? input = null,
        [Description("Optional fingerprint names to enable, for example [\"MODE\", \"BOOL\"]. Only the sandbox-safe set is allowed: NULL, 3DSP, ARRY, BASE, BOOL, CPLI, DATE, FING, FIXP, FPDP, FPRT, FPSP, FRTH, HRTI, ICAL, IMTH, INDV, JSTR, LONG, MODE, MODU, ORTH, RAND, REFC, ROMA, SETS, STCK, STRN, SUBR, TERM, TIME, TOYS. DIRF, EVAR, FILE, SOCK, and TURT cannot be enabled through MCP. With state, the enabled fingerprints are restored from the token; if this parameter is also supplied it must name the same set.")] string[]? fingerprints = null,
        [Description("Execution timeout in milliseconds, including source parsing and state token decoding. Default 5000, capped at 30000.")] int? timeoutMs = null,
        [Description("Maximum output bytes returned by this call, counted as UTF-8 bytes. Default 65536, capped at 1048576. On a resume call this bounds the incremental output.")] int? maxOutputBytes = null,
        [Description("Maximum steps executed by this call, including when resuming from state. One step is one instruction execution by one instruction pointer, totaled over all instruction pointers; a fingerprint call counts as one step. Default 10000000, capped at 100000000. The reported steps count is cumulative across resumes.")] long? maxSteps = null,
        [Description("State token (the stateToken field of a previous funge_run or funge_step result) to resume from, running up to maxSteps more steps instead of starting over. The token is opaque and must be passed unchanged; tokens issued by other language servers, corrupted tokens, and tokens whose source or fingerprints do not match the supplied arguments are rejected with invalid_request.")] string? state = null,
        [Description("Whether a stateToken issued by this call embeds the source (default true), so resuming needs only the token. False embeds only a source hash for a smaller token; resuming then requires passing the same source again.")] bool? includeStateSource = null,
        [Description("Optional fingerprint-internal state to restore before execution, as a dictionary keyed by handprint name (for example {\"HRTI\": \"v1:0=12345\"}). Each key must name an enabled fingerprint (via fingerprints, or restored from state) that supports state restore; values are fingerprint-defined strings, using the generic encoding v1:<key>=<value>,<value>;<key>=... of integer state entries unless the fingerprint defines its own form, and are validated by the fingerprint. When resuming from state, this overrides the fingerprint state stored in the token. At most 64 entries, each value at most 1000000 characters, values totaling at most 1000000 characters. The result's fingerprintState field captures the state at the stop point in the same shape.")] Dictionary<string, string>? fingerprintState = null,
        CancellationToken cancellationToken = default)
    {
        if (state is null && source is null)
            return Invalid("source is required when state is not supplied.");
        if (ValidateCommon(input, timeoutMs, maxOutputBytes) is { } validationError)
            return Invalid(validationError);
        if (source is not null && ValidateSource(source) is { } sourceError)
            return Invalid(sourceError);
        if (maxSteps is <= 0)
            return Invalid("maxSteps must be positive when specified.");

        var effectiveTimeoutMs = Math.Min(timeoutMs ?? DefaultTimeoutMs, TimeoutMsCap);
        var effectiveMaxOutputBytes = Math.Min(maxOutputBytes ?? DefaultMaxOutputBytes, MaxOutputBytesCap);
        var effectiveMaxSteps = Math.Min(maxSteps ?? DefaultMaxSteps, MaxStepsCap);
        var effectiveIncludeStateSource = includeStateSource ?? true;

        if (state is not null)
        {
            // As in StepAsync, keep the transport responsive to cancellation.
            return await Task.Run(
                () => RunWithStateCore(state, source, input ?? string.Empty, fingerprints,
                    effectiveTimeoutMs, effectiveMaxOutputBytes, effectiveMaxSteps,
                    effectiveIncludeStateSource, fingerprintState, cancellationToken),
                CancellationToken.None).ConfigureAwait(false);
        }
        if (!TryCreateFingerprints(fingerprints, out var fingerprintInstances, out var fingerprintNames, out var fingerprintError))
            return Invalid(fingerprintError);

        // The processor loop never yields for non-I/O instructions, so run it on a
        // worker thread to keep the MCP transport responsive to cancellation.
        return await Task.Run(
            () => FungeStepEngine.RunAsync(
                Request(source!, input ?? string.Empty, fingerprintInstances, fingerprintNames,
                    inputClosed: true, effectiveTimeoutMs, effectiveMaxOutputBytes,
                    effectiveIncludeStateSource, resume: null, fingerprintState, cancellationToken),
                effectiveMaxSteps),
            CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes a Funge-98 program up to a total step count (stateless
    /// re-execution) or resumes it from a state token for an increment
    /// of steps, and returns the interpreter state at that point plus
    /// a state token to continue from.
    /// </summary>
    /// <param name="source">Funge-98 source code. Required without <paramref name="state"/>; with a source-embedding token it may be omitted or must match, and with a hash-only token it is required and must match the hash.</param>
    /// <param name="input">Optional input text: in full on a re-execution call, or only the appended increment when resuming from <paramref name="state"/>.</param>
    /// <param name="fingerprints">Optional fingerprint names to enable (sandbox-safe set only). When resuming, they are restored from the token; if also supplied they must match the token.</param>
    /// <param name="steps">Total step count to reach (default 1000, capped at 100000000; 0 observes the initial state). Mutually exclusive with <paramref name="state"/>.</param>
    /// <param name="inputClosed">Whether the input is complete; when true, reads past the end reflect instead of waiting.</param>
    /// <param name="timeoutMs">Execution timeout in milliseconds (default 5000, capped at 30000).</param>
    /// <param name="maxOutputBytes">Maximum output bytes returned, counted as UTF-8 bytes (default 65536, capped at 1048576).</param>
    /// <param name="state">State token from a previous <c>funge_step</c> or <c>funge_run</c> result to resume from.</param>
    /// <param name="advanceSteps">Increment of steps to execute from <paramref name="state"/> (default 1000, capped at 100000000).</param>
    /// <param name="includeStateSource">Whether the issued state token embeds the source (default true); false embeds only a source hash, making the token smaller but requiring the source again on resume.</param>
    /// <param name="fingerprintState">Optional fingerprint-internal state to restore before execution, keyed by handprint name; overrides the token's fingerprint state when resuming.</param>
    /// <param name="cancellationToken">Cancellation token supplied by the MCP host.</param>
    /// <returns>The structured step result.</returns>
    [McpServerTool(
        Name = "funge_step",
        Title = "Step Funge-98",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false,
        UseStructuredContent = true,
        OutputSchemaType = typeof(FungeStepResult))]
    [Description("Execute a Funge-98 (Befunge-98) program up to a step count and return the interpreter state " +
        "(last completed step, instruction pointers with their stack stacks, and funge-space changes from the initial source) " +
        "at that point, for debugging. Two modes: " +
        "(1) Re-execution: pass source and steps (total step count from the start, default 1000) and the full input text; " +
        "the server is stateless and re-executes from the beginning, so increase steps to advance and decrease it to go back. " +
        "Programs using nondeterministic instructions (such as ?, y, and the RAND, TIME, DATE, HRTI, and TOYS fingerprints) " +
        "may take a different path on each re-execution call. " +
        "(2) Resume: pass state (the stateToken from a previous funge_step or funge_run result) and advanceSteps (increment, default 1000) " +
        "to continue incrementally from that exact state without re-executing, so nondeterministic instructions stay continuous. " +
        "steps and state are mutually exclusive. With a state token, input is the logical input stream starting at the token's cumulative inputConsumed offset " +
        "(usually just the appended increment; any supplied-but-unconsumed tail, such as an unterminated partial line, must be included again), " +
        "outputText is only the increment produced since the token, and steps/inputConsumed in the result are cumulative. " +
        "A state token embeds the source and enabled fingerprints by default, so source and fingerprints may be omitted on resume " +
        "(if supplied they must match the token); with includeStateSource false the token embeds only a source hash and source is required on resume. " +
        "Every resumable stop returns a fresh stateToken (including waiting_input); completed returns null, and a stop that cannot be " +
        "resumed returns null with stateTokenUnavailableReason. " +
        "The result also carries fingerprintState: fingerprint-internal state captured at the stop point as a dictionary keyed by handprint name " +
        "(for example HRTI) with fingerprint-defined string values, omitting fingerprints with no state; fingerprintStateUnavailable lists any " +
        "fingerprint whose state could not be captured, with the reason. Pass fingerprintState back (with the same fingerprints enabled) to restore " +
        "that state before execution, or edit values to inject state such as a fixed HRTI mark; when resuming from a state token it overrides the " +
        "token's fingerprint state, and at a paused or waiting_input boundary the captured dictionary matches the state inside stateToken. " +
        "Values use the generic encoding v1:<key>=<value>,<value>;<key>=... of the fingerprint's integer state entries unless the fingerprint " +
        "defines its own string form. " +
        "If the program needs more input than supplied, status is waiting_input unless inputClosed is true, " +
        "in which case reads past the end reflect as in funge_run; an integer or line input whose line is not yet " +
        "newline-terminated also waits unless inputClosed declares it the final line. " +
        "Character I/O is BMP-only: characters outside the Basic Multilingual Plane do not round-trip. " +
        "The host-touching core instructions are disabled as in funge_run: = (system execution) and i/o (file access) reflect instead of executing, " +
        "each gate reported once in the result warnings field, and y exposes no command-line arguments or environment variables. " +
        "Fingerprints are disabled unless named in the fingerprints parameter (or restored from a state token); only the sandbox-safe set can be enabled " +
        "(DIRF, EVAR, FILE, SOCK, and TURT are rejected, including inside a state token). " +
        "The reported state is bounded: at most 256 instruction pointers, 32 stacks per instruction pointer, " +
        "256 elements per stack, and 256 changed funge-space cells, with totals and stackTruncated reporting what was omitted. " +
        "One step is one instruction execution by one instruction pointer, totaled over all instruction pointers; a fingerprint call counts as one step. " +
        "Execution is bounded by steps/advanceSteps, timeoutMs, and maxOutputBytes (server-side caps apply), plus the same fixed resource limits as funge_run, " +
        "which fail with runtime_error when exceeded. " +
        "Check the status field of the result for the outcome.")]
    public static async Task<FungeStepResult> StepAsync(
        [Description("Funge-98 source code, at most 1000000 characters. Newlines separate rows and form feeds separate planes. Required when state is not supplied. With a state token that embeds the source it may be omitted (if supplied it must match the token); with a hash-only token (includeStateSource was false) it is required and must match the embedded hash.")] string? source = null,
        [Description("Optional input text (at most 65536 characters). Without state, pass the whole input on every call; with state, pass the logical input starting at the cumulative inputConsumed offset reported with the token (usually only the appended increment, but include any supplied-but-unconsumed tail such as an unterminated partial line again). inputConsumed in the result is cumulative. Character input consumes one character (BMP only; non-BMP characters do not round-trip); integer input consumes one newline-terminated line and parses it as an integer; BASE I and STRN I consume one newline-terminated line.")] string? input = null,
        [Description("Optional fingerprint names to enable, for example [\"MODE\", \"BOOL\"]. Only the sandbox-safe set is allowed: NULL, 3DSP, ARRY, BASE, BOOL, CPLI, DATE, FING, FIXP, FPDP, FPRT, FPSP, FRTH, HRTI, ICAL, IMTH, INDV, JSTR, LONG, MODE, MODU, ORTH, RAND, REFC, ROMA, SETS, STCK, STRN, SUBR, TERM, TIME, TOYS. DIRF, EVAR, FILE, SOCK, and TURT cannot be enabled through MCP. With state, the enabled fingerprints are restored from the token; if this parameter is also supplied it must name the same set.")] string[]? fingerprints = null,
        [Description("Total step count to reach from the start (re-execution mode; mutually exclusive with state). One step is one instruction execution by one instruction pointer, totaled over all instruction pointers; a fingerprint call counts as one step. Default 1000, capped at 100000000. Zero observes the initial state.")] long? steps = null,
        [Description("Declare the input complete. When true, reads past the end reflect and an unterminated final integer or line input is read as-is; when false or omitted, exhausting the input stops with status waiting_input. The declaration is stored in the issued state token once the supplied input was fully consumed: resuming such a token accepts no appended input and cannot reopen it. While supplied input is still unconsumed at the stop point, the token stays open so the remainder beyond inputConsumed can be re-supplied when resuming (declare inputClosed again there to close it).")] bool? inputClosed = null,
        [Description("Execution timeout in milliseconds, including source parsing and state token decoding. Default 5000, capped at 30000.")] int? timeoutMs = null,
        [Description("Maximum output bytes returned, counted as UTF-8 bytes. Default 65536, capped at 1048576. On a resume call this bounds the incremental output.")] int? maxOutputBytes = null,
        [Description("State token (the stateToken field of a previous funge_step or funge_run result) to resume from, executing advanceSteps more steps incrementally instead of re-executing from the start. Mutually exclusive with steps. The token is opaque and must be passed unchanged; tokens issued by other language servers, corrupted tokens, and tokens whose source or fingerprints do not match the supplied arguments are rejected with invalid_request.")] string? state = null,
        [Description("Increment of steps to execute from state. Default 1000, capped at 100000000. Zero re-observes the token state without executing. Requires state.")] long? advanceSteps = null,
        [Description("Whether the stateToken issued by this call embeds the source (default true), so resuming needs only the token. False embeds only a source hash for a smaller token; resuming then requires passing the same source again.")] bool? includeStateSource = null,
        [Description("Optional fingerprint-internal state to restore before execution, as a dictionary keyed by handprint name (for example {\"HRTI\": \"v1:0=12345\"}). Each key must name an enabled fingerprint (via fingerprints, or restored from state) that supports state restore; values are fingerprint-defined strings, using the generic encoding v1:<key>=<value>,<value>;<key>=... of integer state entries unless the fingerprint defines its own form, and are validated by the fingerprint. When resuming from state, this overrides the fingerprint state stored in the token. At most 64 entries, each value at most 1000000 characters, values totaling at most 1000000 characters. The result's fingerprintState field captures the state at the stop point in the same shape.")] Dictionary<string, string>? fingerprintState = null,
        CancellationToken cancellationToken = default)
    {
        var clampedSteps = Math.Clamp(steps ?? DefaultSteps, 0, MaxStepsCap);
        var clampedAdvance = Math.Clamp(advanceSteps ?? DefaultSteps, 0, MaxStepsCap);
        var requestedSteps = state is null ? clampedSteps : clampedAdvance;
        if (state is not null && steps is not null)
            return InvalidStep("steps and state are mutually exclusive: pass steps to re-execute from the start, or state with advanceSteps to resume.", requestedSteps);
        if (state is null && advanceSteps is not null)
            return InvalidStep("advanceSteps requires state: pass the stateToken from a previous funge_step result, or use steps to re-execute from the start.", requestedSteps);
        if (steps is < 0 || advanceSteps is < 0)
            return InvalidStep("steps and advanceSteps must not be negative.", requestedSteps);
        if (ValidateCommon(input, timeoutMs, maxOutputBytes) is { } validationError)
            return InvalidStep(validationError, requestedSteps);
        if (source is not null && ValidateSource(source) is { } sourceError)
            return InvalidStep(sourceError, requestedSteps);

        var effectiveTimeoutMs = Math.Min(timeoutMs ?? DefaultTimeoutMs, TimeoutMsCap);
        var effectiveMaxOutputBytes = Math.Min(maxOutputBytes ?? DefaultMaxOutputBytes, MaxOutputBytesCap);
        var effectiveIncludeStateSource = includeStateSource ?? true;

        if (state is null)
        {
            if (source is null)
                return InvalidStep("source is required when state is not supplied.", requestedSteps);
            if (!TryCreateFingerprints(fingerprints, out var fingerprintInstances, out var fingerprintNames, out var fingerprintError))
                return InvalidStep(fingerprintError, requestedSteps);
            // As in RunAsync, keep the transport responsive to cancellation.
            return await Task.Run(
                () => FungeStepEngine.StepAsync(
                    Request(source, input ?? string.Empty, fingerprintInstances, fingerprintNames,
                        inputClosed ?? false, effectiveTimeoutMs, effectiveMaxOutputBytes,
                        effectiveIncludeStateSource, resume: null, fingerprintState, cancellationToken),
                    clampedSteps),
                CancellationToken.None).ConfigureAwait(false);
        }

        return await Task.Run(
            () => StepWithStateCore(state, source, input ?? string.Empty, fingerprints,
                clampedAdvance, inputClosed, effectiveTimeoutMs,
                effectiveMaxOutputBytes, effectiveIncludeStateSource, fingerprintState, cancellationToken),
            CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>
    /// Lists the fingerprints that can be enabled through MCP (the
    /// sandbox-safe set) with per-instruction explanations, or
    /// explains a single named fingerprint.
    /// </summary>
    /// <param name="name">Optional fingerprint name to explain; omit
    /// to list every enable-able fingerprint.</param>
    /// <param name="cancellationToken">Cancellation token supplied by the MCP host.</param>
    /// <returns>The structured catalog result.</returns>
    [McpServerTool(
        Name = "funge_fingerprints",
        Title = "List Funge-98 Fingerprints",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false,
        UseStructuredContent = true,
        OutputSchemaType = typeof(FungeFingerprintsResult))]
    [Description("List the Funge-98 fingerprints that can be enabled through this server and what their instructions do. " +
        "Without name, returns every enable-able fingerprint (the sandbox-safe set of 32: NULL, 3DSP, ARRY, BASE, BOOL, CPLI, DATE, FING, " +
        "FIXP, FPDP, FPRT, FPSP, FRTH, HRTI, ICAL, IMTH, INDV, JSTR, LONG, MODE, MODU, ORTH, RAND, REFC, ROMA, SETS, STCK, STRN, SUBR, " +
        "TERM, TIME, TOYS), each with a summary and, per instruction letter, an explanation including stack usage, the declared " +
        "operands in pop order, and the declared side effects. With name (for example \"BOOL\"), returns just that fingerprint. " +
        "DIRF, EVAR, FILE, SOCK, and TURT perform filesystem, environment, or network I/O, so they cannot be enabled through MCP " +
        "and are not described here either: naming one (or an unknown name) returns status invalid_request with the allowed list. " +
        "Use the returned names in the fingerprints parameter of funge_run/funge_step to enable a fingerprint; fingerprints are " +
        "disabled unless named there (or restored from a state token), and a program loads one with the ( instruction using its " +
        "handprint, for example \"LOOB\"4( loads BOOL. This tool executes nothing and has no side effects.")]
    public static FungeFingerprintsResult Fingerprints(
        [Description("Optional fingerprint name to explain in detail, for example \"BOOL\" (case-insensitive). Omit to list every fingerprint that can be enabled through MCP. DIRF, EVAR, FILE, SOCK, and TURT cannot be enabled through MCP and return invalid_request, as does an unknown name.")] string? name = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (name is not null
            && BlockedFingerprintNames.Contains(name.Trim().ToUpperInvariant()))
        {
            return new FungeFingerprintsResult(
                "invalid_request",
                $"fingerprint '{name.Trim().ToUpperInvariant()}' cannot be enabled through MCP " +
                    "(it performs filesystem, environment, or network I/O), so it is not described here. " +
                    $"Allowed: {string.Join(", ", AllowedFingerprintNames)}.",
                []);
        }
        return FingerprintCatalog.Build(AllowedFingerprintNames, name);
    }


    /// <summary>
    /// Decodes a state token and returns its JSON view without
    /// executing anything. Read-only: this server has no reverse
    /// (JSON to token) tool and never restores fingerprint state
    /// from JSON.
    /// </summary>
    /// <param name="state">State token from a previous <c>funge_run</c> or <c>funge_step</c> result to inspect.</param>
    /// <param name="cancellationToken">Cancellation token supplied by the MCP host.</param>
    /// <returns>The structured state result.</returns>
    [McpServerTool(
        Name = "funge_state",
        Title = "Inspect Funge-98 State Token",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false,
        UseStructuredContent = true,
        OutputSchemaType = typeof(FungeStateResult))]
    [Description("Decode a Funge-98 state token (the stateToken from a previous funge_run or funge_step result) and return its contents as a JSON envelope, without executing anything. " +
        "Use it to inspect or audit a token before resuming it: which source it embeds (sr, or sh source hash hex for a hash-only token), which fingerprints were enabled (fp), which host-access gates were in effect (gt: se system execution, fi file input, fo file output), cumulative steps (st) and inputConsumed (ic), whether input was declared closed (cl), and the full execution state (x: instruction pointers with stack stacks and loaded semantics, changed funge-space cells, random seed/draws, fingerprint-internal state). " +
        "Keys are 1-2 characters (v format version 1, lg language tag 3 for Funge) and null/false/0 values are omitted, so a missing key reads as the default; fp and gt are always present even when empty. Changed cells (x.sc) are capped at 100000 entries, with x.sct reporting the total when truncated. " +
        "No host policy is applied: a token carrying enabled gates or fingerprints that funge_run/funge_step would reject (DIRF, EVAR, FILE, SOCK, TURT) still decodes here, because seeing what a token carries is the point; resuming such a token is still rejected. " +
        "Fingerprint-internal state (x.fs) is shown, but the result warnings field then reports that it is not restored by the normal JSON-to-token path. There is no MCP reverse tool: turning a document that embeds sr back into a token is CLI-only (dotnet-funge state --from-json, which drops x.fs with a warning unless --force restores it; hash-only documents, x.sct, enabled gates, non-allowlist fingerprints, and completed states are refused there). A malformed token, a token from another language or format version, or an oversized token returns status invalid_request.")]
    public static FungeStateResult State(
        [Description("State token (the stateToken field of a previous funge_run or funge_step result) to inspect. The token is opaque and must be passed unchanged; it is decoded read-only and nothing is executed.")] string? state = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(state))
            return new FungeStateResult(
                "invalid_request",
                "state is required: pass a stateToken from a previous funge_run or funge_step result.",
                null, []);
        if (!FungeStateJsonConversion.TryGetState(
                state, out var envelope, out var warnings, cancellationToken))
        {
            return new FungeStateResult(
                "invalid_request", warnings[0].Message, null, []);
        }
        return new FungeStateResult(
            "completed", null, envelope,
            [.. warnings.Select(static warning => new FungeStateWarning(
                warning.Code.ToString(), warning.Message))]);
    }

    // funge_step resume mode: resolve the token against the MCP
    // policy, then execute the increment through the shared engine.
    // Internal with a timeout-token override so tests can pre-cancel
    // the budget deterministically instead of racing a 1 ms timer
    // against token decoding or state restore.
    internal static async Task<FungeStepResult> StepWithStateCore(
        string state,
        string? source,
        string input,
        string[]? fingerprints,
        long advanceSteps,
        bool? inputClosed,
        int timeoutMs,
        int maxOutputBytes,
        bool includeStateSource,
        Dictionary<string, string>? fingerprintState,
        CancellationToken cancellationToken,
        CancellationToken? timeoutTokenOverride = null)
    {
        using var timeoutSource = timeoutTokenOverride is null
            ? new CancellationTokenSource(timeoutMs)
            : null;
        var timeoutToken = timeoutTokenOverride ?? timeoutSource!.Token;
        // Normalize the supplied set for comparison, but report a
        // normalization failure only after token resolution, keeping
        // the original error precedence (token errors first).
        var suppliedValid = TryNormalizeFingerprintNames(
            fingerprints, out var suppliedNames, out var suppliedError);
        var resolved = FungeStepEngine.ResolveStateToken(state, source, input,
            suppliedValid && fingerprints is not null ? suppliedNames : null,
            inputClosed, Policy, ValidateSource, timeoutToken, cancellationToken, timeoutMs);
        if (resolved.TimedOut)
        {
            return new FungeStepResult(
                "timeout", string.Empty, 0, advanceSteps, false, 0, null, null, null,
                $"Execution timed out after {timeoutMs} ms.", null,
                "No resumable state was captured before the timeout.", [], []);
        }
        if (resolved.Error is { } error)
        {
            return new FungeStepResult(
                "invalid_request", string.Empty,
                resolved.Data?.Steps ?? 0,
                resolved.Data is { } data
                    ? FungeStepEngine.SaturatingAdd(data.Steps, advanceSteps)
                    : advanceSteps,
                false, resolved.Data?.InputConsumed ?? 0,
                null, null, null, error, null, null, [], []);
        }

        if (!suppliedValid)
        {
            DisposeFingerprints(resolved.Fingerprints!);
            return new FungeStepResult(
                "invalid_request", string.Empty, resolved.Data!.Steps,
                FungeStepEngine.SaturatingAdd(resolved.Data.Steps, advanceSteps),
                false, resolved.Data.InputConsumed,
                null, null, null, suppliedError, null, null, [], []);
        }

        return await FungeStepEngine.StepAsync(
            Request(resolved.Source!, input, resolved.Fingerprints!, resolved.FingerprintNames,
                resolved.EffectiveInputClosed, timeoutMs, maxOutputBytes,
                includeStateSource, resolved.Data, fingerprintState, cancellationToken,
                timeoutToken),
            FungeStepEngine.SaturatingAdd(resolved.Data!.Steps, advanceSteps))
            .ConfigureAwait(false);
    }

    // funge_run resume mode: resolve the token, then run from it for
    // up to maxSteps more steps through the shared engine. Input
    // supplied to funge_run is always declared complete for the call;
    // the issued token stores inputClosed once the supplied input was
    // fully consumed.
    // Internal with a timeout-token override for tests, as in
    // StepWithStateCore.
    internal static async Task<FungeRunResult> RunWithStateCore(
        string state,
        string? source,
        string input,
        string[]? fingerprints,
        int timeoutMs,
        int maxOutputBytes,
        long maxSteps,
        bool includeStateSource,
        Dictionary<string, string>? fingerprintState,
        CancellationToken cancellationToken,
        CancellationToken? timeoutTokenOverride = null)
    {
        using var timeoutSource = timeoutTokenOverride is null
            ? new CancellationTokenSource(timeoutMs)
            : null;
        var timeoutToken = timeoutTokenOverride ?? timeoutSource!.Token;
        var suppliedValid = TryNormalizeFingerprintNames(
            fingerprints, out var suppliedNames, out var suppliedError);
        var resolved = FungeStepEngine.ResolveStateToken(state, source, input,
            suppliedValid && fingerprints is not null ? suppliedNames : null,
            inputClosed: null, Policy, ValidateSource, timeoutToken, cancellationToken, timeoutMs);
        if (resolved.TimedOut)
        {
            return new FungeRunResult(
                "timeout", string.Empty, null, false,
                $"Execution timed out after {timeoutMs} ms.", 0, 0, null,
                "No resumable state was captured before the timeout.", null, [], []);
        }
        if (resolved.Error is { } error)
        {
            return new FungeRunResult(
                "invalid_request", string.Empty, null, false, error,
                resolved.Data?.Steps ?? 0, resolved.Data?.InputConsumed ?? 0,
                null, null, null, [], []);
        }

        if (!suppliedValid)
        {
            DisposeFingerprints(resolved.Fingerprints!);
            return new FungeRunResult(
                "invalid_request", string.Empty, null, false, suppliedError,
                resolved.Data!.Steps, resolved.Data.InputConsumed,
                null, null, null, [], []);
        }

        return await FungeStepEngine.RunAsync(
            Request(resolved.Source!, input, resolved.Fingerprints!, resolved.FingerprintNames,
                inputClosed: true, timeoutMs, maxOutputBytes,
                includeStateSource, resolved.Data, fingerprintState, cancellationToken,
                timeoutToken),
            maxSteps)
            .ConfigureAwait(false);
    }

    static string? ValidateSource(string source)
    {
        if (source.Length == 0)
            return "source must not be empty.";
        if (source.Length > MaxSourceLength)
            return $"source must be at most {MaxSourceLength} characters.";
        return null;
    }

    static string? ValidateCommon(string? input, int? timeoutMs, int? maxOutputBytes)
    {
        if (input is not null && input.Length > MaxInputLength)
            return $"input must be at most {MaxInputLength} characters.";
        if (timeoutMs is <= 0 || maxOutputBytes is <= 0)
            return "timeoutMs and maxOutputBytes must be positive when specified.";
        return null;
    }

    static FungeRunResult Invalid(string error)
        => new("invalid_request", string.Empty, null, false, error, 0, 0, null, null,
            null, [], []);

    static FungeStepResult InvalidStep(string error, long requestedSteps)
        => new("invalid_request", string.Empty, 0, requestedSteps, false, 0,
            null, null, null, error, null, null, [], []);

    // Normalizes fingerprint names (trim, uppercase, deduplicate) and
    // validates them against the allowlist, without creating instances.
    static bool TryNormalizeFingerprintNames(
        string[]? names, out string[] normalized, out string error)
    {
        normalized = [];
        error = string.Empty;
        if (names is null || names.Length == 0)
            return true;
        if (names.Length > MaxFingerprintNames)
        {
            error = $"fingerprints must contain at most {MaxFingerprintNames} names.";
            return false;
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>();
        foreach (var rawName in names)
        {
            var name = rawName?.Trim().ToUpperInvariant() ?? string.Empty;
            if (BlockedFingerprintNames.Contains(name))
            {
                error = $"fingerprint '{name}' cannot be enabled through MCP " +
                    "(it performs filesystem, environment, or network I/O).";
                return false;
            }
            if (!AllowedFingerprintNames.Contains(name))
            {
                error = $"unknown fingerprint '{rawName}'. Allowed: {string.Join(", ", AllowedFingerprintNames)}.";
                return false;
            }
            if (seen.Add(name))
                result.Add(name);
        }
        normalized = [.. result];
        return true;
    }

    static bool TryCreateFingerprints(
        string[]? names,
        out IFingerprint[] instances,
        out string[] normalizedNames,
        out string error)
    {
        instances = [];
        if (!TryNormalizeFingerprintNames(names, out normalizedNames, out error))
            return false;
        instances = [.. normalizedNames.Select(static name => CreateFingerprint(name)!)];
        return true;
    }


    // Returns null for names outside the allowed set; the caller
    // reports them as unknown. Keep in sync with
    // AllowedFingerprintNames.
    internal static IFingerprint? CreateFingerprint(string name)
        => AllowedFingerprintNames.Contains(name) ? FingerprintFactory.Create(name) : null;

    // Test seams over the shared engine, keeping the pre-refactor
    // internal shapes the coverage tests exercise directly.
    internal static (string? Token, string? UnavailableReason) IssueStateToken(
        FungeProcessor processor,
        string source,
        string[]? fingerprintNames,
        bool includeStateSource,
        long inputConsumed,
        bool inputClosed,
        CancellationToken cancellationToken,
        TimeSpan? encodeTimeout = null)
    {
        var (token, reason, _) = FungeStepEngine.IssueStateToken(processor, source,
            fingerprintNames, includeStateSource, inputConsumed, inputClosed,
            FungeStateTokenGates.None, cancellationToken, encodeTimeout);
        return (token, reason);
    }

    internal static async Task<FungeRunResult> RunCore(
        string source,
        string input,
        IFingerprint[] fingerprints,
        int timeoutMs,
        int maxOutputBytes,
        long maxSteps,
        CancellationToken cancellationToken,
        CancellationToken timeoutToken,
        FungeStateTokenData? resume = null)
        => await FungeStepEngine.RunAsync(
            Request(source, input, fingerprints, fingerprintNames: null,
                inputClosed: true, timeoutMs, maxOutputBytes,
                includeStateSource: true, resume, fingerprintState: null,
                cancellationToken, timeoutToken),
            maxSteps).ConfigureAwait(false);

    internal static async Task<FungeStepResult> StepCore(
        string source,
        string input,
        IFingerprint[] fingerprints,
        long requestedSteps,
        bool inputClosed,
        int timeoutMs,
        int maxOutputBytes,
        CancellationToken cancellationToken,
        CancellationToken? timeoutToken = null,
        string[]? fingerprintNames = null,
        bool includeStateSource = true,
        FungeStateTokenData? resume = null)
        => await FungeStepEngine.StepAsync(
            Request(source, input, fingerprints, fingerprintNames,
                inputClosed, timeoutMs, maxOutputBytes,
                includeStateSource, resume, fingerprintState: null,
                cancellationToken, timeoutToken),
            requestedSteps).ConfigureAwait(false);

    // No currently allowed fingerprint is IDisposable, but disposal is
    // part of the lifecycle contract: a future allowed fingerprint
    // (or an internal caller) must not silently leak. Internal so
    // tests can cover it with a disposable fake.
    internal static void DisposeFingerprints(IEnumerable<IFingerprint> fingerprints)
    {
        foreach (var fingerprint in fingerprints)
        {
            if (fingerprint is IDisposable disposable)
                disposable.Dispose();
        }
    }
}


/// <summary>
/// Hosts the Funge-98 MCP server over stdio.
/// </summary>
public static class FungeMcpServer
{
    /// <summary>
    /// Runs the MCP server on stdin/stdout until the client disconnects or
    /// <paramref name="cancellationToken"/> is cancelled. Nothing is written to
    /// stdout except MCP protocol messages.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Process exit code.</returns>
    // stdio entry point: wiring only, exercised by running the tool itself.
    [ExcludeFromCodeCoverage]
    public static async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        var options = CreateOptions();
        var transport = new StdioServerTransport(options, loggerFactory: null);
        return await RunAsync(transport, options, cancellationToken).ConfigureAwait(false);
    }

    internal static McpServerOptions CreateOptions()
    {
        var serializerOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            TypeInfoResolver = FungeStepJsonContext.Default,
        };

        return new McpServerOptions
        {
            ServerInfo = new Implementation
            {
                Name = "dotnet-funge-mcp",
                Title = "Funge-98 (Esolang-NET)",
                Version = ServerVersion,
            },
            ServerInstructions =
                "Use funge_run to execute Funge-98 programs and verify their output and exit code; " +
                "pass a previous result's stateToken as state to resume from it for up to maxSteps more steps " +
                "without repeating the source (input from the cumulative inputConsumed offset, incremental output, " +
                "cumulative steps/inputConsumed, and input always declared complete). " +
                "Use funge_step to execute a program up to a step count and inspect the interpreter state " +
                "(instruction pointers, stack stacks, and funge-space changes) at that point for debugging; " +
                "pass source with steps to re-execute from the start (full input each time), or pass the stateToken " +
                "from a previous funge_run or funge_step result as state with advanceSteps to resume incrementally " +
                "(input from the cumulative inputConsumed offset, incremental output, cumulative steps/inputConsumed; " +
                "an inputClosed declaration is stored in the token and cannot be reopened). " +
                "Both tools also exchange fingerprintState: fingerprint-internal state as a dictionary keyed by handprint name " +
                "with fingerprint-defined string values, captured in the result (missing key = no state, fingerprintStateUnavailable = " +
                "capture declined) and restorable via the fingerprintState argument, overriding a resumed token's fingerprint state. " +
                "Use funge_fingerprints to list the fingerprints that can be enabled (the sandbox-safe set) and what their " +
                "instructions do, before naming them in the fingerprints parameter of funge_run/funge_step. " +
                "Use funge_state to decode a stateToken into its JSON envelope (source or hash, enabled fingerprints, " +
                "host-access gates, steps/inputConsumed, execution state) for inspection or audit before resuming it; it executes nothing, " +
                "and its warnings field reports fingerprint-internal state that the normal JSON-to-token path would not restore. " +
                "There is no MCP reverse tool (JSON to token is CLI-only: dotnet-funge state --from-json). " +
                "Execution is bounded by step, time, output, and resource limits; " +
                "host-touching instructions (=, i, o) are disabled and reflect with a warning in the result warnings field.",
            ToolCollection =
            [
                // Explicit registration only; no assembly scanning (Native AOT).
                McpServerTool.Create(
                    (Func<string?, string?, string[]?, int?, int?, long?, string?, bool?, Dictionary<string, string>?, CancellationToken, Task<FungeRunResult>>)FungeMcpTools.RunAsync,
                    new McpServerToolCreateOptions { SerializerOptions = serializerOptions }),
                McpServerTool.Create(
                    (Func<string?, string?, string[]?, long?, bool?, int?, int?, string?, long?, bool?, Dictionary<string, string>?, CancellationToken, Task<FungeStepResult>>)FungeMcpTools.StepAsync,
                    new McpServerToolCreateOptions { SerializerOptions = serializerOptions }),
                McpServerTool.Create(
                    (Func<string?, CancellationToken, FungeFingerprintsResult>)FungeMcpTools.Fingerprints,
                    new McpServerToolCreateOptions { SerializerOptions = serializerOptions }),
                McpServerTool.Create(
                    (Func<string?, CancellationToken, FungeStateResult>)FungeMcpTools.State,
                    new McpServerToolCreateOptions { SerializerOptions = serializerOptions }),
            ],
        };
    }

    internal static async Task<int> RunAsync(ITransport transport, McpServerOptions options, CancellationToken cancellationToken = default)
    {
        await using var server = McpServer.Create(transport, options, loggerFactory: null, serviceProvider: null);
        await RunQuietlyAsync(server, cancellationToken).ConfigureAwait(false);
        return 0;
    }

    // The server returns normally on cancellation; this catch only guards
    // against a host shutdown surfacing as OperationCanceledException, so
    // it cannot be reached deterministically from tests.
    [ExcludeFromCodeCoverage]
    static async Task RunQuietlyAsync(McpServer server, CancellationToken cancellationToken)
    {
        try
        {
            await server.RunAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Ctrl+C / host shutdown: exit quietly instead of dumping a stack trace.
        }
    }

    static string ServerVersion
    {
        get
        {
            var assembly = typeof(FungeMcpServer).Assembly;
            return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? assembly.GetName().Version?.ToString(3)
                ?? "0.0.0";
        }
    }
}
