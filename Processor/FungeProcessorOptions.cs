namespace Esolang.Funge.Processor;

/// <summary>
/// Options controlling <see cref="FungeProcessor"/> execution, including
/// capability gates for the core instructions that touch the host system.
/// </summary>
/// <remarks>
/// All gates default to <see langword="true"/>, preserving the historical
/// behavior of the parameter-based constructor. Hosts that run untrusted
/// programs (such as an MCP server) should disable
/// <see cref="EnableSystemExecution"/>, <see cref="EnableFileInput"/>, and
/// <see cref="EnableFileOutput"/> and pass empty
/// <see cref="CommandLineArguments"/> / <see cref="EnvironmentVariables"/>
/// so <c>y</c> cannot leak host information.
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

    /// <summary>Whether input operations (<c>&amp;</c>/<c>~</c> and fingerprint input) are enabled.</summary>
    public bool EnableInput { get; init; } = true;

    /// <summary>Whether output operations (<c>.</c>/<c>,</c> and fingerprint output) are enabled.</summary>
    public bool EnableOutput { get; init; } = true;

    /// <summary>
    /// Whether the <c>=</c> instruction may execute a host shell command.
    /// When <see langword="false"/>, executing <c>=</c> throws
    /// <see cref="FungeInstructionDisabledException"/>.
    /// </summary>
    public bool EnableSystemExecution { get; init; } = true;

    /// <summary>
    /// Whether the <c>i</c> instruction may read files from the host filesystem.
    /// When <see langword="false"/>, executing <c>i</c> throws
    /// <see cref="FungeInstructionDisabledException"/>.
    /// </summary>
    public bool EnableFileInput { get; init; } = true;

    /// <summary>
    /// Whether the <c>o</c> instruction may write files to the host filesystem.
    /// When <see langword="false"/>, executing <c>o</c> throws
    /// <see cref="FungeInstructionDisabledException"/>.
    /// </summary>
    public bool EnableFileOutput { get; init; } = true;
}

/// <summary>
/// Thrown when a Funge-98 program executes a core instruction that is
/// disabled by the <see cref="FungeProcessorOptions"/> capability gates
/// (for example <c>=</c> while
/// <see cref="FungeProcessorOptions.EnableSystemExecution"/> is
/// <see langword="false"/>).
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
