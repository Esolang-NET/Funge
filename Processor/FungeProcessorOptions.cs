namespace Esolang.Funge.Processor;

/// <summary>
/// Options controlling <see cref="FungeProcessor"/> execution, including
/// capability gates for the core instructions that touch the host system.
/// </summary>
/// <remarks>
/// All gates default to <see langword="true"/> and all resource limits
/// default to <see langword="null"/> (unlimited), preserving the historical
/// behavior of the parameter-based constructor for library callers. (The
/// dotnet-funge CLI is stricter than this library default: its gates are
/// opt-in per invocation via <c>--allow-*</c> flags.) Hosts that run
/// untrusted
/// programs (such as an MCP server) should disable
/// <see cref="EnableSystemExecution"/>, <see cref="EnableFileInput"/>, and
/// <see cref="EnableFileOutput"/>, pass empty
/// <see cref="CommandLineArguments"/> / <see cref="EnvironmentVariables"/>
/// so <c>y</c> cannot leak host information, and set the resource limits
/// (<see cref="MaxStackCells"/>, <see cref="MaxSpaceCells"/>,
/// <see cref="MaxInstructionPointers"/>,
/// <see cref="MaxCellsPerInstruction"/>) so a short program cannot amplify
/// into unbounded memory use inside a single instruction or by splitting
/// instruction pointers.
/// </remarks>
public sealed record FungeProcessorOptions
{
    /// <summary>
    /// Command-line arguments exposed by <c>y</c>.
    /// <see langword="null"/> defaults to the host process arguments.
    /// </summary>
    public IEnumerable<string>? CommandLineArguments { get; init; }

    /// <summary>
    /// Environment variable entries (<c>NAME=VALUE</c>) exposed by <c>y</c>.
    /// <see langword="null"/> defaults to the host process environment.
    /// </summary>
    public IEnumerable<string>? EnvironmentVariables { get; init; }

    /// <summary>
    /// Fingerprint implementations available to load via <c>(</c>/<c>)</c>.
    /// </summary>
    public IEnumerable<IFingerprint>? Fingerprints { get; init; }

    /// <summary>
    /// Whether the fingerprint input context is exposed to fingerprint
    /// instructions. This does not gate the core <c>&amp;</c>/<c>~</c>
    /// instructions: they always yield input events to the host, which may
    /// simply not answer them (the instruction then reflects).
    /// </summary>
    public bool EnableInput { get; init; } = true;

    /// <summary>
    /// Whether the fingerprint output context is exposed to fingerprint
    /// instructions. This does not gate the core <c>.</c>/<c>,</c>
    /// instructions: they always yield output events to the host.
    /// </summary>
    public bool EnableOutput { get; init; } = true;

    /// <summary>
    /// Whether the <c>=</c> instruction may execute a host shell command.
    /// When <see langword="false"/>, executing <c>=</c> follows
    /// <see cref="DisabledInstructionBehavior"/>.
    /// </summary>
    public bool EnableSystemExecution { get; init; } = true;

    /// <summary>
    /// Whether the <c>i</c> instruction may read files from the host filesystem.
    /// When <see langword="false"/>, executing <c>i</c> follows
    /// <see cref="DisabledInstructionBehavior"/>.
    /// </summary>
    public bool EnableFileInput { get; init; } = true;

    /// <summary>
    /// Whether the <c>o</c> instruction may write files to the host filesystem.
    /// When <see langword="false"/>, executing <c>o</c> follows
    /// <see cref="DisabledInstructionBehavior"/>.
    /// </summary>
    public bool EnableFileOutput { get; init; } = true;

