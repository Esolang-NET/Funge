using Esolang.Funge.Processor;

namespace Esolang.Funge.Interpreter.Step;

// Host policy for the shared run/step engine: everything that differs
// between the MCP server (sandboxed: host gates off and rejected in
// tokens, fingerprint allowlist, fixed resource limits, strict
// fingerprint-state caps) and the CLI (the user's own machine: gates
// opt-in per invocation via --allow-* flags, every fingerprint
// available, no resource limits, looser caps). The engine itself is
// host-neutral so result shapes and execution semantics cannot drift
// between hosts.
sealed record FungeHostPolicy(
    // MCP: a token carrying enabled host-access gates is rejected and
    // issued tokens always carry them disabled, so gates cannot be
    // smuggled in through the unsigned token. CLI: a resumed token's
    // stored gates are audit information only and never enable host
    // access by themselves; the gates an execution runs with come
    // from the invocation's --allow-* flags alone (see
    // FungeExecutionRequest.Gates), so resuming a token that was
    // issued with gates enabled still needs the flags.
    bool RejectEnabledGates,
    // Fingerprint names this host may enable; null allows every
    // known fingerprint (CLI). MCP passes its sandbox-safe allowlist.
    IReadOnlySet<string>? AllowedFingerprintNames,
    // Error detail for a token fingerprint outside the allowlist,
    // supplied by the host so MCP can keep its blocked/unknown
    // wording. Only called when AllowedFingerprintNames is non-null.
    Func<string, string>? FingerprintNotAllowedError,
    int? MaxStackCells,
    int? MaxSpaceCells,
    int? MaxInstructionPointers,
    int? MaxCellsPerInstruction,
    // Fingerprint-state dictionary caps, enforced on both restore
    // (untrusted input) and capture (a state past the caps is
    // reported unavailable instead of being emitted).
    int MaxFingerprintStateEntries,
    int MaxFingerprintStateValueLength,
    int MaxFingerprintStateTotalLength,
    int MaxFingerprintStateEntryCount,
    int MaxFingerprintStateValueCount);

// One run/step execution request for the shared engine. The caller
// owns validation of host-specific limits (MCP clamps steps/timeout/
// output and caps source/input; the CLI passes values through) and
// supplies fresh fingerprint instances, which the engine disposes.
sealed record FungeExecutionRequest(
    string Source,
    string Input,
    IFingerprint[] Fingerprints,
    string[]? FingerprintNames,
    // Whether the input is declared complete: reads past the end
    // reflect instead of stopping with waiting_input. MCP funge_run
    // always passes true; funge_step and the CLI pass the caller's
    // declaration.
    bool InputClosed,
    // Execution timeout; null means no timeout (CLI default, stopped
    // by Ctrl+C). TimeoutToken lets tests pre-cancel the budget.
    int? TimeoutMs,
    // Output byte limit; null means unlimited (CLI default).
    int? MaxOutputBytes,
    bool IncludeStateSource,
    // Decoded state token to resume from, or null for a fresh run.
    FungeStateTokenData? Resume,
    // Fingerprint state to restore before execution (after the token
    // state, so it overrides the token's fingerprint state), keyed by
    // handprint name. Null or empty restores nothing.
    IReadOnlyDictionary<string, string>? FingerprintState,
    string[] CommandLineArguments,
    string[] EnvironmentVariables,
    FungeHostPolicy Policy,
    CancellationToken CancellationToken,
    CancellationToken? TimeoutToken,
    // Host-access gates this execution runs with, decided by the host
    // invocation alone (MCP: always None; CLI: the --allow-* flags),
    // never by a resumed token's stored gates. Issued tokens carry
    // these gates as audit information.
    FungeStateTokenGates Gates,
    // Live warning sink, invoked once per gate the first time a
    // disabled instruction reflects (the CLI prints it to stderr
    // immediately, so a long run warns before it ends). Null collects
    // warnings into the result only (MCP). Either way the result's
    // warnings field carries every warning.
    Action<FungeStateWarning>? OnWarning = null);

// The warning for one disabled-instruction reflection, shared by the
// engine (result warnings field, MCP and CLI --json) and the CLI's
// legacy console run (stderr), so code and wording cannot drift. The
// message names the CLI flag that enables the gate: for MCP callers
// that is the escape hatch, since MCP itself never enables gates.
static class FungeGateWarnings
{
    internal static FungeStateWarning Create(FungeDisabledInstruction disabled)
        => disabled.Instruction switch
        {
            '=' => new FungeStateWarning(
                "SystemExecutionDisabled",
                "The '=' instruction (system execution) is disabled in this " +
                "execution mode and reflected instead of executing. Pass " +
                "--allow-system-execution (or --allow-all) to the dotnet-funge " +
                "CLI to enable it."),
            'i' => new FungeStateWarning(
                "FileInputDisabled",
                "The 'i' instruction (file input) is disabled in this " +
                "execution mode and reflected instead of executing. Pass " +
                "--allow-file-input (or --allow-all) to the dotnet-funge " +
                "CLI to enable it."),
            'o' => new FungeStateWarning(
                "FileOutputDisabled",
                "The 'o' instruction (file output) is disabled in this " +
                "execution mode and reflected instead of executing. Pass " +
                "--allow-file-output (or --allow-all) to the dotnet-funge " +
                "CLI to enable it."),
            _ => throw new ArgumentOutOfRangeException(
                nameof(disabled), disabled.Instruction,
                "Only =, i, and o are gated instructions."),
        };
}
