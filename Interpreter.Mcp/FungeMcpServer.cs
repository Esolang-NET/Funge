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
/// A 3-D position or vector in a <c>funge_step</c> state snapshot.
/// </summary>
/// <param name="X">X coordinate.</param>
/// <param name="Y">Y coordinate.</param>
/// <param name="Z">Z coordinate.</param>
public sealed record FungeStepPosition(
    [property: JsonPropertyName("x")]
    [property: Description("X coordinate.")]
    int X,
    [property: JsonPropertyName("y")]
    [property: Description("Y coordinate.")]
    int Y,
    [property: JsonPropertyName("z")]
    [property: Description("Z coordinate.")]
    int Z);

/// <summary>
/// One step as reported in a <c>funge_step</c> state snapshot: the most
/// recently completed step, or a step currently waiting for input.
/// </summary>
/// <param name="InstructionPointerId">ID of the instruction pointer that executed (or is executing) the step.</param>
/// <param name="Cell">Executed cell value.</param>
/// <param name="CellChar">Executed cell as a character when printable ASCII, otherwise <see langword="null"/>.</param>
/// <param name="Position">Instruction pointer position at which the step started.</param>
/// <param name="MayWaitForInput">Whether the instruction may wait for input, determined before it ran.</param>
/// <param name="IsFingerprint">Whether the step dispatched a loaded fingerprint instruction.</param>
public sealed record FungeStepLastStep(
    [property: JsonPropertyName("instructionPointerId")]
    [property: Description("ID of the instruction pointer that executed (or is executing) the step. IDs are unique within the execution.")]
    int InstructionPointerId,
    [property: JsonPropertyName("cell")]
    [property: Description("Executed cell value.")]
    int Cell,
    [property: JsonPropertyName("cellChar")]
    [property: Description("Executed cell as a character when it is printable ASCII (32-126), otherwise null.")]
    string? CellChar,
    [property: JsonPropertyName("position")]
    [property: Description("Instruction pointer position at which the step started.")]
    FungeStepPosition Position,
    [property: JsonPropertyName("mayWaitForInput")]
    [property: Description("Whether the instruction may wait for input, determined before it ran from the core instruction or the declared fingerprint descriptor.")]
    bool MayWaitForInput,
    [property: JsonPropertyName("isFingerprint")]
    [property: Description("Whether the step dispatched a loaded fingerprint instruction.")]
    bool IsFingerprint);

/// <summary>
/// One instruction pointer in a <c>funge_step</c> state snapshot.
/// </summary>
/// <param name="Id">Instruction pointer ID.</param>
/// <param name="Position">Current position (at a step boundary, before advancing to the next cell).</param>
/// <param name="Delta">Movement delta.</param>
/// <param name="Offset">Storage offset used by <c>g</c>/<c>p</c>.</param>
/// <param name="StringMode">Whether string mode is active.</param>
/// <param name="IsStopped">Whether the instruction pointer has stopped (by <c>@</c>).</param>
/// <param name="Modes">Active MODE modes.</param>
/// <param name="StackStack">Stack stack, bottom stack first, each stack bottom element first.</param>
/// <param name="StackDepths">Depth of each reported stack before truncation.</param>
/// <param name="StackCount">Total number of stacks before truncation.</param>
/// <param name="StackTruncated">Whether stacks or elements were omitted.</param>
/// <param name="Semantics">Loaded fingerprint instruction letters.</param>
public sealed record FungeStepInstructionPointer(
    [property: JsonPropertyName("id")]
    [property: Description("Instruction pointer ID, unique within the execution.")]
    int Id,
    [property: JsonPropertyName("position")]
    [property: Description("Current position. At a paused step boundary (steps > 0) this is where the instruction pointer sits after the completed step, before advancing to the next cell; delta shows where it goes next. At steps 0 it is the initial cell about to execute. For waiting_input, output_limit, timeout, and runtime_error stops, the instruction pointer is at the waiting or failing instruction, and effects that instruction already applied (such as operand pops) are visible in the state even though its step is not counted.")]
    FungeStepPosition Position,
    [property: JsonPropertyName("delta")]
    [property: Description("Movement delta (direction and step size).")]
    FungeStepPosition Delta,
    [property: JsonPropertyName("offset")]
    [property: Description("Storage offset used by g and p.")]
    FungeStepPosition Offset,
    [property: JsonPropertyName("stringMode")]
    [property: Description("Whether string mode is active.")]
    bool StringMode,
    [property: JsonPropertyName("isStopped")]
    [property: Description("Whether the instruction pointer has stopped by executing @. A stopped instruction pointer is removed after its step, so this is mainly observable when paused exactly on the @ step.")]
    bool IsStopped,
    [property: JsonPropertyName("modes")]
    [property: Description("Active MODE modes, in hover, invert, queue, switch order; empty when none.")]
    string[] Modes,
    [property: JsonPropertyName("stackStack")]
    [property: Description("Stack stack as nested arrays: bottom stack first (the last array is the top of stack stack, TOSS), each stack bottom element first (the last number is its top). At most the top 32 stacks and the top 256 elements of each stack are included; stackDepths, stackCount, and stackTruncated report what was omitted.")]
    int[][] StackStack,
    [property: JsonPropertyName("stackDepths")]
    [property: Description("Depth of each reported stack before element truncation, parallel to stackStack.")]
    int[] StackDepths,
    [property: JsonPropertyName("stackCount")]
    [property: Description("Total number of stacks in the stack stack before truncation.")]
    int StackCount,
    [property: JsonPropertyName("stackTruncated")]
    [property: Description("Whether stackStack omits any stack or element by the reporting limits.")]
    bool StackTruncated,
    [property: JsonPropertyName("semantics")]
    [property: Description("Fingerprint instruction letters with loaded semantics on this instruction pointer, A-Z ascending.")]
    string[] Semantics);

