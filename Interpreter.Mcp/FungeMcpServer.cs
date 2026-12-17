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
/// <param name="OutputText">Program output as text: the full output from the start, or only this call's increment when resuming from a state token.</param>
/// <param name="ExitCode">Exit code from <c>q</c> (0 when the program ends via <c>@</c>); null unless completed.</param>
/// <param name="Truncated">Whether output was cut off by the output limit.</param>
/// <param name="Error">Error detail, or <see langword="null"/> on success.</param>
/// <param name="Steps">Cumulative number of completed steps, including steps before a resumed state token (one step is one instruction execution by one instruction pointer, totaled over all instruction pointers; a fingerprint call is one step).</param>
/// <param name="InputConsumed">Cumulative input characters consumed, including input consumed before a resumed state token.</param>
/// <param name="StateToken">Opaque resumable state token, or <see langword="null"/> when the execution cannot be continued.</param>
/// <param name="StateTokenUnavailableReason">Why no state token was issued, or <see langword="null"/> when one was issued or the program completed.</param>
public sealed record FungeRunResult(
    [property: JsonPropertyName("status")]
    [property: Description("Outcome of the run: one of completed, step_limit, timeout, output_limit, invalid_request, or runtime_error. Always check this field: run outcomes are reported in this structured result and do not set the MCP result's isError flag.")]
    string Status,
    [property: JsonPropertyName("outputText")]
    [property: Description("Program output as text: the full output from the start without a state token, or only this call's increment when resuming from one, so concatenate outputs across resumes. Integer output (.) is appended as decimal digits followed by a space; character output (,) as-is.")]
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
    [property: Description("Cumulative number of completed steps, including steps completed before a resumed state token. One step is one instruction execution by one instruction pointer, totaled over all instruction pointers; a fingerprint call counts as one step and k operand executions count in addition to k itself. The maxSteps limit applies to this call only: on step_limit the increment executed by this call equals the effective maxSteps, except when the limit stops the run inside nested k iteration, where enclosing instructions have not completed and the increment is smaller.")]
    long Steps,
    [property: JsonPropertyName("inputConsumed")]
    [property: Description("Cumulative number of input characters consumed up to the stop point, including input consumed before a resumed state token. When continuing from stateToken, pass input starting at this offset: the unconsumed remainder plus any appended input.")]
    long InputConsumed,
    [property: JsonPropertyName("stateToken")]
    [property: Description("Opaque, copyable state token capturing the full execution state at the stop point, or null when the execution cannot be continued (completed, invalid_request, or a stop that cannot be resumed). Pass it back as the state argument of funge_run or funge_step to continue incrementally without re-executing from the start; the token is not human-readable and must be passed unchanged. Issued for step_limit and for a timeout landing on a step boundary.")]
    string? StateToken,
    [property: JsonPropertyName("stateTokenUnavailableReason")]
    [property: Description("Why no stateToken was issued for a stop that might otherwise be resumable (for example stopped inside nested k iteration, stopped mid-instruction by output_limit or a runtime error, or a state too large to encode), or null when a token was issued or the program completed.")]
    string? StateTokenUnavailableReason);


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
/// <param name="OutputText">Output of completed steps: from the start up to the stop point on a re-execution call, or only the increment since the supplied state token on a resume call.</param>
/// <param name="Steps">Cumulative number of steps actually completed, including steps before a supplied state token.</param>
/// <param name="RequestedSteps">Requested cumulative step count, after server-side clamping.</param>
/// <param name="Truncated">Whether output was cut off by the output limit.</param>
/// <param name="InputConsumed">Input characters consumed so far, cumulative across state token resumes.</param>
/// <param name="WaitingForInput">Awaited input when status is <c>waiting_input</c>, otherwise <see langword="null"/>.</param>
/// <param name="ExitCode">Exit code from <c>q</c> (0 when the program ends via <c>@</c>); null unless completed.</param>
/// <param name="State">Interpreter state at the stop point, or <see langword="null"/> when no execution started.</param>
/// <param name="Error">Error detail, or <see langword="null"/> on success.</param>
/// <param name="StateToken">Opaque resumable state token, or <see langword="null"/> when the execution cannot be continued.</param>
/// <param name="StateTokenUnavailableReason">Why no state token was issued, or <see langword="null"/> when one was issued or the program completed.</param>
public sealed record FungeStepResult(
    [property: JsonPropertyName("status")]
    [property: Description("Outcome of the step execution: paused (requested step count reached), waiting_input (input exhausted before the requested step count; append input and call again, or pass inputClosed), completed (program finished before the requested step count), timeout, output_limit, invalid_request, or runtime_error. Always check this field; run outcomes are reported in this structured result and do not set the MCP result's isError flag.")]
    string Status,
    [property: JsonPropertyName("outputText")]
    [property: Description("Program output of completed steps. Without a state token this is the output from the start up to the stop point; with a state token it is only the increment produced since that token, so concatenate outputs across resumes. Integer output (.) is appended as decimal digits followed by a space; character output (,) as-is. Output of a step that did not complete (for example the output that hit output_limit, or output produced before an input wait in the same step) is not included.")]
    string OutputText,
    [property: JsonPropertyName("steps")]
    [property: Description("Cumulative number of steps actually completed, including steps completed before a supplied state token. One step is one instruction execution by one instruction pointer, totaled over all instruction pointers; a fingerprint call counts as one step and k operand executions count in addition to k itself. A step stopped by waiting_input, output_limit, timeout, or runtime_error is not counted.")]
    long Steps,
    [property: JsonPropertyName("requestedSteps")]
    [property: Description("Requested cumulative step count after server-side clamping: the clamped steps total on a re-execution call, or the state token's cumulative steps plus the clamped advanceSteps on a resume call. Also reported for invalid_request; when the state token cannot be decoded, the clamped advanceSteps alone is reported.")]
    long RequestedSteps,
    [property: JsonPropertyName("truncated")]
    [property: Description("Whether output was cut off by the maxOutputBytes limit.")]
    bool Truncated,
    [property: JsonPropertyName("inputConsumed")]
    [property: Description("Cumulative number of input characters consumed up to the stop point, including input consumed before a supplied state token. Input awaited by a waiting_input stop, including an unterminated partial line, is not consumed.")]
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
    string? Error,
    [property: JsonPropertyName("stateToken")]
    [property: Description("Opaque, copyable state token capturing the full execution state at the stop point, or null when the execution cannot be continued (completed, invalid_request, or a stop that cannot be resumed). Pass it back as the state argument of funge_step or funge_run to continue incrementally without re-executing from the start; the token is not human-readable and must be passed unchanged.")]
    string? StateToken,
    [property: JsonPropertyName("stateTokenUnavailableReason")]
    [property: Description("Why no stateToken was issued for a stop that might otherwise be resumable (for example paused inside nested k iteration, stopped mid-instruction by output_limit or a runtime error, or a state too large to encode), or null when a token was issued or the program completed.")]
    string? StateTokenUnavailableReason);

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
    public const int MaxSourceLength = FungeStateTokenCodec.MaxSourceLength;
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
        "Integer output (.) is appended as decimal digits followed by a space; character output (,) as-is. " +
        "Character I/O is BMP-only: characters outside the Basic Multilingual Plane do not round-trip. " +
        "The host-touching core instructions are disabled in this execution mode: = (system execution) and i/o (file access) fail with runtime_error, " +
        "and y exposes no command-line arguments or environment variables; a state token carrying enabled host-access gates is rejected, " +
        "so gates cannot be smuggled in through a token. " +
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
                    effectiveIncludeStateSource, cancellationToken),
                CancellationToken.None).ConfigureAwait(false);
        }
        if (!TryCreateFingerprints(fingerprints, out var fingerprintInstances, out var fingerprintNames, out var fingerprintError))
            return Invalid(fingerprintError);

        // The processor loop never yields for non-I/O instructions, so run it on a
        // worker thread to keep the MCP transport responsive to cancellation.
        return await Task.Run(
            () => RunCore(source!, input ?? string.Empty, fingerprintInstances, effectiveTimeoutMs,
                effectiveMaxOutputBytes, effectiveMaxSteps, cancellationToken,
                timeoutToken: null, fingerprintNames: fingerprintNames,
                includeStateSource: effectiveIncludeStateSource, resume: null),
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
        "If the program needs more input than supplied, status is waiting_input unless inputClosed is true, " +
        "in which case reads past the end reflect as in funge_run; an integer or line input whose line is not yet " +
        "newline-terminated also waits unless inputClosed declares it the final line. " +
        "Character I/O is BMP-only: characters outside the Basic Multilingual Plane do not round-trip. " +
        "The host-touching core instructions are disabled as in funge_run: = (system execution) and i/o (file access) fail with runtime_error, " +
        "and y exposes no command-line arguments or environment variables. " +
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
                () => StepCore(source, input ?? string.Empty, fingerprintInstances, clampedSteps,
                    inputClosed ?? false, effectiveTimeoutMs, effectiveMaxOutputBytes, cancellationToken,
                    timeoutToken: null, fingerprintNames: fingerprintNames,
                    includeStateSource: effectiveIncludeStateSource, resume: null),
                CancellationToken.None).ConfigureAwait(false);
        }

        return await Task.Run(
            () => StepWithStateCore(state, source, input ?? string.Empty, fingerprints,
                clampedAdvance, inputClosed, effectiveTimeoutMs,
                effectiveMaxOutputBytes, effectiveIncludeStateSource, cancellationToken),
            CancellationToken.None).ConfigureAwait(false);
    }

    // A state token resolved against the supplied source, fingerprints,
    // and input: the decoded data plus everything execution needs, or
    // the rejection (Data is still set when decoding succeeded, so
    // callers can report cumulative counters; TimedOut marks a decode
    // that exceeded the timeout budget).
    sealed record ResolvedStateToken(
        FungeStateTokenData? Data,
        string? Source,
        IFingerprint[]? Fingerprints,
        string[]? FingerprintNames,
        bool EffectiveInputClosed,
        string? Error,
        bool TimedOut);

    // Decodes a state token inside the timeout budget (base58
    // conversion of a large crafted token is quadratic-time) and
    // resolves the source and fingerprints against it, shared by
    // funge_run and funge_step resume: embedded source must match a
    // supplied one, hash-only tokens require the source, fingerprints
    // are restored from the token and re-checked against the
    // allowlist (a supplied set must match), enabled host-access
    // gates are rejected (the token is unsigned, so applying stored
    // gates would let a crafted token enable system execution or
    // file access; MCP applies the stored gates by requiring them
    // disabled, as it issues them), and a stored inputClosed
    // declaration accepts no appended input and cannot be reopened.
    // On success the caller owns the fingerprint instances.
    static ResolvedStateToken ResolveStateToken(
        string state,
        string? source,
        string input,
        string[]? fingerprints,
        bool? inputClosed,
        CancellationToken timeoutToken,
        CancellationToken cancellationToken)
    {
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, timeoutToken);
        FungeStateTokenData data;
        bool tokenIncludesSource;
        try
        {
            (data, tokenIncludesSource) =
                FungeStateTokenCodec.Decode(state, linkedSource.Token);
        }
        catch (FungeStateTokenException ex)
        {
            return new ResolvedStateToken(null, null, null, null, false, ex.Message, false);
        }
        catch (OperationCanceledException) when (
            timeoutToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return new ResolvedStateToken(null, null, null, null, false, null, true);
        }

        ResolvedStateToken Reject(string error)
            => new(data, null, null, null, false, error, false);

        if (data.Gates.AnyEnabled)
            return Reject(
                "state token enables host-access gates (system execution or file access) " +
                "that MCP does not allow.");
        if (data.InputClosed && input.Length > 0)
            return Reject(
                "input was declared closed in the state token; appended input is not accepted.");
        if (data.InputClosed && inputClosed == false)
            return Reject(
                "input was declared closed in the state token and cannot be reopened.");
        var effectiveInputClosed = data.InputClosed || (inputClosed ?? false);
        string resolvedSource;
        if (tokenIncludesSource)
        {
            resolvedSource = data.Source!;
            if (ValidateSource(resolvedSource) is { } sourceError)
                return Reject($"state token source is invalid: {sourceError}");
            if (source is not null && source != resolvedSource)
                return Reject(
                    "source does not match the source embedded in the state token.");
        }
        else
        {
            if (source is null)
                return Reject(
                    "source is required: this state token embeds only a source hash " +
                    "(it was issued with includeStateSource false).");
            if (!FungeStateTokenCodec.SourceHash(source).SequenceEqual(data.SourceHash!))
                return Reject(
                    "source does not match the source hash embedded in the state token.");
            resolvedSource = source;
        }

        if (!TryCreateFingerprints([.. data.Fingerprints], out var fingerprintInstances,
                out var fingerprintNames, out var fingerprintError))
            return Reject(
                $"state token fingerprints are not allowed: {fingerprintError}");
        if (fingerprints is not null)
        {
            if (!TryNormalizeFingerprintNames(fingerprints, out var suppliedNames, out var suppliedError))
            {
                DisposeFingerprints(fingerprintInstances);
                return Reject(suppliedError);
            }
            if (!suppliedNames.OrderBy(static name => name, StringComparer.Ordinal)
                    .SequenceEqual(fingerprintNames.OrderBy(static name => name, StringComparer.Ordinal)))
            {
                DisposeFingerprints(fingerprintInstances);
                return Reject(
                    "fingerprints do not match the fingerprints embedded in the state token; " +
                    "omit fingerprints to use the token's set.");
            }
        }

        return new ResolvedStateToken(
            data, resolvedSource, fingerprintInstances, fingerprintNames,
            effectiveInputClosed, null, false);
    }

    // funge_step resume mode: resolve the token, then execute the
    // increment through StepCore.
    static async Task<FungeStepResult> StepWithStateCore(
        string state,
        string? source,
        string input,
        string[]? fingerprints,
        long advanceSteps,
        bool? inputClosed,
        int timeoutMs,
        int maxOutputBytes,
        bool includeStateSource,
        CancellationToken cancellationToken)
    {
        using var timeoutSource = new CancellationTokenSource(timeoutMs);
        var resolved = ResolveStateToken(state, source, input, fingerprints,
            inputClosed, timeoutSource.Token, cancellationToken);
        if (resolved.TimedOut)
        {
            return new FungeStepResult(
                "timeout", string.Empty, 0, advanceSteps, false, 0, null, null, null,
                $"Execution timed out after {timeoutMs} ms.", null,
                "No resumable state was captured before the timeout.");
        }
        if (resolved.Error is { } error)
        {
            return new FungeStepResult(
                "invalid_request", string.Empty,
                resolved.Data?.Steps ?? 0,
                resolved.Data is { } data ? data.Steps + advanceSteps : advanceSteps,
                false, resolved.Data?.InputConsumed ?? 0,
                null, null, null, error, null, null);
        }

        return await StepCore(resolved.Source!, input, resolved.Fingerprints!,
            resolved.Data!.Steps + advanceSteps,
            resolved.EffectiveInputClosed, timeoutMs, maxOutputBytes, cancellationToken,
            timeoutSource.Token, resolved.FingerprintNames, includeStateSource, resolved.Data)
            .ConfigureAwait(false);
    }

    // funge_run resume mode: resolve the token, then run from it for
    // up to maxSteps more steps through RunCore. Input supplied to
    // funge_run is always declared complete for the call; the
    // issued token stores inputClosed once the supplied input was
    // fully consumed (see IssueToken in RunCore).
    static async Task<FungeRunResult> RunWithStateCore(
        string state,
        string? source,
        string input,
        string[]? fingerprints,
        int timeoutMs,
        int maxOutputBytes,
        long maxSteps,
        bool includeStateSource,
        CancellationToken cancellationToken)
    {
        using var timeoutSource = new CancellationTokenSource(timeoutMs);
        var resolved = ResolveStateToken(state, source, input, fingerprints,
            inputClosed: null, timeoutSource.Token, cancellationToken);
        if (resolved.TimedOut)
        {
            return new FungeRunResult(
                "timeout", string.Empty, null, false,
                $"Execution timed out after {timeoutMs} ms.", 0, 0, null,
                "No resumable state was captured before the timeout.");
        }
        if (resolved.Error is { } error)
        {
            return new FungeRunResult(
                "invalid_request", string.Empty, null, false, error,
                resolved.Data?.Steps ?? 0, resolved.Data?.InputConsumed ?? 0,
                null, null);
        }

        return await RunCore(resolved.Source!, input, resolved.Fingerprints!,
            timeoutMs, maxOutputBytes, maxSteps, cancellationToken,
            timeoutSource.Token, resolved.FingerprintNames,
            includeStateSource, resolved.Data)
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
        => new("invalid_request", string.Empty, null, false, error, 0, 0, null, null);

    static FungeStepResult InvalidStep(string error, long requestedSteps)
        => new("invalid_request", string.Empty, 0, requestedSteps, false, 0,
            null, null, null, error, null, null);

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

    // Returns null for names outside the allowed set; the caller reports
    // them as unknown. Keep in sync with AllowedFingerprintNames.
    internal static IFingerprint? CreateFingerprint(string name) => name switch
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

    // Captures and encodes the resumable state at the current stop,
    // shared by funge_run and funge_step. Must be called before the
    // run enumerator is disposed (or, for step_limit/timeout stops,
    // while the processor's boundary snapshot is still available),
    // and before the fingerprint instances are disposed. The issued
    // token always carries the host-access gates disabled, as MCP
    // requires on resume.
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
        if (!processor.TryCaptureExecutionState(out var captured, out var reason))
            return (null, reason);
        var data = new FungeStateTokenData(
            includeStateSource ? source : null,
            includeStateSource ? null : FungeStateTokenCodec.SourceHash(source),
            fingerprintNames ?? [],
            captured!.Steps,
            inputConsumed,
            inputClosed,
            FungeStateTokenGates.None,
            captured);
        string? encoded;
        // Encoding gets its own budget linked only to the caller:
        // on the timeout paths the execution token is already
        // cancelled, and issuance must still complete.
        using var encodeSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken);
        encodeSource.CancelAfter(encodeTimeout ?? TimeSpan.FromSeconds(5));
        try
        {
            encoded = FungeStateTokenCodec.Encode(data, includeStateSource, encodeSource.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, "The execution timed out while issuing a state token.");
        }
        return encoded is not null
            ? (encoded, null)
            : (null, "The execution state is too large to encode as a state token.");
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
        => await RunCore(source, input, fingerprints, timeoutMs, maxOutputBytes,
            maxSteps, cancellationToken, timeoutToken,
            fingerprintNames: null, includeStateSource: true, resume: null)
            .ConfigureAwait(false);

    // Runs from the start (resume null) or from a decoded state token
    // for up to maxSteps more steps in this call. Output and input
    // are this call's increment on a resume; steps and inputConsumed
    // in the result are cumulative. Input is always declared
    // complete (reads past the end reflect), so an issued token
    // stores inputClosed. The timeout token is a parameter so tests
    // can pre-cancel it; when null, a timeout budget is started here
    // (before parsing, so parse time counts against timeoutMs).
    internal static async Task<FungeRunResult> RunCore(
        string source,
        string input,
        IFingerprint[] fingerprints,
        int timeoutMs,
        int maxOutputBytes,
        long maxSteps,
        CancellationToken cancellationToken,
        CancellationToken? timeoutToken,
        string[]? fingerprintNames,
        bool includeStateSource,
        FungeStateTokenData? resume)
    {
        using var timeoutSource = timeoutToken is null
            ? new CancellationTokenSource(timeoutMs)
            : null;
        var effectiveTimeoutToken = timeoutToken ?? timeoutSource!.Token;
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, effectiveTimeoutToken);
        var token = linkedSource.Token;

        var output = new StringBuilder();
        var outputBytes = 0;
        var truncated = false;
        int? exitCode = null;
        string status;
        string? error = null;
        string? stateToken = null;
        string? stateTokenUnavailableReason = null;

        var initialSteps = resume?.Steps ?? 0;
        var inputIndex = 0;
        FungeContext? context = null;
        FungeProcessor? processor = null;
        var restoreCompleted = resume is null;
        var executionStarted = false;
        try
        {
            // Fresh space per call: p rewrites stay inside this
            // execution, or form the starting space a restored state
            // diffs against. The step limit is cumulative in the
            // context, so offset it by the resumed step count to
            // bound this call to maxSteps more steps.
            var space = FungeParser.Parse(source, token);
            context = CreateContext(space, fingerprints, initialSteps + maxSteps);
            processor = new FungeProcessor(context);
            if (resume is not null)
            {
                try
                {
                    processor.RestoreExecutionState(resume.ExecutionState, token);
                    restoreCompleted = true;
                }
                catch (Exception ex) when (ex is ArgumentException
                    or FungeResourceLimitException)
                {
                    // A crafted token whose state is malformed or over
                    // the resource limits (the allowlist and gates are
                    // re-applied here, so FILE and friends cannot be
                    // smuggled in through semantics).
                    return Result("invalid_request", output, null, truncated,
                        $"state token cannot be restored: {ex.Message}",
                        initialSteps, CumulativeInputConsumed(), null, null);
                }
            }
            executionStarted = true;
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
                        // Mid-instruction stop: capture declines with
                        // the reason, as in funge_step.
                        (stateToken, stateTokenUnavailableReason) = IssueToken();
                        return Result("output_limit", output, null, truncated,
                            $"Output limit of {maxOutputBytes} bytes reached.",
                            context.Steps, CumulativeInputConsumed(),
                            stateToken, stateTokenUnavailableReason);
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
            // distinguish timeout by our own cancellation state. The
            // cancelled-boundary snapshot the processor took lets a
            // timeout between steps still issue a token.
            if (effectiveTimeoutToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                status = "timeout";
                exitCode = null;
                error = $"Execution timed out after {timeoutMs} ms.";
                (stateToken, stateTokenUnavailableReason) = IssueToken();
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
        catch (OperationCanceledException) when (effectiveTimeoutToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            status = "timeout";
            exitCode = null;
            error = $"Execution timed out after {timeoutMs} ms.";
            if (processor is not null && restoreCompleted)
                (stateToken, stateTokenUnavailableReason) = IssueToken();
            if (stateToken is null)
                stateTokenUnavailableReason ??=
                    "No resumable state was captured before the timeout.";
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
            // The processor snapshot the boundary state before the
            // exception unwound (declining inside nested k), so the
            // run can continue from here in funge_run or funge_step.
            (stateToken, stateTokenUnavailableReason) = IssueToken();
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
            if (executionStarted)
                stateTokenUnavailableReason =
                    "The execution failed mid-instruction, so no resumable state is available.";
        }
        finally
        {
            DisposeFingerprints(fingerprints);
        }
        return Result(status, output, exitCode, truncated, error,
            executionStarted ? context!.Steps : initialSteps,
            CumulativeInputConsumed(), stateToken, stateTokenUnavailableReason);

        long CumulativeInputConsumed()
            => (resume?.InputConsumed ?? 0) + inputIndex;

        // The input-closed declaration is stored only once the
        // supplied input was fully consumed: the token carries only
        // inputConsumed, not the unconsumed tail, so while a tail
        // remains the token stays open and the tail can be
        // re-supplied on resume (declaring it complete again there).
        (string? Token, string? UnavailableReason) IssueToken()
            => IssueStateToken(processor!, source, fingerprintNames,
                includeStateSource, CumulativeInputConsumed(),
                inputClosed: inputIndex == input.Length, cancellationToken);

        static FungeRunResult Result(
            string status, StringBuilder output, int? exitCode, bool truncated,
            string? error, long steps, long inputConsumed,
            string? stateToken, string? stateTokenUnavailableReason)
            => new(status, output.ToString(), exitCode, truncated, error, steps,
                inputConsumed, stateToken, stateTokenUnavailableReason);
    }

    // Executes up to the cumulative requestedSteps, either from the
    // start (resume null) or from a decoded state token. The timeout
    // token is a parameter so tests can pre-cancel it and
    // deterministically exercise the timeout paths, as with RunCore;
    // when null, a timeout budget is started here (before parsing).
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
    {
        using var timeoutSource = timeoutToken is null
            ? new CancellationTokenSource(timeoutMs)
            : null;
        var effectiveTimeoutToken = timeoutToken ?? timeoutSource!.Token;
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, effectiveTimeoutToken);
        var token = linkedSource.Token;

        // Output is committed only when its step completes: output of a
        // step stopped by waiting_input, output_limit, or timeout is
        // not reported, matching the completed-step count. A single
        // step can produce several output events (for example .
        // yields the integer and then the trailing space), so they are
        // buffered until the step event. On a resume call the output
        // and input are the increments since the token, while steps
        // and inputConsumed stay cumulative.
        var output = new StringBuilder();
        var outputBytes = 0;
        var pendingOutput = new StringBuilder();
        var pendingOutputBytes = 0;
        var truncated = false;
        int? exitCode = null;
        var initialSteps = resume?.Steps ?? 0;
        var completedSteps = initialSteps;
        var inputIndex = 0;
        // Input consumption is committed only when its step completes,
        // like output: input read by a step stopped by waiting_input,
        // output_limit, timeout, or runtime_error is not reported.
        var committedInputIndex = 0;
        string status;
        string? error = null;
        string? stateToken = null;
        string? stateTokenUnavailableReason = null;

        FungeContext? context = null;
        FungeProcessor? processor = null;
        var restoreCompleted = resume is null;
        var executionStarted = false;
        try
        {
            // Fresh space per call: re-execution from the start, or the
            // starting space a restored state diffs against.
            var space = FungeParser.Parse(source, token);
            context = CreateContext(space, fingerprints, maxSteps: null);
            processor = new FungeProcessor(context);
            if (resume is not null)
            {
                try
                {
                    processor.RestoreExecutionState(resume.ExecutionState, token);
                    restoreCompleted = true;
                }
                catch (Exception ex) when (ex is ArgumentException
                    or FungeResourceLimitException)
                {
                    // A crafted token whose state is malformed or over
                    // the resource limits (the allowlist and gates are
                    // re-applied here, so FILE and friends cannot be
                    // smuggled in through semantics).
                    return Result("invalid_request", output, initialSteps, requestedSteps,
                        truncated, resume.InputConsumed, null, null, null,
                        $"state token cannot be restored: {ex.Message}", null, null);
                }
            }
            if (requestedSteps == initialSteps)
            {
                // Observing the initial (or token) state; the program
                // is not executed even if it would terminate
                // immediately.
                (stateToken, stateTokenUnavailableReason) = IssueStateToken();
                return Result("paused", output, completedSteps, requestedSteps, truncated,
                    CumulativeInputConsumed(), null, null,
                    resume is null
                        ? BuildState(context)
                        : BuildState(resume.ExecutionState),
                    null, stateToken, stateTokenUnavailableReason);
            }

            executionStarted = true;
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
                        (stateToken, stateTokenUnavailableReason) = IssueStateToken();
                        return Result("paused", output, completedSteps, requestedSteps,
                            truncated, CumulativeInputConsumed(), null, null,
                            BuildState(context), null,
                            stateToken, stateTokenUnavailableReason);
                    }
                    // Checked here too, not only before I/O events: a
                    // timeout that fired during a non-I/O step must
                    // stop at this boundary instead of resuming the
                    // processor for the post-step advance. Returning
                    // directly (instead of throwing) captures the
                    // resumable state before the enumerator is disposed.
                    if (effectiveTimeoutToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                        return TimeoutResult();
                    cancellationToken.ThrowIfCancellationRequested();
                    continue;
                }

                // Timeout / caller cancellation is checked at every
                // event boundary (after a step event has been counted,
                // before an I/O event is acted on). An I/O step stopped
                // this way contributes neither input consumption nor
                // output. Capture declines mid-instruction, except
                // at an input event, where the pre-instruction
                // snapshot resumes cleanly.
                if (effectiveTimeoutToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested) return TimeoutResult();
                cancellationToken.ThrowIfCancellationRequested();

                switch (ioEvent)
                {
                    case IOEvent.InputCharEvent inputChar:
                        if (inputIndex < input.Length)
                            inputChar.Write(input[inputIndex++]);
                        else if (!inputClosed)
                        {
                            // Stop with the input step unexecuted; the
                            // instruction does not reflect.
                            (stateToken, stateTokenUnavailableReason) = IssueStateToken();
                            return Result("waiting_input", output, completedSteps, requestedSteps,
                                truncated, CumulativeInputConsumed(), Waiting(context, "char"), null,
                                BuildState(context), null,
                                stateToken, stateTokenUnavailableReason);
                        }
                        // inputClosed: write nothing (EOF reflects).
                        break;
                    case IOEvent.InputIntEvent inputInt:
                        if (inputIndex >= input.Length)
                        {
                            if (!inputClosed)
                            {
                                (stateToken, stateTokenUnavailableReason) = IssueStateToken();
                                return Result("waiting_input", output, completedSteps, requestedSteps,
                                    truncated, CumulativeInputConsumed(), Waiting(context, "int"), null,
                                    BuildState(context), null,
                                    stateToken, stateTokenUnavailableReason);
                            }
                            // inputClosed: write nothing (EOF reflects).
                        }
                        else if (input.IndexOf('\n', inputIndex) < 0 && !inputClosed)
                        {
                            // The final line is not newline-terminated
                            // yet, so it is not consumed: appending the
                            // rest of the line and resuming reads it
                            // whole.
                            (stateToken, stateTokenUnavailableReason) = IssueStateToken();
                            return Result("waiting_input", output, completedSteps, requestedSteps,
                                truncated, CumulativeInputConsumed(), Waiting(context, "int"), null,
                                BuildState(context), null,
                                stateToken, stateTokenUnavailableReason);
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
                                (stateToken, stateTokenUnavailableReason) = IssueStateToken();
                                return Result("waiting_input", output, completedSteps, requestedSteps,
                                    truncated, CumulativeInputConsumed(), Waiting(context, "line"), null,
                                    BuildState(context), null,
                                    stateToken, stateTokenUnavailableReason);
                            }
                            // inputClosed: write nothing (EOF reflects).
                        }
                        else if (input.IndexOf('\n', inputIndex) < 0 && !inputClosed)
                        {
                            (stateToken, stateTokenUnavailableReason) = IssueStateToken();
                            return Result("waiting_input", output, completedSteps, requestedSteps,
                                truncated, CumulativeInputConsumed(), Waiting(context, "line"), null,
                                BuildState(context), null,
                                stateToken, stateTokenUnavailableReason);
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
                            (stateToken, stateTokenUnavailableReason) = IssueStateToken();
                            return Result("output_limit", output, completedSteps, requestedSteps,
                                truncated, CumulativeInputConsumed(), null, null, BuildState(context),
                                $"Output limit of {maxOutputBytes} bytes reached.",
                                stateToken, stateTokenUnavailableReason);
                        }
                        break;
                    case IOEvent.EndEvent end:
                        exitCode = end.ExitCode;
                        break;
                }
            }

            // The processor yields a normal End event even when
            // cancelled between steps; capture the boundary state it
            // snapshot before reporting the timeout. Cancellation
            // that struck after the program ended but before this
            // point is reported the same way, without a token.
            if (effectiveTimeoutToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested) return TimeoutResult();
            cancellationToken.ThrowIfCancellationRequested();
            status = "completed";
        }
        catch (OperationCanceledException) when (effectiveTimeoutToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            status = "timeout";
            exitCode = null;
            error = $"Execution timed out after {timeoutMs} ms.";
            if (processor is not null && restoreCompleted)
                (stateToken, stateTokenUnavailableReason) = IssueStateToken();
            if (stateToken is null)
                stateTokenUnavailableReason ??=
                    "No resumable state was captured before the timeout.";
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
            stateTokenUnavailableReason =
                "The execution failed mid-instruction, so no resumable state is available.";
        }
        finally
        {
            DisposeFingerprints(fingerprints);
        }
        return Result(status, output,
            executionStarted ? context!.Steps : completedSteps, requestedSteps,
            truncated, CumulativeInputConsumed(), null, exitCode,
            executionStarted ? BuildState(context!) : null, error,
            stateToken, stateTokenUnavailableReason);

        long CumulativeInputConsumed()
            => (resume?.InputConsumed ?? 0) + committedInputIndex;

        // Captures and encodes the resumable state at the current stop.
        // Must be called before the run enumerator is disposed, while
        // the processor is still stopped at the boundary.
        (string? Token, string? UnavailableReason) IssueStateToken()
            => FungeMcpTools.IssueStateToken(processor!, source, fingerprintNames,
                includeStateSource, CumulativeInputConsumed(),
                // Stored only once the supplied input was fully
                // consumed, as in RunCore: an unconsumed tail is not
                // in the token and must be re-suppliable on resume.
                inputClosed && committedInputIndex == input.Length,
                cancellationToken);

        FungeStepResult TimeoutResult()
        {
            (stateToken, stateTokenUnavailableReason) = IssueStateToken();
            return Result("timeout", output, completedSteps, requestedSteps,
                truncated, CumulativeInputConsumed(), null, null,
                BuildState(context!),
                $"Execution timed out after {timeoutMs} ms.",
                stateToken, stateTokenUnavailableReason);
        }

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
            string? error,
            string? stateToken,
            string? stateTokenUnavailableReason)
            => new(status, output.ToString(), steps, requestedSteps, truncated,
                inputConsumed, waitingForInput, exitCode, state, error,
                stateToken, stateTokenUnavailableReason);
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

    // Bounded display state for a token observed without executing
    // (advanceSteps 0): instruction pointers sit at the next cell they
    // will execute, and there is no last step. Truncation matches
    // BuildState(FungeContext).
    static FungeStepState BuildState(FungeExecutionState executionState)
    {
        var instructionPointers = executionState.InstructionPointers
            .Take(MaxStateInstructionPointers)
            .Select(static ip =>
            {
                var shownStacks = ip.StackStack
                    .Skip(Math.Max(0, ip.StackStack.Count - MaxStateStacksPerInstructionPointer))
                    .ToArray();
                var modes = new List<string>();
                if (ip.HoverMode)
                    modes.Add("hover");
                if (ip.InvertMode)
                    modes.Add("invert");
                if (ip.QueueMode)
                    modes.Add("queue");
                if (ip.SwitchMode)
                    modes.Add("switch");
                return new FungeStepInstructionPointer(
                    ip.Id,
                    Position(ip.Position),
                    Position(ip.Delta),
                    Position(ip.Offset),
                    ip.StringMode,
                    IsStopped: false,
                    [.. modes],
                    [.. shownStacks.Select(static stack => stack
                        .Skip(Math.Max(0, stack.Count - MaxStateStackElementsPerStack))
                        .ToArray())],
                    [.. shownStacks.Select(static stack => stack.Count)],
                    ip.StackStack.Count,
                    shownStacks.Length < ip.StackStack.Count
                        || shownStacks.Any(static stack =>
                            stack.Count > MaxStateStackElementsPerStack),
                    [.. ip.Semantics.Select(static semantics => semantics.Letter.ToString()).OrderBy(static letter => letter, StringComparer.Ordinal)]);
            })
            .ToArray();
        return new FungeStepState(
            LastStep: null,
            instructionPointers,
            executionState.InstructionPointers.Count,
            [.. executionState.SpaceChanges
                .Take(MaxStateSpaceChanges)
                .Select(static change => new FungeStepSpaceChange(
                    Position(change.Position), change.Cell, CellChar(change.Cell)))],
            executionState.SpaceChanges.Count,
            WaitingForInput: []);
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
            // Snapshot before may-wait instructions so waiting_input
            // stops can issue a resumable state token.
            EnableExecutionStateCapture = true,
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
                "Execution is bounded by step, time, output, and resource limits; " +
                "host-touching instructions (=, i, o) are disabled.",
            ToolCollection =
            [
                // Explicit registration only; no assembly scanning (Native AOT).
                McpServerTool.Create(
                    (Func<string?, string?, string[]?, int?, int?, long?, string?, bool?, CancellationToken, Task<FungeRunResult>>)FungeMcpTools.RunAsync,
                    new McpServerToolCreateOptions { SerializerOptions = serializerOptions }),
                McpServerTool.Create(
                    (Func<string?, string?, string[]?, long?, bool?, int?, int?, string?, long?, bool?, CancellationToken, Task<FungeStepResult>>)FungeMcpTools.StepAsync,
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
