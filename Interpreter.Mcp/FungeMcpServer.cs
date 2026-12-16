using Esolang.Funge.Fingerprints.Arry;
using Esolang.Funge.Fingerprints.Base;
using Esolang.Funge.Fingerprints.Bool;
using Esolang.Funge.Fingerprints.Cpli;
using Esolang.Funge.Fingerprints.Date;
using Esolang.Funge.Fingerprints.Fing;
using Esolang.Funge.Fingerprints.Fixp;
using Esolang.Funge.Fingerprints.Fpdp;
using Esolang.Funge.Fingerprints.Fprt;
using Esolang.Funge.Fingerprints.Fpsp;
using Esolang.Funge.Fingerprints.Frth;
using Esolang.Funge.Fingerprints.Hrti;
using Esolang.Funge.Fingerprints.Ical;
using Esolang.Funge.Fingerprints.Imth;
using Esolang.Funge.Fingerprints.Indv;
using Esolang.Funge.Fingerprints.Jstr;
using Esolang.Funge.Fingerprints.Long;
using Esolang.Funge.Fingerprints.Mode;
using Esolang.Funge.Fingerprints.Modu;
using Esolang.Funge.Fingerprints.Orth;
using Esolang.Funge.Fingerprints.Rand;
using Esolang.Funge.Fingerprints.Refc;
using Esolang.Funge.Fingerprints.Roma;
using Esolang.Funge.Fingerprints.Sets;
using Esolang.Funge.Fingerprints.Stck;
using Esolang.Funge.Fingerprints.Strn;
using Esolang.Funge.Fingerprints.Subr;
using Esolang.Funge.Fingerprints.Term;
using Esolang.Funge.Fingerprints.ThreeDsp;
using Esolang.Funge.Fingerprints.Time;
using Esolang.Funge.Fingerprints.Toys;
using Esolang.Funge.Parser;
using Esolang.Funge.Processor;
using Esolang.Processor;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Esolang.Funge.Interpreter.Mcp;

/// <summary>
/// Structured result of a single <c>funge_run</c> MCP tool call.
/// </summary>
/// <param name="Status">
/// One of <c>completed</c>, <c>step_limit</c>, <c>timeout</c>,
/// <c>output_limit</c>, <c>invalid_request</c>, or <c>runtime_error</c>.
/// </param>
/// <param name="OutputText">Program output as text.</param>
/// <param name="ExitCode">Exit code from <c>q</c> (0 when the program ends via <c>@</c>); null unless completed.</param>
/// <param name="Truncated">Whether output was cut off by the output limit.</param>
/// <param name="Error">Error detail, or <see langword="null"/> on success.</param>
/// <param name="Steps">Number of completed steps (one step is one instruction execution by one instruction pointer, totaled over all instruction pointers; a fingerprint call is one step).</param>
public sealed record FungeRunResult(
    [property: JsonPropertyName("status")]
    [property: Description("Outcome of the run: one of completed, step_limit, timeout, output_limit, invalid_request, or runtime_error. Always check this field: run outcomes are reported in this structured result and do not set the MCP result's isError flag.")]
    string Status,
    [property: JsonPropertyName("outputText")]
    [property: Description("Program output as text. Integer output (.) is appended as decimal digits followed by a space; character output (,) as-is.")]
    string OutputText,
    [property: JsonPropertyName("exitCode")]
    [property: Description("Program exit code: the value popped by q, or 0 when the program ends without q (for example via @). Null unless status is completed.")]
    int? ExitCode,
    [property: JsonPropertyName("truncated")]
    [property: Description("Whether output was cut off by the maxOutputBytes limit.")]
    bool Truncated,
    [property: JsonPropertyName("error")]
    [property: Description("Error or limit detail, or null when status is completed.")]
    string? Error,
    [property: JsonPropertyName("steps")]
    [property: Description("Number of completed steps. One step is one instruction execution by one instruction pointer, totaled over all instruction pointers; a fingerprint call counts as one step and k operand executions count in addition to k itself. Equals the effective step limit when status is step_limit, except when the limit stops the run inside nested k iteration, where enclosing instructions have not completed.")]
    long Steps);