/// <summary>
/// One funge-space cell that differs from the initial source space in a
/// <c>funge_step</c> state snapshot.
/// </summary>
/// <param name="Position">Cell position.</param>
/// <param name="Cell">Current cell value (32 when the cell was erased back to space).</param>
/// <param name="CellChar">Current cell as a character when printable ASCII, otherwise <see langword="null"/>.</param>
public sealed record FungeStepSpaceChange(
    [property: JsonPropertyName("position")]
    [property: Description("Cell position.")]
    FungeStepPosition Position,
    [property: JsonPropertyName("cell")]
    [property: Description("Current cell value; 32 (space) when the cell was erased back to space.")]
    int Cell,
    [property: JsonPropertyName("cellChar")]
    [property: Description("Current cell as a character when it is printable ASCII (32-126), otherwise null.")]
    string? CellChar);

/// <summary>
/// What a <c>funge_step</c> execution is waiting for when its status is
/// <c>waiting_input</c>.
/// </summary>
/// <param name="Kind">Kind of input awaited: <c>char</c>, <c>int</c>, or <c>line</c>.</param>
/// <param name="InstructionPointerId">Waiting instruction pointer ID, when known.</param>
/// <param name="Cell">Waiting instruction cell value, when known.</param>
/// <param name="CellChar">Waiting instruction cell as a character when printable ASCII.</param>
/// <param name="Position">Waiting instruction position, when known.</param>
public sealed record FungeStepWaitingForInput(
    [property: JsonPropertyName("kind")]
    [property: Description("Kind of input awaited: char for character input (~, append at least one character), int for integer input (&, append an integer line terminated by a newline), or line for line input (BASE I / STRN I, append a line terminated by a newline). For int and line, if a partial line was already supplied without its newline, complete that line by appending the rest of it and a newline, or pass inputClosed to read the partial line as the final line.")]
    string Kind,
    [property: JsonPropertyName("instructionPointerId")]
    [property: Description("ID of the instruction pointer waiting for input, or null when not known.")]
    int? InstructionPointerId,
    [property: JsonPropertyName("cell")]
    [property: Description("Cell value of the waiting instruction, or null when not known.")]
    int? Cell,
    [property: JsonPropertyName("cellChar")]
    [property: Description("Cell of the waiting instruction as a character when printable ASCII, otherwise null.")]
    string? CellChar,
    [property: JsonPropertyName("position")]
    [property: Description("Position of the waiting instruction, or null when not known.")]
    FungeStepPosition? Position);

