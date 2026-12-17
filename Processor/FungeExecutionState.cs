using Esolang.Funge.Parser;

namespace Esolang.Funge.Processor;

/// <summary>
/// One loaded fingerprint instruction in a captured execution state,
/// identified by the handprint of the fingerprint it came from and the
/// letter it was registered under there. The handler itself is not
/// captured; restoring re-resolves it from the fingerprints available
/// to the restoring processor, so a state cannot smuggle in semantics
/// the restoring host did not enable.
/// </summary>
/// <param name="Handprint">Handprint of the fingerprint the instruction came from.</param>
/// <param name="Letter">Letter the instruction is registered under in that fingerprint (<c>A</c>–<c>Z</c>).</param>
public sealed record FungeSemanticsInstruction(int Handprint, char Letter);

/// <summary>
/// The semantics stack for one letter of one instruction pointer in a
/// captured execution state, bottom entry first (the last entry is the
/// currently active instruction).
/// </summary>
/// <param name="Letter">The letter whose semantics are overridden (<c>A</c>–<c>Z</c>).</param>
/// <param name="Instructions">Loaded instructions, bottom first.</param>
public sealed record FungeSemanticsStack(
    char Letter,
    IReadOnlyList<FungeSemanticsInstruction> Instructions);

/// <summary>
/// One instruction pointer in a captured execution state, positioned at
/// the next cell it will execute.
/// </summary>
/// <param name="Id">Instruction pointer ID, unique within the execution.</param>
/// <param name="Position">Position of the next cell to execute.</param>
/// <param name="Delta">Movement delta.</param>
/// <param name="Offset">Storage offset used by <c>g</c>/<c>p</c>.</param>
/// <param name="StringMode">Whether string mode is active.</param>
/// <param name="HoverMode">Whether <c>MODE</c> hover mode is active.</param>
/// <param name="InvertMode">Whether <c>MODE</c> invert mode is active.</param>
/// <param name="QueueMode">Whether <c>MODE</c> queue mode is active.</param>
/// <param name="SwitchMode">Whether <c>MODE</c> switch mode is active.</param>
/// <param name="StackStack">Stack stack, bottom stack first, each stack bottom element first. At least one stack.</param>
/// <param name="Semantics">Loaded fingerprint semantics per letter.</param>
public sealed record FungeInstructionPointerState(
    int Id,
    FungeVector Position,
    FungeVector Delta,
    FungeVector Offset,
    bool StringMode,
    bool HoverMode,
    bool InvertMode,
    bool QueueMode,
    bool SwitchMode,
    IReadOnlyList<IReadOnlyList<int>> StackStack,
    IReadOnlyList<FungeSemanticsStack> Semantics);

/// <summary>
/// Captured internal state of one fingerprint instance, as produced by
/// <see cref="IFingerprintStateCapture.TryCaptureState"/>.
/// </summary>
/// <param name="Handprint">Handprint of the fingerprint.</param>
/// <param name="Entries">Captured entries; the shape is fingerprint-defined.</param>
public sealed record FungeFingerprintState(
    int Handprint,
    IReadOnlyList<FingerprintStateEntry> Entries);

/// <summary>
/// A complete, resumable execution state captured at a step boundary by
/// <see cref="FungeProcessor.TryCaptureExecutionState"/> and restored
/// with <see cref="FungeProcessor.RestoreExecutionState"/>. Unlike the
/// bounded display snapshot from <see cref="FungeContext.CaptureState"/>,
/// this carries everything needed to continue the execution exactly:
/// instruction pointers in execution order (the first one executes
/// next), their stack stacks and loaded semantics, funge-space changes
/// from the space the run started with, fingerprint-internal state, and
/// the random source state (seed plus consumed raw draws).
/// </summary>
/// <param name="Steps">Steps completed so far, cumulative across resumes.</param>
/// <param name="NextInstructionPointerId">ID the next split (<c>t</c>) child will receive.</param>
/// <param name="Quit">Whether the program already quit with <c>q</c>; restoring such a state completes immediately with <paramref name="ExitCode"/>.</param>
/// <param name="ExitCode">Exit code when <paramref name="Quit"/> is true.</param>
/// <param name="RandomSeed">Seed of the current random sequence.</param>
/// <param name="RandomDraws">Raw 32-bit draws consumed from that sequence; restoring replays them.</param>
/// <param name="InstructionPointers">Live instruction pointers in execution order, next to execute first. Empty when every instruction pointer stopped; restoring completes immediately.</param>
/// <param name="SpaceChanges">Cells differing from the space the run started with. Restoring applies them onto the restoring context's space, which must be that starting space (for example a freshly parsed source).</param>
/// <param name="HasSpaceBounds">Whether the funge-space bounding box (LSAB) has been established.</param>
/// <param name="SpaceMin">Least point of the bounding box.</param>
/// <param name="SpaceMax">Greatest point of the bounding box.</param>
/// <param name="FingerprintStates">Internal state of the stateful fingerprints.</param>
public sealed record FungeExecutionState(
    long Steps,
    int NextInstructionPointerId,
    bool Quit,
    int ExitCode,
    uint RandomSeed,
    long RandomDraws,
    IReadOnlyList<FungeInstructionPointerState> InstructionPointers,
    IReadOnlyList<FungeSpaceChange> SpaceChanges,
    bool HasSpaceBounds,
    FungeVector SpaceMin,
    FungeVector SpaceMax,
    IReadOnlyList<FungeFingerprintState> FingerprintStates);
