using Esolang.Funge.Parser;

namespace Esolang.Funge.Processor;

/// <summary>
/// Information about one executed (or executing) Funge-98 step: which
/// instruction pointer ran which cell, and whether that instruction may
/// wait for input. Step content lives on <see cref="FungeContext"/>
/// (<see cref="FungeContext.LastStep"/> and
/// <see cref="FungeContext.WaitingForInput"/>) rather than on the
/// language-neutral <c>IOEvent.StepEvent</c>, which only marks the step
/// boundary and carries the completed-step count.
/// </summary>
/// <param name="InstructionPointerId">The unique ID of the instruction pointer that executed the step (the same ID <c>y</c> reports). IDs are unique within the processor instance and are not reset between runs, so fingerprint per-IP state keyed by ID cannot collide across sequential runs.</param>
/// <param name="Cell">The executed cell value. For an operand executed by <c>k</c>, this is the operand cell value; it executes at the instruction pointer's current position (initially the <c>k</c> position, which position-changing operands such as <c>#</c> then move).</param>
/// <param name="Position">The instruction pointer position at which the step started.</param>
/// <param name="MayWaitForInput">
/// Whether the instruction may wait for input, determined before it runs:
/// the core <c>&amp;</c>/<c>~</c> instructions always may; a fingerprint
/// instruction may when its declared descriptor
/// (<see cref="FingerprintInstructionDescriptor.MayWaitForInput"/>) says
/// so and the fingerprint input context is enabled. Instructions
/// registered without a descriptor are conservatively reported as
/// possibly waiting.
/// </param>
/// <param name="Descriptor">
/// The declared fingerprint descriptor when the step dispatched a loaded
/// fingerprint instruction; <see langword="null"/> for core instructions
/// and for fingerprint letters with no loaded semantics (which reflect).
/// </param>
public readonly record struct FungeStepInfo(
    int InstructionPointerId,
    int Cell,
    FungeVector Position,
    bool MayWaitForInput,
    FingerprintInstructionDescriptor? Descriptor);

/// <summary>
/// Execution context for a Funge-98 program: the program space and
/// execution options to execute, the step limit, and the results of the
/// most recent run (<see cref="Steps"/>, <see cref="LastStep"/>,
/// <see cref="ExitCode"/>).
/// </summary>
/// <remarks>
/// The context is the unit a <see cref="FungeProcessor"/> executes. It
/// carries settings and results only; the interpreter state itself
/// (instruction pointers, stack stacks, loaded semantics) stays inside
/// the processor run, so a run cannot yet be suspended and resumed from
/// the context. Keeping space, options, and results together in one
/// object leaves room to move execution state into the context later
/// without changing how callers construct a processor.
/// <see cref="MaxSteps"/> defaults to <see langword="null"/>
/// (unlimited), preserving the historical behavior. Hosts that run
/// untrusted programs (such as an MCP server) should set it so a program
/// that never terminates is stopped deterministically instead of only
/// by a wall-clock timeout.
/// One context must not be shared by concurrent runs; a second
/// concurrent run on the same context throws
/// <see cref="InvalidOperationException"/>.
/// </remarks>
public sealed class FungeContext
{
    long? maxSteps;
    int running;

    /// <summary>
    /// Initializes a context for the given program space and options.
    /// </summary>
    /// <param name="space">The parsed Funge-98 program space. It is executed in place: <c>p</c> rewrites mutate it, so a fresh run needs a freshly parsed space.</param>
    /// <param name="options">Execution options, including capability gates and resource limits. <see langword="null"/> uses the defaults (all gates enabled, no resource limits).</param>
    public FungeContext(FungeSpace space, FungeProcessorOptions? options = null)
    {
        Space = space ?? throw new ArgumentNullException(nameof(space));
        Options = options ?? new FungeProcessorOptions();
    }

    /// <summary>The parsed Funge-98 program space to execute.</summary>
    public FungeSpace Space { get; }

    /// <summary>
    /// The execution options (capability gates, resource limits,
    /// fingerprints, and the values exposed by <c>y</c>). Never
    /// <see langword="null"/>: a <see langword="null"/> constructor
    /// argument is normalized to the defaults.
    /// </summary>
    public FungeProcessorOptions Options { get; }