    /// <summary>
    /// What happens when the program executes a core instruction whose
    /// capability gate is disabled (<c>=</c> without
    /// <see cref="EnableSystemExecution"/>, <c>i</c> without
    /// <see cref="EnableFileInput"/>, <c>o</c> without
    /// <see cref="EnableFileOutput"/>). The default,
    /// <see cref="FungeDisabledInstructionBehavior.Throw"/>, throws
    /// <see cref="FungeInstructionDisabledException"/>, preserving the
    /// historical behavior.
    /// <see cref="FungeDisabledInstructionBehavior.Reflect"/> instead
    /// reflects the instruction pointer without popping operands or
    /// touching the host — the Funge-98 behavior for an unimplemented
    /// <c>=</c>, <c>i</c>, or <c>o</c> — so execution continues;
    /// hosts choosing it should also set
    /// <see cref="OnInstructionDisabled"/> so the skipped host access
    /// is reported instead of silently changing the program's path.
    /// This applies only to the three host-access gates:
    /// <see cref="EnableInput"/>/<see cref="EnableOutput"/> (the
    /// fingerprint I/O contexts) are unaffected, and the core
    /// <c>&amp;</c>/<c>~</c>/<c>.</c>/<c>,</c> instructions always
    /// yield their events to the host.
    /// </summary>
    public FungeDisabledInstructionBehavior DisabledInstructionBehavior { get; init; }

    /// <summary>
    /// Host notification invoked every time the program executes a
    /// core instruction whose capability gate is disabled, before the
    /// <see cref="DisabledInstructionBehavior"/> is applied (so it
    /// fires in both modes). <see langword="null"/> (the default)
    /// notifies nobody. The callback runs on the execution thread,
    /// once per hit — a loop reflecting on a disabled instruction
    /// calls it repeatedly, so hosts that warn should deduplicate
    /// (the CLI and MCP hosts warn once per gate). An exception
    /// thrown by the callback propagates out of the execution.
    /// </summary>
    public Action<FungeDisabledInstruction>? OnInstructionDisabled { get; init; }

    /// <summary>
    /// Maximum total number of stack cells held by all instruction pointers
    /// combined (including stack-stack clones made by <c>t</c>).
    /// <see langword="null"/> (the default) is unlimited. Exceeding the limit
    /// throws <see cref="FungeResourceLimitException"/>.
    /// </summary>
    public int? MaxStackCells { get; init; }

    /// <summary>
    /// Maximum number of stored (non-space) cells in funge-space, including
    /// the cells of the parsed program. Writes that would store a new cell
    /// beyond the limit throw <see cref="FungeResourceLimitException"/>;
    /// overwriting or clearing existing cells is always allowed.
    /// <see langword="null"/> (the default) is unlimited.
    /// </summary>
    public int? MaxSpaceCells { get; init; }

    /// <summary>
    /// Maximum number of concurrently live instruction pointers. A <c>t</c>
    /// split that would exceed the limit throws
    /// <see cref="FungeResourceLimitException"/> instead of splitting.
    /// <see langword="null"/> (the default) is unlimited.
    /// </summary>
    public int? MaxInstructionPointers { get; init; }

    /// <summary>
    /// Maximum number of cells or iterations a single instruction may
    /// process: the count operands of <c>{</c>, <c>}</c>, <c>u</c>,
    /// <c>(</c>, <c>)</c>, <c>j</c>, and <c>k</c>, and the number of
    /// stack/space operations a single fingerprint instruction may perform
    /// through its execution context. This bounds single-instruction loops
    /// (for example <c>{</c> with a large negative count pushing that many
    /// zeroes) that no between-instruction timeout check could interrupt.
    /// <see langword="null"/> (the default) is unlimited. Exceeding the limit
    /// throws <see cref="FungeResourceLimitException"/>.
    /// </summary>
    public int? MaxCellsPerInstruction { get; init; }

    /// <summary>
    /// Whether to snapshot the full execution state before each
    /// instruction that may wait for input, so
    /// <see cref="FungeProcessor.TryCaptureExecutionState"/> can return
    /// the resumable state from before that instruction while the host
    /// is stopped at its input event (the instruction may already have
    /// popped operands by then). Capturing at a completed-step boundary
    /// works without this option; the snapshot costs a copy of the
    /// stack stacks and fingerprint state per may-wait instruction, so
    /// it is opt-in for hosts that serialize suspended executions (such
    /// as an MCP server issuing state tokens).
    /// </summary>
    public bool EnableExecutionStateCapture { get; init; }
}