/// <summary>
/// Interpreter state at the stop point of a <c>funge_step</c> execution.
/// </summary>
/// <param name="LastStep">Most recently completed step, or <see langword="null"/> before the first step.</param>
/// <param name="InstructionPointers">Live instruction pointers, in execution order, bounded.</param>
/// <param name="InstructionPointerCount">Total instruction pointer count before truncation.</param>
/// <param name="SpaceChanges">Cells differing from the initial source space, bounded.</param>
/// <param name="SpaceChangeCount">Total changed-cell count before truncation.</param>
/// <param name="WaitingForInput">Steps currently waiting for input.</param>
public sealed record FungeStepState(
    [property: JsonPropertyName("lastStep")]
    [property: Description("The most recently completed step, or null before the first step completes.")]
    FungeStepLastStep? LastStep,
    [property: JsonPropertyName("instructionPointers")]
    [property: Description("Instruction pointers in execution order, at most 256. An instruction pointer stopped by @ is removed after its step; when the program quits (q), times out, or fails, the instruction pointers alive at that point remain listed.")]
    FungeStepInstructionPointer[] InstructionPointers,
    [property: JsonPropertyName("instructionPointerCount")]
    [property: Description("Total number of instruction pointers before the 256 reporting limit.")]
    int InstructionPointerCount,
    [property: JsonPropertyName("spaceChanges")]
    [property: Description("Funge-space cells whose current value differs from the initial parsed source, sorted by z, then y, then x, at most 256. Includes cells erased back to space (cell 32).")]
    FungeStepSpaceChange[] SpaceChanges,
    [property: JsonPropertyName("spaceChangeCount")]
    [property: Description("Total number of changed funge-space cells before the 256 reporting limit.")]
    int SpaceChangeCount,
    [property: JsonPropertyName("waitingForInput")]
    [property: Description("Steps that may wait for input and are currently executing; at most one entry today because instruction pointers execute one at a time.")]
    FungeStepLastStep[] WaitingForInput);

/// <summary>
/// Structured result of a single <c>funge_step</c> MCP tool call.
/// </summary>
/// <param name="Status">
/// One of <c>paused</c>, <c>waiting_input</c>, <c>completed</c>,
/// <c>timeout</c>, <c>output_limit</c>, <c>invalid_request</c>, or
/// <c>runtime_error</c>.
/// </param>
/// <param name="OutputText">Output of completed steps from the start up to the stop point.</param>
/// <param name="Steps">Number of steps actually completed.</param>
/// <param name="RequestedSteps">Requested total step count, after server-side clamping.</param>
/// <param name="Truncated">Whether output was cut off by the output limit.</param>
/// <param name="InputConsumed">Input characters consumed so far.</param>
/// <param name="WaitingForInput">Awaited input when status is <c>waiting_input</c>, otherwise <see langword="null"/>.</param>
/// <param name="ExitCode">Exit code from <c>q</c> (0 when the program ends via <c>@</c>); null unless completed.</param>
/// <param name="State">Interpreter state at the stop point, or <see langword="null"/> when no execution started.</param>
/// <param name="Error">Error detail, or <see langword="null"/> on success.</param>
public sealed record FungeStepResult(
    [property: JsonPropertyName("status")]
    [property: Description("Outcome of the step execution: paused (requested step count reached), waiting_input (input exhausted before the requested step count; append input and call again, or pass inputClosed), completed (program finished before the requested step count), timeout, output_limit, invalid_request, or runtime_error. Always check this field; run outcomes are reported in this structured result and do not set the MCP result's isError flag.")]
    string Status,
    [property: JsonPropertyName("outputText")]
    [property: Description("Program output of completed steps from the start up to the stop point. Integer output (.) is appended as decimal digits followed by a space; character output (,) as-is. Output of a step that did not complete (for example the output that hit output_limit, or output produced before an input wait in the same step) is not included.")]
    string OutputText,
    [property: JsonPropertyName("steps")]
    [property: Description("Number of steps actually completed. One step is one instruction execution by one instruction pointer, totaled over all instruction pointers; a fingerprint call counts as one step and k operand executions count in addition to k itself. A step stopped by waiting_input, output_limit, timeout, or runtime_error is not counted.")]
    long Steps,
    [property: JsonPropertyName("requestedSteps")]
    [property: Description("Requested total step count after server-side clamping (default 1000, capped at 100000000), also reported for invalid_request.")]
    long RequestedSteps,
    [property: JsonPropertyName("truncated")]
    [property: Description("Whether output was cut off by the maxOutputBytes limit.")]
    bool Truncated,
    [property: JsonPropertyName("inputConsumed")]
    [property: Description("Number of input characters consumed up to the stop point. Input awaited by a waiting_input stop, including an unterminated partial line, is not consumed.")]
    long InputConsumed,
    [property: JsonPropertyName("waitingForInput")]
    [property: Description("What input is awaited when status is waiting_input; otherwise null.")]
    FungeStepWaitingForInput? WaitingForInput,
    [property: JsonPropertyName("exitCode")]
    [property: Description("Program exit code: the value popped by q, or 0 when the program ends without q (for example via @). Null unless status is completed. A program that ends exactly at the requested step count reports paused, not completed, so increase steps by one to observe completion and the exit code.")]
    int? ExitCode,
    [property: JsonPropertyName("state")]
    [property: Description("Interpreter state at the stop point (last completed step, instruction pointers with their stack stacks, funge-space changes from the initial source, and waiting steps). Null when status is invalid_request, or when no execution started (for example timeout during parsing).")]
    FungeStepState? State,
    [property: JsonPropertyName("error")]
    [property: Description("Error or limit detail, or null when status is paused, waiting_input, or completed.")]
    string? Error);

