using Esolang.Funge.Processor;
using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Esolang.Funge.Interpreter.Step;

// Result records shared by the dotnet-funge CLI (step subcommand and
// --json output) and the dotnet-funge-mcp tools, so both hosts report
// the same shape and semantics. The JSON property names and
// descriptions are the MCP tool surface; the CLI --json output uses
// the identical serialization.

/// <summary>
/// Structured result of a single <c>funge_run</c> MCP tool call.
/// </summary>
/// <param name="Status">
/// One of <c>completed</c>, <c>step_limit</c>, <c>waiting_input</c>
/// (CLI only; MCP input is always declared complete), <c>timeout</c>,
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
/// <param name="WaitingForInput">Awaited input when status is <c>waiting_input</c> (CLI only), otherwise <see langword="null"/>.</param>
/// <param name="FingerprintState">Captured fingerprint-internal state by handprint name; fingerprints with no state are omitted.</param>
/// <param name="FingerprintStateUnavailable">Fingerprints whose state could not be captured, with the reason.</param>
public sealed record FungeRunResult(
    [property: JsonPropertyName("status")]
    [property: Description("Outcome of the run: one of completed, step_limit, waiting_input (CLI only; MCP input is always declared complete, so funge_run never reports it), timeout, output_limit, invalid_request, or runtime_error. Always check this field: run outcomes are reported in this structured result and do not set the MCP result's isError flag.")]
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
    string? StateTokenUnavailableReason,
    [property: JsonPropertyName("waitingForInput")]
    [property: Description("What input is awaited when status is waiting_input (CLI only; always null from funge_run, whose input is declared complete); otherwise null.")]
    FungeStepWaitingForInput? WaitingForInput,
    [property: JsonPropertyName("fingerprintState")]
    [property: Description("Fingerprint-internal state captured at the stop point, as a dictionary keyed by handprint name (for example HRTI) with fingerprint-defined string values. Fingerprints with no state (stateless, or state currently empty) are omitted, so a missing key means no state. Values produced by fingerprints without a dedicated string form use the host generic encoding v1:<key>=<value>,<value>;<key>=... of their integer state entries; pass the dictionary back as the fingerprintState argument (with the same fingerprints enabled) to restore it, or edit values to inject state. Captured from the live fingerprint instances at the stop point; at a paused, step_limit, or waiting_input boundary it matches the state inside stateToken.")]
    Dictionary<string, string> FingerprintState,
    [property: JsonPropertyName("fingerprintStateUnavailable")]
    [property: Description("Fingerprints whose internal state could not be captured into fingerprintState, each with the handprint name and the reason (for example FILE or SOCK holding open handles or sockets, which are never serialized). Empty when every enabled fingerprint's state was captured or empty. This is distinct from a missing fingerprintState key, which means the fingerprint has no state.")]
    FungeFingerprintStateUnavailable[] FingerprintStateUnavailable)
{
    /// <summary>
    /// Warnings about the execution, in the same code/message shape
    /// as the <c>funge_state</c> warnings: one entry per host-access
    /// gate whose disabled instruction (<c>=</c>/<c>i</c>/<c>o</c>)
    /// was executed and reflected instead of touching the host.
    /// Empty when no disabled instruction was hit.
    /// </summary>
    [JsonPropertyName("warnings")]
    [Description("Warnings about the execution: one entry per host-access gate whose disabled instruction (= system execution, i file input, o file output) was executed and reflected instead of touching the host, with a stable code (SystemExecutionDisabled, FileInputDisabled, or FileOutputDisabled) and a message naming the dotnet-funge CLI flag that enables the gate. Empty when no disabled instruction was hit. A program can also detect the gates itself through the y flags.")]
    public FungeStateWarning[] Warnings { get; init; } = [];
}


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
/// <param name="FingerprintState">Captured fingerprint-internal state by handprint name; fingerprints with no state are omitted.</param>
/// <param name="FingerprintStateUnavailable">Fingerprints whose state could not be captured, with the reason.</param>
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
    string? StateTokenUnavailableReason,
    [property: JsonPropertyName("fingerprintState")]
    [property: Description("Fingerprint-internal state captured at the stop point, as a dictionary keyed by handprint name (for example HRTI) with fingerprint-defined string values. Fingerprints with no state (stateless, or state currently empty) are omitted, so a missing key means no state. Values produced by fingerprints without a dedicated string form use the host generic encoding v1:<key>=<value>,<value>;<key>=... of their integer state entries; pass the dictionary back as the fingerprintState argument (with the same fingerprints enabled) to restore it, or edit values to inject state. Captured from the live fingerprint instances at the stop point; at a paused, step_limit, or waiting_input boundary it matches the state inside stateToken.")]
    Dictionary<string, string> FingerprintState,
    [property: JsonPropertyName("fingerprintStateUnavailable")]
    [property: Description("Fingerprints whose internal state could not be captured into fingerprintState, each with the handprint name and the reason (for example FILE or SOCK holding open handles or sockets, which are never serialized). Empty when every enabled fingerprint's state was captured or empty. This is distinct from a missing fingerprintState key, which means the fingerprint has no state.")]
    FungeFingerprintStateUnavailable[] FingerprintStateUnavailable)
{
    /// <summary>
    /// Warnings about the execution, in the same code/message shape
    /// as the <c>funge_state</c> warnings: one entry per host-access
    /// gate whose disabled instruction (<c>=</c>/<c>i</c>/<c>o</c>)
    /// was executed and reflected instead of touching the host.
    /// Empty when no disabled instruction was hit.
    /// </summary>
    [JsonPropertyName("warnings")]
    [Description("Warnings about the execution: one entry per host-access gate whose disabled instruction (= system execution, i file input, o file output) was executed and reflected instead of touching the host, with a stable code (SystemExecutionDisabled, FileInputDisabled, or FileOutputDisabled) and a message naming the dotnet-funge CLI flag that enables the gate. Empty when no disabled instruction was hit. A program can also detect the gates itself through the y flags.")]
    public FungeStateWarning[] Warnings { get; init; } = [];
}