/// <summary>
/// Source-generated JSON metadata for the MCP tool surface (Native AOT safe).
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(FungeRunResult))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(string[]))]
[JsonSerializable(typeof(int?))]
[JsonSerializable(typeof(long?))]
sealed partial class FungeMcpJsonContext : JsonSerializerContext;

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
    public const int MaxSourceLength = 1_000_000;
    /// <summary>Maximum accepted input length in characters.</summary>
    public const int MaxInputLength = 65_536;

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
    [
        "NULL", "3DSP", "ARRY", "BASE", "BOOL", "CPLI", "DATE", "FING",
        "FIXP", "FPDP", "FPRT", "FPSP", "FRTH", "HRTI", "ICAL", "IMTH",
        "INDV", "JSTR", "LONG", "MODE", "MODU", "ORTH", "RAND", "REFC",
        "ROMA", "SETS", "STCK", "STRN", "SUBR", "TERM", "TIME", "TOYS",
    ];

    static readonly string[] BlockedFingerprintNames = ["DIRF", "EVAR", "FILE", "SOCK", "TURT"];

    /// <summary>
    /// Runs a Funge-98 program once (one-shot, no session) and returns its output.
    /// </summary>
    /// <param name="source">Funge-98 source code. Newlines separate rows; form feeds separate planes.</param>
    /// <param name="input">Optional input text. Character input (~) consumes one character; integer input (&amp;) consumes one line. Reads past the end reflect.</param>
    /// <param name="fingerprints">Optional fingerprint names to enable (sandbox-safe set only).</param>
    /// <param name="timeoutMs">Execution timeout in milliseconds (default 5000, capped at 30000).</param>
    /// <param name="maxOutputBytes">Maximum output bytes returned, counted as UTF-8 bytes (default 65536, capped at 1048576).</param>
    /// <param name="maxSteps">Maximum executed steps (default 10000000, capped at 100000000).</param>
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
    [Description("Run a Funge-98 (Befunge-98) program once and return its output and exit code. " +
        "Input is supplied up front: character input (~) consumes one character from input, integer input (&) consumes one line and parses it as an integer; " +
        "reads past the end (or an unparsable integer line) reflect, matching the console interpreter. " +
        "Integer output (.) is appended as decimal digits followed by a space; character output (,) as-is. " +
        "Character I/O is BMP-only: characters outside the Basic Multilingual Plane do not round-trip. " +
        "The host-touching core instructions are disabled in this execution mode: = (system execution) and i/o (file access) fail with runtime_error, " +
        "and y exposes no command-line arguments or environment variables. " +
        "Fingerprints are disabled unless named in the fingerprints parameter; only the sandbox-safe set can be enabled " +
        "(DIRF, EVAR, FILE, SOCK, and TURT are rejected). " +
        "Execution is bounded by maxSteps, timeoutMs, and maxOutputBytes (server-side caps apply). One step is one instruction execution by one instruction pointer, totaled over all instruction pointers; a fingerprint call counts as one step. " +
        "Resource limits also apply and fail with runtime_error when exceeded: at most 1000000 stack cells in total, " +
        "2000000 stored funge-space cells, 10000 concurrent instruction pointers, and 1000000 cells or iterations per single instruction. " +
        "There is no interactive I/O or session state; the source space is parsed fresh for every run, so p rewrites do not persist. " +
        "Check the status field of the result for the outcome.")]
    public static async Task<FungeRunResult> RunAsync(
        [Description("Funge-98 source code, at most 1000000 characters. Newlines separate rows and form feeds separate planes.")] string source,
        [Description("Optional input text (at most 65536 characters). Character input consumes one character (BMP only; non-BMP characters do not round-trip); integer input consumes one line and parses it as an integer. Reads past the end reflect.")] string? input = null,
        [Description("Optional fingerprint names to enable, for example [\"MODE\", \"BOOL\"]. Only the sandbox-safe set is allowed: NULL, 3DSP, ARRY, BASE, BOOL, CPLI, DATE, FING, FIXP, FPDP, FPRT, FPSP, FRTH, HRTI, ICAL, IMTH, INDV, JSTR, LONG, MODE, MODU, ORTH, RAND, REFC, ROMA, SETS, STCK, STRN, SUBR, TERM, TIME, TOYS. DIRF, EVAR, FILE, SOCK, and TURT cannot be enabled through MCP.")] string[]? fingerprints = null,
        [Description("Execution timeout in milliseconds, including source parsing. Default 5000, capped at 30000.")] int? timeoutMs = null,
        [Description("Maximum output bytes returned, counted as UTF-8 bytes. Default 65536, capped at 1048576.")] int? maxOutputBytes = null,
        [Description("Maximum executed steps. One step is one instruction execution by one instruction pointer, totaled over all instruction pointers; a fingerprint call counts as one step. Default 10000000, capped at 100000000.")] long? maxSteps = null,
        CancellationToken cancellationToken = default)
    {
        if (source is null)
            return Invalid("source is required.");
        if (source.Length == 0)
            return Invalid("source must not be empty.");
        if (source.Length > MaxSourceLength)
            return Invalid($"source must be at most {MaxSourceLength} characters.");
        if (input is not null && input.Length > MaxInputLength)
            return Invalid($"input must be at most {MaxInputLength} characters.");
        if (timeoutMs is <= 0 || maxOutputBytes is <= 0 || maxSteps is <= 0)
            return Invalid("timeoutMs, maxOutputBytes, and maxSteps must be positive when specified.");
        if (!TryCreateFingerprints(fingerprints, out var fingerprintInstances, out var fingerprintError))
            return Invalid(fingerprintError);

        var effectiveTimeoutMs = Math.Min(timeoutMs ?? DefaultTimeoutMs, TimeoutMsCap);
        var effectiveMaxOutputBytes = Math.Min(maxOutputBytes ?? DefaultMaxOutputBytes, MaxOutputBytesCap);
        var effectiveMaxSteps = Math.Min(maxSteps ?? DefaultMaxSteps, MaxStepsCap);

        // The processor loop never yields for non-I/O instructions, so run it on a
        // worker thread to keep the MCP transport responsive to cancellation.
        return await Task.Run(
            () => RunCore(source, input ?? string.Empty, fingerprintInstances, effectiveTimeoutMs, effectiveMaxOutputBytes, effectiveMaxSteps, cancellationToken),
            CancellationToken.None).ConfigureAwait(false);
    }

    static FungeRunResult Invalid(string error)
        => new("invalid_request", string.Empty, null, false, error, 0);

    static bool TryCreateFingerprints(
        string[]? names,
        out IFingerprint[] instances,
        out string error)
    {
        instances = [];
        error = string.Empty;
        if (names is null || names.Length == 0)
            return true;
        if (names.Length > MaxFingerprintNames)
        {
            error = $"fingerprints must contain at most {MaxFingerprintNames} names.";
            return false;
        }

        var created = new List<IFingerprint>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rawName in names)
        {
            var name = rawName?.Trim().ToUpperInvariant() ?? string.Empty;
            if (BlockedFingerprintNames.Contains(name))
            {
                DisposeFingerprints(created);
                error = $"fingerprint '{name}' cannot be enabled through MCP " +
                    "(it performs filesystem, environment, or network I/O).";
                return false;
            }
            if (!seen.Add(name))
                continue;
            if (CreateFingerprint(name) is not { } fingerprint)
            {
                DisposeFingerprints(created);
                error = $"unknown fingerprint '{rawName}'. Allowed: {string.Join(", ", AllowedFingerprintNames)}.";
                return false;
            }
            created.Add(fingerprint);
        }
        instances = [.. created];
        return true;
    }

    // Returns null for names outside the allowed set; the caller reports
    // them as unknown. Keep in sync with AllowedFingerprintNames.
    static IFingerprint? CreateFingerprint(string name) => name switch
    {
        "NULL" => NullFingerprint.Instance,
        "3DSP" => new ThreeDeeSpaceFingerprint(),
        "ARRY" => new ArrayFingerprint(),
        "BASE" => new BaseFingerprint(),
        "BOOL" => new BoolFingerprint(),
        "CPLI" => new ComplexIntegerFingerprint(),
        "DATE" => new DateFingerprint(),
        "FING" => new FingerprintSemanticsFingerprint(),
        "FIXP" => new FixedPointFingerprint(),
        "FPDP" => new DoublePrecisionFloatFingerprint(),
        "FPRT" => new FormattedPrintFingerprint(),
        "FPSP" => new SinglePrecisionFloatFingerprint(),
        "FRTH" => new ForthFingerprint(),
        "HRTI" => new HighResTimerFingerprint(),
        "ICAL" => new IntercalFingerprint(),
        "IMTH" => new IntegerMathFingerprint(),
        "INDV" => new IndirectVectorFingerprint(),
        "JSTR" => new JstrFingerprint(),
        "LONG" => new LongIntegerFingerprint(),
        "MODE" => new ModeFingerprint(),
        "MODU" => new ModuloFingerprint(),
        "ORTH" => new OrthogonalFingerprint(),
        "RAND" => new RandomFingerprint(),
        "REFC" => new ReferencedCellsFingerprint(),
        "ROMA" => new RomanFingerprint(),
        "SETS" => new SetOperationsFingerprint(),
        "STCK" => new StackManipulationFingerprint(),
        "STRN" => new StringFingerprint(),
        "SUBR" => new SubroutineFingerprint(),
        "TERM" => new TerminalFingerprint(),
        "TIME" => new TimeFingerprint(),
        "TOYS" => new ToysFingerprint(),
        _ => null,
    };

    static async Task<FungeRunResult> RunCore(
        string source,
        string input,
        IFingerprint[] fingerprints,
        int timeoutMs,
        int maxOutputBytes,
        long maxSteps,
        CancellationToken cancellationToken)
    {
        // Start the timeout budget before parsing so parse time counts
        // against timeoutMs. The parser checks the token per character and
        // stores cells sparsely, so source length bounds parse memory.
        using var timeoutSource = new CancellationTokenSource(timeoutMs);
        return await RunCore(source, input, fingerprints, timeoutMs, maxOutputBytes, maxSteps, cancellationToken, timeoutSource.Token)
            .ConfigureAwait(false);
    }

    // The timeout token is a parameter so tests can pre-cancel it and
    // deterministically exercise the timeout paths.
    internal static async Task<FungeRunResult> RunCore(
        string source,
        string input,
        IFingerprint[] fingerprints,
        int timeoutMs,
        int maxOutputBytes,
        long maxSteps,
        CancellationToken cancellationToken,
        CancellationToken timeoutToken)
    {
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutToken);
        var token = linkedSource.Token;

        var output = new StringBuilder();
        var outputBytes = 0;
        var truncated = false;
        int? exitCode = null;
        string status;
        string? error = null;

        var inputIndex = 0;
        FungeContext? context = null;
        try
        {
            // Fresh space per run: p rewrites stay inside this execution.
            var space = FungeParser.Parse(source, token);
            context = new FungeContext(space, new FungeProcessorOptions
            {
                // y must not leak host arguments or environment.
                CommandLineArguments = [],
                EnvironmentVariables = [],
                Fingerprints = fingerprints,
                // Host-touching core instructions are always gated off in
                // MCP mode; the client cannot re-enable them.
                EnableSystemExecution = false,
                EnableFileInput = false,
                EnableFileOutput = false,
                // Resource limits: not client-adjustable.
                MaxStackCells = MaxStackCells,
                MaxSpaceCells = MaxSpaceCells,
                MaxInstructionPointers = MaxInstructionPointers,
                MaxCellsPerInstruction = MaxCellsPerInstruction,
            })
            {
                MaxSteps = maxSteps,
            };
            var processor = new FungeProcessor(context);
            await foreach (var ioEvent in processor.RunAsyncEnumerable(cancellationToken: token).ConfigureAwait(false))
            {
                var outputText = ioEvent switch
                {
                    IOEvent.OutputCharEvent outputChar => outputChar.Output.ToString(),
                    IOEvent.OutputIntEvent outputInt => outputInt.Output.ToString(CultureInfo.InvariantCulture),
                    IOEvent.OutputStringEvent or IOEvent.OutputLineEvent
                        => ioEvent is IOEvent.OutputLineEvent line ? line.Output + "\n" : ((IOEvent.OutputStringEvent)ioEvent).Output,
                    _ => null,
                };
                if (outputText is not null)
                {
                    if (!TryAppend(output, outputText, maxOutputBytes, ref outputBytes))
                    {
                        truncated = true;
                        return Result("output_limit", output, null, truncated,
                            $"Output limit of {maxOutputBytes} bytes reached.", context.Steps);
                    }
                    continue;
                }

                switch (ioEvent)
                {
                    case IOEvent.InputCharEvent inputChar:
                        if (inputIndex < input.Length)
                            inputChar.Write(input[inputIndex++]);
                        break;
                    case IOEvent.InputIntEvent inputInt:
                        if (TryReadInputInt(input, ref inputIndex, out var value))
                            inputInt.Write(value);
                        break;
                    case IOEvent.InputLineEvent inputLine:
                        if (TryReadInputLine(input, ref inputIndex) is { } line)
                            inputLine.Write(line);
                        break;
                    case IOEvent.EndEvent end:
                        exitCode = end.ExitCode;
                        break;
                }
            }

            // The processor yields a normal End event even when cancelled, so
            // distinguish timeout by our own cancellation state.
            if (timeoutToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                status = "timeout";
                exitCode = null;
                error = $"Execution timed out after {timeoutMs} ms.";
            }
            else if (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }
            else
            {
                status = "completed";
            }
        }
        catch (OperationCanceledException) when (timeoutToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            status = "timeout";
            exitCode = null;
            error = $"Execution timed out after {timeoutMs} ms.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (FungeStepLimitException)
        {
            status = "step_limit";
            exitCode = null;
            error = $"Step limit of {maxSteps} reached.";
        }
        catch (Exception ex)
        {
            // Includes FungeInstructionDisabledException for gated = / i / o
            // and FungeResourceLimitException for resource-limit breaches;
            // their messages state the mode/limit. An OperationCanceledException
            // unrelated to host cancellation or the timeout also lands here
            // as runtime_error.
            status = "runtime_error";
            exitCode = null;
            error = ex.Message;
        }
        finally
        {
            DisposeFingerprints(fingerprints);
        }
        return Result(status, output, exitCode, truncated, error, context?.Steps ?? 0);

        static FungeRunResult Result(string status, StringBuilder output, int? exitCode, bool truncated, string? error, long steps)
            => new(status, output.ToString(), exitCode, truncated, error, steps);
    }

    // No currently allowed fingerprint is IDisposable, but disposal is
    // part of the lifecycle contract: a future allowed fingerprint (or
    // an internal caller) must not silently leak. Internal so tests can
    // cover it with a disposable fake.
    internal static void DisposeFingerprints(IEnumerable<IFingerprint> fingerprints)
    {
        foreach (var fingerprint in fingerprints)
        {
            if (fingerprint is IDisposable disposable)
                disposable.Dispose();
        }
    }

    // Consumes one line from the input and parses it as an integer, matching the
    // console interpreter's ReadLine + int.TryParse behavior. Returns false at
    // end of input or when the line does not parse; the instruction reflects then.
    static bool TryReadInputInt(string input, ref int inputIndex, out int value)
    {
        value = 0;
        var line = TryReadInputLine(input, ref inputIndex);
        return line is not null
            && int.TryParse(line, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    static string? TryReadInputLine(string input, ref int inputIndex)
    {
        if (inputIndex >= input.Length)
            return null;
        var lineEnd = input.IndexOf('\n', inputIndex);
        var line = lineEnd < 0
            ? input[inputIndex..]
            : input[inputIndex..lineEnd];
        inputIndex = lineEnd < 0 ? input.Length : lineEnd + 1;
        return line.TrimEnd('\r');
    }

    // Appends as much of text as fits within the UTF-8 byte limit. Returns
    // false when text did not fit entirely (output limit reached).
    static bool TryAppend(StringBuilder output, string text, int maxOutputBytes, ref int outputBytes)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            var runeBytes = rune.Utf8SequenceLength;
            if (outputBytes + runeBytes > maxOutputBytes)
                return false;
            output.Append(rune.ToString());
            outputBytes += runeBytes;
        }
        return true;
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
            TypeInfoResolver = FungeMcpJsonContext.Default,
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
                "Use funge_run to execute Funge-98 programs and verify their output and exit code. " +
                "Execution is one-shot and bounded by step, time, output, and resource limits; " +
                "host-touching instructions (=, i, o) are disabled.",
            ToolCollection =
            [
                // Explicit registration only; no assembly scanning (Native AOT).
                McpServerTool.Create(
                    (Func<string, string?, string[]?, int?, int?, long?, CancellationToken, Task<FungeRunResult>>)FungeMcpTools.RunAsync,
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