/// <summary>
/// What <see cref="FungeProcessor"/> does when a program executes a
/// core instruction disabled by the <see cref="FungeProcessorOptions"/>
/// capability gates. See
/// <see cref="FungeProcessorOptions.DisabledInstructionBehavior"/>.
/// </summary>
public enum FungeDisabledInstructionBehavior
{
    /// <summary>
    /// Throw <see cref="FungeInstructionDisabledException"/>, stopping
    /// the execution (the historical behavior, and the default).
    /// </summary>
    Throw,

    /// <summary>
    /// Reflect the instruction pointer without popping operands or
    /// touching the host, and continue execution: the Funge-98
    /// behavior for an unimplemented <c>=</c>, <c>i</c>, or <c>o</c>.
    /// </summary>
    Reflect,
}

/// <summary>
/// One execution of a core instruction disabled by the
/// <see cref="FungeProcessorOptions"/> capability gates, as reported
/// to <see cref="FungeProcessorOptions.OnInstructionDisabled"/>.
/// </summary>
/// <param name="Instruction">The disabled instruction character (<c>=</c>, <c>i</c>, or <c>o</c>).</param>
/// <param name="OptionName">Name of the <see cref="FungeProcessorOptions"/> gate that disabled it.</param>
public readonly record struct FungeDisabledInstruction(char Instruction, string OptionName);

/// <summary>
/// Thrown when a Funge-98 program executes a core instruction that is
/// disabled by the <see cref="FungeProcessorOptions"/> capability gates
/// (for example <c>=</c> while
/// <see cref="FungeProcessorOptions.EnableSystemExecution"/> is
/// <see langword="false"/>) and
/// <see cref="FungeProcessorOptions.DisabledInstructionBehavior"/> is
/// <see cref="FungeDisabledInstructionBehavior.Throw"/> (the default).
/// </summary>
public sealed class FungeInstructionDisabledException : InvalidOperationException
{
    /// <summary>
    /// Initializes a new instance for the given disabled instruction.
    /// </summary>
    /// <param name="instruction">The disabled instruction character (<c>=</c>, <c>i</c>, or <c>o</c>).</param>
    /// <param name="optionName">Name of the <see cref="FungeProcessorOptions"/> gate that disabled it.</param>
    public FungeInstructionDisabledException(char instruction, string optionName)
        : base($"The '{instruction}' instruction is disabled in this execution mode " +
               $"(FungeProcessorOptions.{optionName} is false).")
    {
        Instruction = instruction;
        OptionName = optionName;
    }

    /// <summary>The disabled instruction character (<c>=</c>, <c>i</c>, or <c>o</c>).</summary>
    public char Instruction { get; }

    /// <summary>Name of the <see cref="FungeProcessorOptions"/> gate that disabled the instruction.</summary>
    public string OptionName { get; }
}

/// <summary>
/// Thrown when a Funge-98 program exceeds a resource limit configured in
/// <see cref="FungeProcessorOptions"/> (for example
/// <see cref="FungeProcessorOptions.MaxStackCells"/>). Hosts running
/// untrusted programs can surface this as a runtime error; the message
/// states which limit was exceeded.
/// </summary>
public sealed class FungeResourceLimitException : InvalidOperationException
{
    /// <summary>
    /// Initializes a new instance for the given exceeded limit.
    /// </summary>
    /// <param name="optionName">Name of the <see cref="FungeProcessorOptions"/> limit that was exceeded.</param>
    /// <param name="limit">The configured limit value.</param>
    public FungeResourceLimitException(string optionName, int limit)
        : base($"Resource limit exceeded in this execution mode " +
               $"(FungeProcessorOptions.{optionName} = {limit}).")
    {
        OptionName = optionName;
        Limit = limit;
    }

    /// <summary>Name of the <see cref="FungeProcessorOptions"/> limit that was exceeded.</summary>
    public string OptionName { get; }

    /// <summary>The configured limit value.</summary>
    public int Limit { get; }
}