    /// <summary>
    /// Maximum number of steps the program may execute.
    /// <see langword="null"/> (the default) is unlimited. Attempting to
    /// execute a step beyond the limit throws
    /// <see cref="FungeStepLimitException"/> before that step's
    /// instruction runs.
    /// </summary>
    /// <remarks>
    /// One step is one instruction execution by one instruction pointer:
    /// the total over all instruction pointers, so splitting with
    /// <c>t</c> does not multiply the budget. A fingerprint instruction
    /// call counts as one step however much work the handler does; heavy
    /// bulk work inside one instruction is bounded separately by
    /// <see cref="FungeProcessorOptions.MaxCellsPerInstruction"/> and the
    /// other resource limits. The operand executions of <c>k</c> each
    /// count as their own step in addition to the <c>k</c> instruction
    /// itself, so nested iteration cannot amplify past the limit. String
    /// mode characters and space cells passed through by an instruction
    /// pointer are instruction executions and count as steps, except
    /// that a contiguous run of whitespace in string mode collapses
    /// SGML-style into one step. Cells skipped by <c>#</c>, <c>;</c>, or
    /// <c>j</c>, the cell fetched by <c>'</c> or stored over by <c>s</c>,
    /// and the operand of <c>0k</c> are not executed and do not count.
    /// </remarks>
    public long? MaxSteps
    {
        get => maxSteps;
        init
        {
            if (value is <= 0)
                throw new ArgumentOutOfRangeException(
                    nameof(MaxSteps), value, "Step limit must be positive when specified.");
            maxSteps = value;
        }
    }

    /// <summary>
    /// Number of steps completed by the most recent run. Reset to zero
    /// when a run starts. A step that does not complete (step limit,
    /// cancellation, or an exception) is not counted, so when
    /// <see cref="FungeStepLimitException"/> stops a run inside nested
    /// <c>k</c> iteration, this can be less than <see cref="MaxSteps"/>
    /// by the number of enclosing instructions still in progress.
    /// Not meaningful while a run is in progress on another thread.
    /// </summary>
    public long Steps { get; internal set; }

    /// <summary>
    /// The most recently completed step of the most recent run, or
    /// <see langword="null"/> when no step has completed yet. Updated
    /// when a step completes, before its step event (if any) is yielded,
    /// so a consumer that opted into step events can read what just ran
    /// from here. Not meaningful while a run is in progress on another
    /// thread, except from the enumerating consumer at an event
    /// boundary.
    /// </summary>
    public FungeStepInfo? LastStep { get; internal set; }

    /// <summary>
    /// Steps that may wait for input and are currently executing: set
    /// before such an instruction's handler runs (for a fingerprint
    /// instruction, from its declared descriptor, before dispatch) and
    /// cleared when the instruction completes. A consumer enumerating
    /// the run can inspect this at an input event to see which
    /// instruction pointer and instruction requested the input. At most
    /// one entry is present today because instruction pointers execute
    /// one at a time in round-robin order; the list shape leaves room
    /// for reporting several simultaneously waiting instruction pointers
    /// if execution ever becomes truly concurrent. This is observation
    /// only: an unanswered input event still reflects the instruction
    /// pointer, exactly as before.
    /// </summary>
    public IReadOnlyList<FungeStepInfo> WaitingForInput { get; internal set; } = [];

    /// <summary>
    /// Exit code of the most recent run: the value popped by <c>q</c>,
    /// or 0 when the program ended without <c>q</c> (including
    /// cancellation, which yields a normal end event). Reset to zero
    /// when a run starts, so a run that throws before its end event
    /// (for example <see cref="FungeStepLimitException"/>) leaves this
    /// at 0 rather than at an earlier run's exit code.
    /// </summary>
    public int ExitCode { get; internal set; }

    // Steps started (completed plus in-progress enclosing instructions),
    // used only for the MaxSteps check: the limit bounds instructions
    // started, while Steps counts instructions completed.
    internal long StartedSteps { get; set; }

    // Identity of the current WaitingForInput entry, so a nested step
    // (k operand) clearing its own entry cannot clear an enclosing one.
    // This is sufficient today because k, the only recursive caller,
    // never waits for input itself; a waiting instruction that spawned
    // nested waiting steps would need a stack of entries instead.
    internal object? WaitingToken { get; set; }

    // One context runs at a time: concurrent runs would race on Steps
    // and could bypass MaxSteps, so a second concurrent run is rejected.
    internal bool TryBeginRun() => Interlocked.Exchange(ref running, 1) == 0;

    internal void EndRun() => Volatile.Write(ref running, 0);
}

/// <summary>
/// Thrown when a Funge-98 program attempts to execute a step beyond
/// <see cref="FungeContext.MaxSteps"/>. The step that would exceed the
/// limit is not executed, so no output event is produced for it.
/// </summary>
public sealed class FungeStepLimitException : InvalidOperationException
{
    /// <summary>
    /// Initializes a new instance for the given exceeded limit.
    /// </summary>
    /// <param name="limit">The configured <see cref="FungeContext.MaxSteps"/> value.</param>
    public FungeStepLimitException(long limit)
        : base($"Step limit exceeded (FungeContext.MaxSteps = {limit}).")
        => Limit = limit;

    /// <summary>The configured <see cref="FungeContext.MaxSteps"/> value.</summary>
    public long Limit { get; }
}