/// <summary>
/// One fingerprint whose internal state could not be captured into a
/// result's <c>fingerprintState</c> dictionary, with the reason. This
/// is distinct from a missing dictionary key, which means the
/// fingerprint has no state.
/// </summary>
/// <param name="Handprint">Handprint name of the fingerprint, for example <c>FILE</c>.</param>
/// <param name="Reason">Why the state was not captured.</param>
public sealed record FungeFingerprintStateUnavailable(
    [property: JsonPropertyName("handprint")]
    [property: Description("Handprint name of the fingerprint whose state could not be captured, for example FILE.")]
    string Handprint,
    [property: JsonPropertyName("reason")]
    [property: Description("Why the fingerprint state was not captured (for example it holds open file handles or sockets, which are never serialized).")]
    string Reason);


/// <summary>
/// One warning carried by a result's <c>warnings</c> field, outside
/// the result payload itself: a stable code plus a message. Used by
/// <c>funge_state</c> (for example FingerprintStateNotRestorable)
/// and by <c>funge_run</c>/<c>funge_step</c> for disabled
/// host-access instructions that reflected (SystemExecutionDisabled,
/// FileInputDisabled, FileOutputDisabled).
/// </summary>
/// <param name="Code">Machine-readable warning code, for example FingerprintStateNotRestorable.</param>
/// <param name="Message">Human-readable detail.</param>
public sealed record FungeStateWarning(
    [property: JsonPropertyName("code")]
    [property: Description("Machine-readable warning code, for example FingerprintStateNotRestorable or SystemExecutionDisabled.")]
    string Code,
    [property: JsonPropertyName("message")]
    [property: Description("Human-readable warning detail.")]
    string Message);

/// <summary>
/// Structured result of a single <c>funge_state</c> MCP tool call:
/// the JSON view of a state token. The envelope uses the short-key
/// state JSON shape (see <see cref="FungeStateJsonEnvelope"/>); the
/// CLI <c>state</c> subcommand prints the same envelope as compact
/// JSON text. Warnings (for example that fingerprint-internal
/// state is shown but not restorable) ride in their own field,
/// never inside the envelope.
/// </summary>
/// <param name="Status">One of <c>completed</c> or <c>invalid_request</c>.</param>
/// <param name="Error">Error detail, or <see langword="null"/> on success.</param>
/// <param name="State">The decoded state envelope, or <see langword="null"/> when the token was rejected.</param>
/// <param name="Warnings">Warnings about the decoded state; empty when there is nothing to warn about.</param>
public sealed record FungeStateResult(
    [property: JsonPropertyName("status")]
    [property: Description("Outcome: completed when the token decoded, invalid_request when it was rejected (malformed, another language or format version, or past a size limit). Always check this field.")]
    string Status,
    [property: JsonPropertyName("error")]
    [property: Description("Error detail, or null when status is completed.")]
    string? Error,
    [property: JsonPropertyName("state")]
    [property: Description("The decoded state envelope with short keys (v format version, lg language tag 3 for Funge, sr embedded source or sh source hash hex, fp enabled fingerprint names, gt host-access gates, st steps, ic inputConsumed, cl inputClosed, x Funge execution state); null/false/0 values are omitted, so a missing key reads as the default. Null when status is invalid_request.")]
    FungeStateJsonEnvelope? State,
    [property: JsonPropertyName("warnings")]
    [property: Description("Warnings about the decoded state, outside the envelope: non-empty when the token carries fingerprint-internal state (x.fs), which is shown for inspection but is not restored by the normal JSON-to-token path (the CLI state --from-json drops it with a warning, --force restores it; MCP has no reverse tool and never restores it). Empty when there is nothing to warn about.")]
    FungeStateWarning[] Warnings);

/// <summary>
/// Source-generated JSON metadata for the shared result shape (Native AOT safe).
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
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(FungeFingerprintStateUnavailable))]
[JsonSerializable(typeof(FungeFingerprintStateUnavailable[]))]
[JsonSerializable(typeof(FungeFingerprintsResult))]
[JsonSerializable(typeof(FungeStateResult))]
[JsonSerializable(typeof(FungeStateWarning))]
[JsonSerializable(typeof(FungeStateWarning[]))]
[JsonSerializable(typeof(FungeStateJsonEnvelope))]
[JsonSerializable(typeof(FungeFingerprintInfo))]
[JsonSerializable(typeof(FungeFingerprintInfo[]))]
[JsonSerializable(typeof(FungeFingerprintInstructionInfo))]
[JsonSerializable(typeof(FungeFingerprintInstructionInfo[]))]
sealed partial class FungeStepJsonContext : JsonSerializerContext;
