using Esolang.Funge.Processor;

namespace Esolang.Funge.Interpreter.Step;

// Host policy for the shared run/step engine: everything that differs
// between the MCP server (sandboxed: host gates off and rejected in
// tokens, fingerprint allowlist, fixed resource limits, strict
// fingerprint-state caps) and the CLI (the user's own machine: gates
// enabled and applied from tokens, every fingerprint available, no
// resource limits, looser caps). The engine itself is host-neutral so
// result shapes and execution semantics cannot drift between hosts.
sealed record FungeHostPolicy(
    // MCP: a token carrying enabled host-access gates is rejected and
    // issued tokens always carry them disabled, so gates cannot be
    // smuggled in through the unsigned token. CLI: gates are enabled
    // for a fresh run and a resumed token's stored gates are applied
    // as-is (the token was produced on the user's own machine, where
    // the program could have run with gates enabled anyway).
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
    CancellationToken? TimeoutToken);
