using Esolang.Funge.Parser;

namespace Esolang.Funge.Processor;

/// <summary>
/// A snapshot of one instruction pointer at a step boundary, captured by
/// <see cref="FungeContext.CaptureState"/>. The snapshot is a copy:
/// later execution does not change it.
/// </summary>
/// <param name="Id">The unique ID of the instruction pointer (the same ID <c>y</c> reports and <see cref="FungeStepInfo.InstructionPointerId"/> carries).</param>
/// <param name="Position">The instruction pointer position. At a step boundary this is the position where the completed step executed, before the advance to the next cell.</param>
/// <param name="Delta">The current movement delta.</param>
/// <param name="Offset">The storage offset used by <c>g</c>/<c>p</c>.</param>
/// <param name="StringMode">Whether the instruction pointer is in string mode.</param>
/// <param name="IsStopped">Whether the instruction pointer has been stopped by <c>@</c>. This is observable at the step event of the <c>@</c> step; after the stop is processed the instruction pointer leaves the snapshot's instruction pointer list.</param>
/// <param name="Modes">The active <c>MODE</c> fingerprint modes, only those in effect, in the order <c>"hover"</c>, <c>"invert"</c>, <c>"queue"</c>, <c>"switch"</c>.</param>
/// <param name="StackStack">The stack stack from the bottom stack to the top stack (TOSS last); each stack lists its elements from the bottom element to the top element. When truncated by the capture limits, the topmost stacks and, within each shown stack, the topmost elements are the ones kept.</param>
/// <param name="StackDepths">The full depth of each shown stack, parallel to <paramref name="StackStack"/> (before any element truncation).</param>
/// <param name="StackCount">The total number of stacks in the stack stack, before any truncation.</param>
/// <param name="StackTruncated">Whether any stack or stack element was omitted by the capture limits. A stack that is not shown counts as omitted even when it is empty (so a stack limit of 0 always truncates, because an instruction pointer always has at least one stack), while an element limit of 0 omits nothing from stacks that are already empty.</param>
/// <param name="Semantics">The fingerprint instruction letters with loaded semantics, as one-character strings in ascending <c>A</c>–<c>Z</c> order. Letters whose semantics were unloaded back to empty are not included.</param>
public sealed record FungeInstructionPointerSnapshot(
    int Id,
    FungeVector Position,
    FungeVector Delta,
    FungeVector Offset,
    bool StringMode,
    bool IsStopped,
    IReadOnlyList<string> Modes,
    IReadOnlyList<IReadOnlyList<int>> StackStack,
    IReadOnlyList<int> StackDepths,
    int StackCount,
    bool StackTruncated,
    IReadOnlyList<string> Semantics);

/// <summary>
/// One cell whose value differs from the value recorded when the current
/// (or most recent) step-event run started, as reported by
/// <see cref="FungeContext.CaptureState"/>.
/// </summary>
/// <param name="Position">The position of the changed cell.</param>
/// <param name="Cell">The current cell value. A cell that was deleted (set to a space) is reported with the space value 32.</param>
public sealed record FungeSpaceChange(FungeVector Position, int Cell);

/// <summary>
/// A snapshot of the execution state at a step boundary, captured by
/// <see cref="FungeContext.CaptureState"/>. The snapshot is a copy:
/// later execution does not change it.
/// </summary>
/// <param name="LastStep">The most recently completed step, or <see langword="null"/> when no step has completed yet.</param>
/// <param name="InstructionPointers">The instruction pointers in execution order, truncated to the capture limit.</param>
/// <param name="InstructionPointerCount">The total number of instruction pointers, before any truncation.</param>
/// <param name="SpaceChanges">Cells that differ from the start of the current (or most recent) step-event run, sorted by position (Z, then Y, then X, ascending) and truncated to the capture limit. Empty when the run did not emit step events; see <see cref="FungeContext.CaptureState"/>.</param>
/// <param name="SpaceChangeCount">The total number of changed cells, before any truncation.</param>
/// <param name="WaitingForInput">Steps that may wait for input and are currently executing, as on <see cref="FungeContext.WaitingForInput"/>.</param>
public sealed record FungeStateSnapshot(
    FungeStepInfo? LastStep,
    IReadOnlyList<FungeInstructionPointerSnapshot> InstructionPointers,
    int InstructionPointerCount,
    IReadOnlyList<FungeSpaceChange> SpaceChanges,
    int SpaceChangeCount,
    IReadOnlyList<FungeStepInfo> WaitingForInput);