/// <summary>
/// Source-generated JSON metadata for the MCP tool surface (Native AOT safe).
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(FungeRunResult))]
[JsonSerializable(typeof(FungeStepResult))]
[JsonSerializable(typeof(FungeStepState))]
[JsonSerializable(typeof(FungeStepPosition))]
[JsonSerializable(typeof(FungeStepLastStep))]
[JsonSerializable(typeof(FungeStepInstructionPointer))]
[JsonSerializable(typeof(FungeStepSpaceChange))]
[JsonSerializable(typeof(FungeStepWaitingForInput))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(string[]))]
[JsonSerializable(typeof(int?))]
[JsonSerializable(typeof(long?))]
[JsonSerializable(typeof(bool?))]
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
    /// <summary>Default total step count for <c>funge_step</c>.</summary>
    public const long DefaultSteps = 1_000;
    /// <summary>Maximum instruction pointers reported in a <c>funge_step</c> state.</summary>
    public const int MaxStateInstructionPointers = 256;
    /// <summary>Maximum stacks per instruction pointer reported in a <c>funge_step</c> state.</summary>
    public const int MaxStateStacksPerInstructionPointer = 32;
    /// <summary>Maximum elements per stack reported in a <c>funge_step</c> state.</summary>
    public const int MaxStateStackElementsPerStack = 256;
    /// <summary>Maximum changed funge-space cells reported in a <c>funge_step</c> state.</summary>
    public const int MaxStateSpaceChanges = 256;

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
        if (ValidateRequest(source, input, timeoutMs, maxOutputBytes) is { } validationError)
            return Invalid(validationError);
        if (maxSteps is <= 0)
            return Invalid("maxSteps must be positive when specified.");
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


    /// <summary>
    /// Executes a Funge-98 program from the start up to a total step count
    /// (stateless re-execution) and returns the interpreter state at
    /// that point.
    /// </summary>
    /// <param name="source">Funge-98 source code. Newlines separate rows; form feeds separate planes.</param>
    /// <param name="input">Optional input text in full. Character input (~) consumes one character; integer input (&amp;) consumes one line.</param>
    /// <param name="fingerprints">Optional fingerprint names to enable (sandbox-safe set only).</param>
    /// <param name="steps">Total step count to reach (default 1000, capped at 100000000; 0 observes the initial state).</param>
    /// <param name="inputClosed">Whether the input is complete; when true, reads past the end reflect instead of waiting.</param>
    /// <param name="timeoutMs">Execution timeout in milliseconds (default 5000, capped at 30000).</param>
    /// <param name="maxOutputBytes">Maximum output bytes returned, counted as UTF-8 bytes (default 65536, capped at 1048576).</param>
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
    [Description("Execute a Funge-98 (Befunge-98) program from the start up to a total step count and return the interpreter state " +
        "(last completed step, instruction pointers with their stack stacks, and funge-space changes from the initial source) " +
        "at that point, for debugging. " +
        "The server is stateless: every call re-executes from the beginning, so increase steps to advance, " +
        "decrease it to go back, and pass the full input text each time. " +
        "Programs using nondeterministic instructions (such as ?, y, and the RAND, TIME, DATE, HRTI, and TOYS fingerprints) " +
        "may take a different path on each call, so the same call can return different states; that is inherent to those instructions. " +
        "If the program needs more input than supplied, status is waiting_input unless inputClosed is true, " +
        "in which case reads past the end reflect as in funge_run; an integer or line input whose line is not yet " +
        "newline-terminated also waits unless inputClosed declares it the final line. " +
        "Output is the output of completed steps from the start up to the stop point. " +
        "Character I/O is BMP-only: characters outside the Basic Multilingual Plane do not round-trip. " +
        "The host-touching core instructions are disabled as in funge_run: = (system execution) and i/o (file access) fail with runtime_error, " +
        "and y exposes no command-line arguments or environment variables. " +
        "Fingerprints are disabled unless named in the fingerprints parameter; only the sandbox-safe set can be enabled " +
        "(DIRF, EVAR, FILE, SOCK, and TURT are rejected). " +
        "The reported state is bounded: at most 256 instruction pointers, 32 stacks per instruction pointer, " +
        "256 elements per stack, and 256 changed funge-space cells, with totals and stackTruncated reporting what was omitted. " +
        "One step is one instruction execution by one instruction pointer, totaled over all instruction pointers; a fingerprint call counts as one step. " +
        "Execution is bounded by steps, timeoutMs, and maxOutputBytes (server-side caps apply), plus the same fixed resource limits as funge_run, " +
        "which fail with runtime_error when exceeded. " +
        "Check the status field of the result for the outcome.")]
    public static async Task<FungeStepResult> StepAsync(
        [Description("Funge-98 source code, at most 1000000 characters. Newlines separate rows and form feeds separate planes.")] string source,
        [Description("Optional input text in full (at most 65536 characters). Pass the whole input on every call; inputConsumed in the result reports how much was read. Character input consumes one character (BMP only; non-BMP characters do not round-trip); integer input consumes one newline-terminated line and parses it as an integer; BASE I and STRN I consume one newline-terminated line.")] string? input = null,
        [Description("Optional fingerprint names to enable, for example [\"MODE\", \"BOOL\"]. Only the sandbox-safe set is allowed: NULL, 3DSP, ARRY, BASE, BOOL, CPLI, DATE, FING, FIXP, FPDP, FPRT, FPSP, FRTH, HRTI, ICAL, IMTH, INDV, JSTR, LONG, MODE, MODU, ORTH, RAND, REFC, ROMA, SETS, STCK, STRN, SUBR, TERM, TIME, TOYS. DIRF, EVAR, FILE, SOCK, and TURT cannot be enabled through MCP.")] string[]? fingerprints = null,
        [Description("Total step count to reach from the start. One step is one instruction execution by one instruction pointer, totaled over all instruction pointers; a fingerprint call counts as one step. Default 1000, capped at 100000000. Zero observes the initial state.")] long? steps = null,
        [Description("Declare the input complete. When true, reads past the end reflect and an unterminated final integer or line input is read as-is; when false or omitted, exhausting the input stops with status waiting_input.")] bool? inputClosed = null,
        [Description("Execution timeout in milliseconds, including source parsing. Default 5000, capped at 30000.")] int? timeoutMs = null,
        [Description("Maximum output bytes returned, counted as UTF-8 bytes. Default 65536, capped at 1048576.")] int? maxOutputBytes = null,
        CancellationToken cancellationToken = default)
    {
        var requestedSteps = Math.Clamp(steps ?? DefaultSteps, 0, MaxStepsCap);
        if (ValidateRequest(source, input, timeoutMs, maxOutputBytes) is { } validationError)
            return InvalidStep(validationError, requestedSteps);
        if (steps is < 0)
            return InvalidStep("steps must not be negative, and timeoutMs and maxOutputBytes must be positive when specified.", requestedSteps);
        if (!TryCreateFingerprints(fingerprints, out var fingerprintInstances, out var fingerprintError))
            return InvalidStep(fingerprintError, requestedSteps);

        var effectiveTimeoutMs = Math.Min(timeoutMs ?? DefaultTimeoutMs, TimeoutMsCap);
        var effectiveMaxOutputBytes = Math.Min(maxOutputBytes ?? DefaultMaxOutputBytes, MaxOutputBytesCap);

        // As in RunAsync, keep the transport responsive to cancellation.
        return await Task.Run(
            () => StepCore(source, input ?? string.Empty, fingerprintInstances, requestedSteps, inputClosed ?? false, effectiveTimeoutMs, effectiveMaxOutputBytes, cancellationToken),
            CancellationToken.None).ConfigureAwait(false);
    }

    // Validation shared by funge_run and funge_step. Returns the error
    // message, or null when the request is acceptable.
    static string? ValidateRequest(string source, string? input, int? timeoutMs, int? maxOutputBytes)
    {
        if (source is null)
            return "source is required.";
        if (source.Length == 0)
            return "source must not be empty.";
        if (source.Length > MaxSourceLength)
            return $"source must be at most {MaxSourceLength} characters.";
        if (input is not null && input.Length > MaxInputLength)
            return $"input must be at most {MaxInputLength} characters.";
        if (timeoutMs is <= 0 || maxOutputBytes is <= 0)
            return "timeoutMs and maxOutputBytes must be positive when specified.";
        return null;
    }

    static FungeRunResult Invalid(string error)
        => new("invalid_request", string.Empty, null, false, error, 0);

    static FungeStepResult InvalidStep(string error, long requestedSteps)
        => new("invalid_request", string.Empty, 0, requestedSteps, false, 0, null, null, null, error);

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
            context = CreateContext(space, fingerprints, maxSteps);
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


    static async Task<FungeStepResult> StepCore(
        string source,
        string input,
        IFingerprint[] fingerprints,
        long requestedSteps,
        bool inputClosed,
        int timeoutMs,
        int maxOutputBytes,
        CancellationToken cancellationToken)
    {
        // Start the timeout budget before parsing, as in RunCore.
        using var timeoutSource = new CancellationTokenSource(timeoutMs);
        return await StepCore(source, input, fingerprints, requestedSteps, inputClosed,
            timeoutMs, maxOutputBytes, cancellationToken, timeoutSource.Token).ConfigureAwait(false);
    }

    // The timeout token is a parameter so tests can pre-cancel it and
    // deterministically exercise the timeout paths, as with RunCore.
    internal static async Task<FungeStepResult> StepCore(
        string source,
        string input,
        IFingerprint[] fingerprints,
        long requestedSteps,
        bool inputClosed,
        int timeoutMs,
        int maxOutputBytes,
        CancellationToken cancellationToken,
        CancellationToken timeoutToken)
    {
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutToken);
        var token = linkedSource.Token;

        // Output is committed only when its step completes: output of a
        // step stopped by waiting_input, output_limit, or timeout is
        // not reported, matching the completed-step count. A single
        // step can produce several output events (for example .
        // yields the integer and then the trailing space), so they are
        // buffered until the step event.
        var output = new StringBuilder();
        var outputBytes = 0;
        var pendingOutput = new StringBuilder();
        var pendingOutputBytes = 0;
        var truncated = false;
        int? exitCode = null;
        long completedSteps = 0;
        var inputIndex = 0;
        // Input consumption is committed only when its step completes,
        // like output: input read by a step stopped by waiting_input,
        // output_limit, timeout, or runtime_error is not reported.
        var committedInputIndex = 0;
        string status;
        string? error = null;

        FungeContext? context = null;
        try
        {
            // Fresh space per call: stateless re-execution from the start.
            var space = FungeParser.Parse(source, token);
            context = CreateContext(space, fingerprints, maxSteps: null);
            if (requestedSteps == 0)
            {
                // Observing the initial state; the program is not
                // executed even if it would terminate immediately.
                return Result("paused", output, 0, requestedSteps, truncated,
                    inputIndex, null, null, BuildState(context), null);
            }

            var processor = new FungeProcessor(context);
            await foreach (var ioEvent in processor
                .RunAsyncEnumerable(emitStepEvents: true, cancellationToken: token)
                .ConfigureAwait(false))
            {
                if (ioEvent is IOEvent.StepEvent stepEvent)
                {
                    completedSteps = stepEvent.Steps;
                    // The step completed, so its buffered output counts.
                    output.Append(pendingOutput);
                    outputBytes += pendingOutputBytes;
                    pendingOutput.Clear();
                    pendingOutputBytes = 0;
                    committedInputIndex = inputIndex;
                    if (completedSteps >= requestedSteps)
                    {
                        return Result("paused", output, completedSteps, requestedSteps,
                            truncated, committedInputIndex, null, null, BuildState(context), null);
                    }
                    // Checked here too, not only before I/O events: a
                    // timeout that fired during a non-I/O step must
                    // stop at this boundary instead of resuming the
                    // processor for the post-step advance.
                    token.ThrowIfCancellationRequested();
                    continue;
                }

                // Timeout / caller cancellation is checked at every
                // event boundary (after a step event has been counted,
                // before an I/O event is acted on), so it surfaces as
                // OperationCanceledException here instead of only
                // being visible after a graceful End event; the catch
                // below reports the timeout case with the boundary
                // state, and an I/O step stopped this way contributes
                // neither input consumption nor output.
                token.ThrowIfCancellationRequested();

                switch (ioEvent)
                {
                    case IOEvent.InputCharEvent inputChar:
                        if (inputIndex < input.Length)
                            inputChar.Write(input[inputIndex++]);
                        else if (!inputClosed)
                        {
                            // Stop with the input step unexecuted; the
                            // instruction does not reflect.
                            return Result("waiting_input", output, completedSteps, requestedSteps,
                                truncated, committedInputIndex, Waiting(context, "char"), null,
                                BuildState(context), null);
                        }
                        // inputClosed: write nothing (EOF reflects).
                        break;
                    case IOEvent.InputIntEvent inputInt:
                        if (inputIndex >= input.Length)
                        {
                            if (!inputClosed)
                            {
                                return Result("waiting_input", output, completedSteps, requestedSteps,
                                    truncated, committedInputIndex, Waiting(context, "int"), null,
                                    BuildState(context), null);
                            }
                            // inputClosed: write nothing (EOF reflects).
                        }
                        else if (input.IndexOf('\n', inputIndex) < 0 && !inputClosed)
                        {
                            // The final line is not newline-terminated
                            // yet, so it is not consumed: appending the
                            // rest of the line and re-executing reads it
                            // whole.
                            return Result("waiting_input", output, completedSteps, requestedSteps,
                                truncated, committedInputIndex, Waiting(context, "int"), null,
                                BuildState(context), null);
                        }
                        else if (TryReadInputInt(input, ref inputIndex, out var value))
                        {
                            inputInt.Write(value);
                        }
                        // An unparsable line is consumed and reflects,
                        // as in funge_run.
                        break;
                    case IOEvent.InputLineEvent inputLine:
                        if (inputIndex >= input.Length)
                        {
                            if (!inputClosed)
                            {
                                return Result("waiting_input", output, completedSteps, requestedSteps,
                                    truncated, committedInputIndex, Waiting(context, "line"), null,
                                    BuildState(context), null);
                            }
                            // inputClosed: write nothing (EOF reflects).
                        }
                        else if (input.IndexOf('\n', inputIndex) < 0 && !inputClosed)
                        {
                            return Result("waiting_input", output, completedSteps, requestedSteps,
                                truncated, committedInputIndex, Waiting(context, "line"), null,
                                BuildState(context), null);
                        }
                        else if (TryReadInputLine(input, ref inputIndex) is { } line)
                        {
                            inputLine.Write(line);
                        }
                        break;
                    case IOEvent.OutputCharEvent or IOEvent.OutputIntEvent
                        or IOEvent.OutputStringEvent or IOEvent.OutputLineEvent:
                        var outputText = ioEvent switch
                        {
                            IOEvent.OutputCharEvent outputChar => outputChar.Output.ToString(),
                            IOEvent.OutputIntEvent outputInt => outputInt.Output.ToString(CultureInfo.InvariantCulture),
                            _ => ioEvent is IOEvent.OutputLineEvent outputLine ? outputLine.Output + "\n" : ((IOEvent.OutputStringEvent)ioEvent).Output,
                        };
                        if (!TryAppend(pendingOutput, outputText,
                                maxOutputBytes - outputBytes, ref pendingOutputBytes))
                        {
                            truncated = true;
                            return Result("output_limit", output, completedSteps, requestedSteps,
                                truncated, committedInputIndex, null, null, BuildState(context),
                                $"Output limit of {maxOutputBytes} bytes reached.");
                        }
                        break;
                    case IOEvent.EndEvent end:
                        exitCode = end.ExitCode;
                        break;
                }
            }

            // The processor yields a normal End event even when cancelled,
            // so surface cancellation here instead: the catch below
            // reports the timeout case, and caller cancellation
            // propagates. Cancellation that struck after the program
            // ended but before this point is reported the same way.
            token.ThrowIfCancellationRequested();
            status = "completed";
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
        catch (Exception ex)
        {
            // Includes FungeInstructionDisabledException for gated = / i / o
            // and FungeResourceLimitException for resource-limit breaches.
            status = "runtime_error";
            exitCode = null;
            error = ex.Message;
        }
        finally
        {
            DisposeFingerprints(fingerprints);
        }
        return Result(status, output, context?.Steps ?? completedSteps, requestedSteps,
            truncated, committedInputIndex, null, exitCode,
            context is null ? null : BuildState(context), error);

        static FungeStepResult Result(
            string status,
            StringBuilder output,
            long steps,
            long requestedSteps,
            bool truncated,
            long inputConsumed,
            FungeStepWaitingForInput? waitingForInput,
            int? exitCode,
            FungeStepState? state,
            string? error)
            => new(status, output.ToString(), steps, requestedSteps, truncated,
                inputConsumed, waitingForInput, exitCode, state, error);
    }

    // The awaited-input report for a waiting_input stop. Which
    // instruction is waiting comes from the context, where the
    // processor publishes it before the handler runs (core & / ~
    // always, BASE I / STRN I from their declared descriptor).
    static FungeStepWaitingForInput Waiting(FungeContext context, string kind)
    {
        var waiting = context.WaitingForInput;
        return waiting.Count == 0
            ? new FungeStepWaitingForInput(kind, null, null, null, null)
            : new FungeStepWaitingForInput(
                kind,
                waiting[0].InstructionPointerId,
                waiting[0].Cell,
                CellChar(waiting[0].Cell),
                Position(waiting[0].Position));
    }

    static string? CellChar(int cell)
        => cell is >= 32 and <= 126 ? ((char)cell).ToString() : null;

    static FungeStepPosition Position(Esolang.Funge.Parser.FungeVector vector)
        => new(vector.X, vector.Y, vector.Z);

    static FungeStepLastStep StepInfo(FungeStepInfo info)
        => new(
            info.InstructionPointerId,
            info.Cell,
            CellChar(info.Cell),
            Position(info.Position),
            info.MayWaitForInput,
            info.Descriptor is not null);

    // Bounded state capture: the reporting limits are applied in
    // CaptureState, so the returned state stays small however large
    // the stack stack or space grew (the space diff itself still
    // scans the stored cells to count and sort the changes).
    static FungeStepState BuildState(FungeContext context)
    {
        var snapshot = context.CaptureState(
            MaxStateInstructionPointers,
            MaxStateStacksPerInstructionPointer,
            MaxStateStackElementsPerStack,
            MaxStateSpaceChanges);
        return new FungeStepState(
            snapshot.LastStep is { } lastStep ? StepInfo(lastStep) : null,
            [.. snapshot.InstructionPointers.Select(static ip => new FungeStepInstructionPointer(
                ip.Id,
                Position(ip.Position),
                Position(ip.Delta),
                Position(ip.Offset),
                ip.StringMode,
                ip.IsStopped,
                [.. ip.Modes],
                [.. ip.StackStack.Select(static stack => stack.ToArray())],
                [.. ip.StackDepths],
                ip.StackCount,
                ip.StackTruncated,
                [.. ip.Semantics]))],
            snapshot.InstructionPointerCount,
            [.. snapshot.SpaceChanges.Select(static change => new FungeStepSpaceChange(
                Position(change.Position), change.Cell, CellChar(change.Cell)))],
            snapshot.SpaceChangeCount,
            [.. snapshot.WaitingForInput.Select(StepInfo)]);
    }

    // Execution context shared by funge_run and funge_step: host gates
    // off, no host arguments or environment for y, fixed resource
    // limits. maxSteps is the funge_run limit; funge_step passes null
    // and stops on the step event count instead, because the limit
    // counts started steps and would fire inside nested k iteration
    // before the requested number of steps completed.
    static FungeContext CreateContext(
        Esolang.Funge.Parser.FungeSpace space, IFingerprint[] fingerprints, long? maxSteps)
        => new(space, new FungeProcessorOptions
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
                "Use funge_step to re-execute a program up to a total step count and inspect the interpreter state " +
                "(instruction pointers, stack stacks, and funge-space changes) at that point for debugging; " +
                "it is stateless, so increase steps to advance and pass the full input each time. " +
                "Execution is bounded by step, time, output, and resource limits; " +
                "host-touching instructions (=, i, o) are disabled.",
            ToolCollection =
            [
                // Explicit registration only; no assembly scanning (Native AOT).
                McpServerTool.Create(
                    (Func<string, string?, string[]?, int?, int?, long?, CancellationToken, Task<FungeRunResult>>)FungeMcpTools.RunAsync,
                    new McpServerToolCreateOptions { SerializerOptions = serializerOptions }),
                McpServerTool.Create(
                    (Func<string, string?, string[]?, long?, bool?, int?, int?, CancellationToken, Task<FungeStepResult>>)FungeMcpTools.StepAsync,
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
