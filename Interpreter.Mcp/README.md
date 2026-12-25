# dotnet-funge-mcp

Model Context Protocol (MCP) server for Funge-98 programs, served over stdio.

> **Version note:** This README describes **4.3.0**. `funge_step` and state tokens
> are 4.0.0 features and are not available in 3.2.2 (which has `funge_run` only).

<!-- mcp-name: io.github.Esolang-NET/funge-mcp -->

## Install

```bash
dotnet tool install -g dotnet-funge-mcp
```

Or run it without installing, via `dnx`:

```bash
dnx dotnet-funge-mcp --yes
```

Each GitHub Release also carries `.mcpb` (MCP Bundle) assets —
`dotnet-funge-mcp-<tag>-<rid>.mcpb` for `win-x64`, `linux-x64`, `osx-x64`,
and `osx-arm64` — for MCP hosts that install bundles directly. A bundle
contains the same Native AOT executable as the RID tool package for that
platform (no .NET SDK needed), and the MCP Registry entry lists the bundles
next to the NuGet package. On any other platform or architecture, use
`dnx dotnet-funge-mcp` above instead, which selects the matching Native AOT
package or falls back to the portable build.

## Usage

The executable is an MCP server: it speaks JSON-RPC on stdin/stdout and takes no
arguments. Point your MCP client at it, for example:

```json
{
  "servers": {
    "funge": {
      "type": "stdio",
      "command": "dnx",
      "args": ["dotnet-funge-mcp", "--yes"]
    }
  }
}
```

## Tools

| Tool | Description |
| --- | --- |
| `funge_run` | Run a Funge-98 program (from source, or resumed from a state token) and return its output and exit code. |
| `funge_step` | Execute a Funge-98 program up to a step count (re-execution or state-token resume) and return the interpreter state at that point. |
| `funge_fingerprints` | List the fingerprints that can be enabled through this server (the sandbox-safe set) and what their instructions do. |
| `funge_state` | Decode a state token into its JSON envelope (source or hash, enabled fingerprints, host-access gates, steps/input consumed, execution state) without executing anything. The result `warnings` field reports fingerprint-internal state that is shown but not restorable by the normal JSON-to-token path. There is no MCP reverse tool: turning state JSON back into a token is CLI-only (`dotnet-funge state --from-json [--force]`), and MCP never restores fingerprint state from JSON. |

`funge_run` runs a program from `source`, or resumes from a state token:
pass `state` (the `stateToken` from a previous `funge_run` or `funge_step`
result) to continue from that exact state for up to `maxSteps` more steps in
this call, without repeating the source when the token embeds it — for
example, take an initial token from `funge_step` with `steps: 0` and run it
here. A hash-only token (`includeStateSource: false`) requires the same
`source` again (hash-checked), a supplied `source`/`fingerprints` that do
not match the token are `invalid_request`, and the enabled fingerprints are
restored from the token and re-checked against the allowlist below. There
is no session state or interactive I/O; without a token the source space is
parsed fresh for every run, so `p` rewrites do not persist between calls.

On a resume, `input` is the logical input stream starting at the token's
cumulative `inputConsumed` offset (usually just the appended increment; any
supplied-but-unconsumed tail must be included again), `outputText` is only
this call's increment, and `steps`/`inputConsumed` are cumulative, while
`maxSteps` bounds this call only. Input supplied to `funge_run` is always
declared complete (reads past the end reflect), and a token whose input
was already declared closed rejects appended input here too. The issued
token stores the closure only once the supplied input was fully consumed,
staying open while an unconsumed remainder remains so it can be
re-supplied on resume. Continuable results (`step_limit`, and a `timeout` landing on a step
boundary) carry a fresh `stateToken` for resuming in `funge_run` or
`funge_step`; `completed` carries none, and a stop that cannot be resumed
(stopped inside nested `k` iteration, mid-instruction `output_limit` or
`runtime_error`, oversized state) carries `null` with
`stateTokenUnavailableReason`. The token format and validation are the same
as for `funge_step` below, including rejecting tokens with enabled
host-access gates.

Input semantics follow the `dotnet-funge` console interpreter: character
input (`~`) consumes one character from `input`, integer input (`&`) consumes
one line and parses it as an integer, and reads past the end (or an
unparsable integer line) reflect. Integer output (`.`) is appended as decimal
digits followed by a space; character output (`,`) as-is. Character I/O is
BMP-only: characters outside the Basic Multilingual Plane do not round-trip.

`funge_state` takes a `state` token (from a previous `funge_run` or
`funge_step` result) and returns its contents as a structured
envelope — the same shape `dotnet-funge state` prints as
compact JSON. Keys are 1–2 characters and null/false/0 values are
omitted (a missing key reads as the default): `v` format version (1),
`lg` language tag (3 for Funge), `sr` embedded source or `sh` source
hash (hex), `fp` enabled fingerprint names and `gt` host-access gates
(`se`/`fi`/`fo`, only enabled gates appear) — both always present as
audit information — `st` steps, `ic` input consumed, `cl` input
closed, and `x` the execution state (instruction pointers, changed
cells `sc` capped at 100,000 entries with `x.sct` reporting the total
when truncated, random seed/draws, fingerprint-internal state). No
host policy is applied: a token carrying enabled gates or
fingerprints this server would reject on resume (`DIRF`, `EVAR`,
`FILE`, `SOCK`, `TURT`) still decodes, because seeing what a token
carries before resuming it is the point; resuming such a token is
still rejected. Fingerprint-internal state (`x.fs`) is shown, but
the result's `warnings` field then reports that it is not restored
by the normal JSON-to-token path. There is no MCP reverse tool:
turning a document that embeds `sr` back into a token is CLI-only
(`dotnet-funge state --from-json`, which drops `x.fs` with a warning
unless `--force` restores it; hash-only documents, `x.sct`, enabled
gates, non-allowlist fingerprints, and completed states are refused
there), and MCP never restores fingerprint state from JSON. A
malformed, foreign-language, or oversized token is
`invalid_request`.

### Disabled host access

The host-touching core instructions are disabled in this execution mode and
cannot be re-enabled by the client:

- `=` (system execution) and `i`/`o` (file access) reflect instead of
  executing — the Funge-98 behavior for an unimplemented `=`, `i`, or
  `o` — without popping operands. Each gate is reported once in the
  result's `warnings` field (`SystemExecutionDisabled`,
  `FileInputDisabled`, or `FileOutputDisabled`, with a message naming the
  `dotnet-funge` CLI flag that enables the gate there); execution otherwise
  continues and can still complete. Programs can also detect the gates
  through the `y` flags.
- `y` (system info) exposes no command-line arguments and no environment
  variables.

### Fingerprints

Fingerprints are disabled unless named in the `fingerprints` parameter
(names match the `dotnet-funge --fingerprint-<name>` switches). Only the
sandbox-safe set can be enabled: `NULL`, `3DSP`, `ARRY`, `BASE`, `BOOL`,
`CPLI`, `DATE`, `FING`, `FIXP`, `FPDP`, `FPRT`, `FPSP`, `FRTH`, `HRTI`,
`ICAL`, `IMTH`, `INDV`, `JSTR`, `LONG`, `MODE`, `MODU`, `ORTH`, `RAND`,
`REFC`, `ROMA`, `SETS`, `STCK`, `STRN`, `SUBR`, `TERM`, `TIME`, `TOYS`.
`DIRF`, `EVAR`, `FILE`, `SOCK`, and `TURT` perform filesystem, environment,
or network I/O and are rejected with `invalid_request`. The
`funge_fingerprints` tool returns this enable-able set with a summary per
fingerprint and, per instruction letter, an explanation including stack
usage plus the declared operands and side effects (pass `name`, for example
`"BOOL"`, to explain just one); the excluded five are not described there
either, and naming one returns `invalid_request`.

| Parameter | Default | Server-side cap | Meaning |
| --- | --- | --- | --- |
| `source` | (required without `state`) | 1,000,000 characters | Funge-98 source text; with a source-embedding token optional but must match, with a hash-only token required and must match |
| `input` | none | 65,536 characters | Input text in full, or from the cumulative `inputConsumed` offset when resuming; always declared complete |
| `fingerprints` | none | sandbox-safe set only | Fingerprint names to enable; restored from the token when resuming (must match if supplied) |
| `timeoutMs` | 5,000 | 30,000 | Timeout in milliseconds, including source parsing and token decoding |
| `maxOutputBytes` | 65,536 | 1,048,576 | Maximum output bytes returned by this call (UTF-8 bytes; incremental output when resuming) |
| `maxSteps` | 10,000,000 | 100,000,000 | Maximum steps executed by this call, including when resuming (one step is one instruction execution by one instruction pointer, totaled over all instruction pointers; a fingerprint call is one step) |
| `state` | none | 1,000,000 characters | State token from a previous `funge_run` or `funge_step` result to resume from |
| `includeStateSource` | `true` | — | Embed the source in the issued token; `false` embeds only a source hash |
| `fingerprintState` | none | 64 entries, 1,000,000 chars per value and in total | Fingerprint state to restore before execution (handprint name to string); overrides a resumed token's fingerprint state |

Execution is bounded by steps, time, and output size, plus
fixed resource limits that fail with `runtime_error` when exceeded (they are
not client-adjustable):

| Limit | Value | Meaning |
| --- | --- | --- |
| Stack cells | 1,000,000 | Total stack cells across all instruction pointers |
| Space cells | 2,000,000 | Stored (non-space) funge-space cells, including the parsed source |
| Instruction pointers | 10,000 | Concurrently live IPs (`t` splits beyond this fail) |
| Cells per instruction | 1,000,000 | Cells/iterations one instruction may process (count operands of `{`, `}`, `u`, `(`, `)`, `j`, `k`, and bulk fingerprint operations) |

These bound single-instruction amplification (for example `{` with a large
negative count, or `t` doubling the IP count every tick) that time and
output limits alone cannot interrupt. The cell caps align with the
1,000,000-character source cap; the space cap additionally leaves room for
`p` rewrites on top of a maximum-size source.

The structured result contains `status` (`completed`, `step_limit`,
`timeout`, `output_limit`, `invalid_request`, or `runtime_error` — always
check this field for the outcome), `outputText` (full output, or only this
call's increment when resuming), `exitCode` (the value popped by `q`, or 0
when the program ends without `q`; null unless completed), `truncated`,
`error`, `steps` and `inputConsumed` (cumulative across resumes; on
`step_limit` the increment executed by this call equals the effective
`maxSteps`, except when the limit stops the run inside nested `k`
iteration), `stateToken`, `stateTokenUnavailableReason`, `fingerprintState`,
`fingerprintStateUnavailable` (see below), and `warnings` (disabled
host-access instructions that reflected; see "Disabled host access").

### `funge_step`

`funge_step` is the debugging counterpart of `funge_run`. It has two
modes:

- **Re-execution**: pass `source` and `steps` (total step count from
  the start, default 1,000, capped at 100,000,000; `0` observes the
  initial state) and the full `input` text. The server is stateless
  and re-executes from the beginning, so increase `steps` to advance
  and decrease it to go back. Programs using nondeterministic
  instructions (such as `?`, `y`, and the `RAND`, `TIME`, `DATE`,
  `HRTI`, and `TOYS` fingerprints) may take a different path on each
  re-execution call — that is inherent to those instructions.
- **Resume**: pass `state` (the `stateToken` from a previous
  `funge_step` or `funge_run` result) and `advanceSteps` (increment, default 1,000,
  capped at 100,000,000; `0` re-observes the token state) to continue
  incrementally from that exact state without re-executing, so
  nondeterministic instructions stay continuous (the random state is
  carried in the token as seed plus consumed draws). `steps` and
  `state` are mutually exclusive.

Every resumable stop (`paused`, `waiting_input`, and a `timeout` that
lands on a step boundary) returns a fresh `stateToken`: an opaque,
copyable base58 string encoding the full execution state (compressed;
the smallest of uncompressed/Deflate/Brotli is chosen automatically).
`completed` returns `stateToken: null`; a stop that cannot be resumed
— paused inside nested `k` iteration, stopped mid-instruction by
`output_limit` or a runtime error, or a state too large to encode —
returns `null` with `stateTokenUnavailableReason` explaining why.
The token embeds the source and the enabled fingerprints by default,
so resuming needs only the token (supplying `source`/`fingerprints`
anyway is allowed when they match). With `includeStateSource: false`
the token embeds only a SHA-256 source hash (first 16 bytes) for a
smaller token, and resuming requires passing the same `source` again.
Tokens issued by other language servers, corrupted or truncated
tokens, and tokens whose source/fingerprints do not match are
rejected with `invalid_request`; the fingerprint allowlist and
resource limits are re-applied on restore, so a crafted token cannot
enable `FILE`/`SOCK`/etc. or exceed the limits. Tokens also carry
the host-access gates in effect (system execution and file
input/output; never environment variables or arguments) — MCP always
issues them disabled and rejects tokens with any gate enabled; a CLI token
issued without `--allow-*` flags likewise carries no enabled gates and
resumes here, while stored gates never enable host access on resume in
either host. The token format is
versioned and shared in shape with the Brainfuck/Piet servers
(magic `ES`, version, language tag, flags for compression and
source-embedding, CRC32), and the codec itself
(`FungeStateTokenCodec`) lives in `Esolang.Funge.Processor`, so the
CLI and other hosts resume from the same token. It is not signed and not human-readable;
pass it back unchanged. `funge_state` (above) decodes a token to JSON for
inspection; turning JSON back into a token is CLI-only.

On a resume call, `input` is the logical input stream starting at the
token's cumulative `inputConsumed` offset — usually just the appended
increment, but any supplied-but-unconsumed tail (such as an
unterminated partial integer/line) must be included again, because
the token carries only the consumed count, not the input itself.
`outputText` is only the increment produced since the token, while
`steps`, `requestedSteps` (token steps + clamped `advanceSteps`), and
`inputConsumed` are cumulative. On a re-execution call, `outputText`
is the output from the start and `requestedSteps` is the clamped
`steps`.

If the program needs more input than supplied, the result status is
`waiting_input` and the input instruction does not complete (it does
not reflect; effects it already applied, such as a fingerprint
adapter popping its operands, are visible in `state` even though the
step is not counted — the issued `stateToken` nevertheless captures
the state from before that instruction, so resuming re-executes it
cleanly); append input and call again (or resume from the token), or
pass `inputClosed: true` to declare the input complete, in which case
reads past the end reflect as in `funge_run`. The declaration is
stored in the issued state token once the supplied input was fully
consumed: resuming such a token accepts no appended input and cannot
reopen the input. While supplied input is still unconsumed at the stop
point, the token stays open so the remainder can be re-supplied when
resuming (declare `inputClosed` again there to close it). An integer (`&`) or
line (`BASE` `I` / `STRN` `I`) input whose line is not yet
newline-terminated also waits, unless `inputClosed` declares it the
final line.

| Parameter | Default | Server-side cap | Meaning |
| --- | --- | --- | --- |
| `source` | (required without `state`) | 1,000,000 characters | Funge-98 source text; with a source-embedding token optional but must match, with a hash-only token required and must match |
| `input` | none | 65,536 characters | Input text in full, or from the cumulative `inputConsumed` offset when resuming |
| `fingerprints` | none | sandbox-safe set only | Fingerprint names to enable; restored from the token when resuming (must match if supplied) |
| `steps` | 1,000 | 100,000,000 | Total step count to reach from the start (mutually exclusive with `state`) |
| `inputClosed` | `false` | — | Declare the input complete (EOF reflects); stored in the token once the supplied input was fully consumed, after which appended input is rejected |
| `timeoutMs` | 5,000 | 30,000 | Timeout in milliseconds, including source parsing and token decoding |
| `maxOutputBytes` | 65,536 | 1,048,576 | Maximum output bytes returned (UTF-8 bytes; incremental output when resuming) |
| `state` | none | 1,000,000 characters | State token from a previous `funge_step` or `funge_run` result to resume from |
| `advanceSteps` | 1,000 | 100,000,000 | Increment of steps to execute from `state` (requires `state`) |
| `includeStateSource` | `true` | — | Embed the source in the issued token; `false` embeds only a source hash |
| `fingerprintState` | none | 64 entries, 1,000,000 chars per value and in total | Fingerprint state to restore before execution (handprint name to string); overrides a resumed token's fingerprint state |

The structured result contains `status` (`paused` when the requested
step count was reached, `waiting_input`, `completed` when the program
finished before the requested count, `timeout`, `output_limit`,
`invalid_request`, or `runtime_error`), `outputText` (output of
completed steps — from the start, or the increment since the token
when resuming; output of a step that did not complete is not
included), `steps` and `inputConsumed` (cumulative), `requestedSteps`,
`truncated`, `waitingForInput` (the awaited input kind — `char`,
`int`, or `line` — and the waiting instruction, when waiting),
`exitCode` (null unless completed; a program ending exactly at the
requested step count reports `paused`, so advance by one more step to
observe completion), `state`, `error`, `stateToken`,
`stateTokenUnavailableReason`, and `warnings` (disabled host-access
instructions that reflected; see "Disabled host access").

`state` reports the last completed step, the instruction pointers in
execution order (`id`, position — at a paused boundary, where the
instruction pointer sits after the completed step, before advancing
to the next cell — delta, storage offset, string mode, `isStopped`,
active `MODE` modes, the stack stack as nested arrays — bottom stack
first, each stack bottom element first — and loaded semantics
letters), the steps currently waiting for input
(`state.waitingForInput`), and the funge-space cells that differ from
the initial parsed source. Reporting is bounded: at most 256
instruction pointers, 32 stacks per instruction pointer, 256 elements
per stack, and 256 changed cells, with totals
(`instructionPointerCount`, `stackDepths`/`stackCount`,
`spaceChangeCount`) and `stackTruncated` reporting what was omitted.
The result also carries `fingerprintState` and
`fingerprintStateUnavailable`, as described below.

The same host-access gates, fingerprint allowlist, and fixed resource
limits as `funge_run` apply.

### Fingerprint state

Both tools exchange stateful-fingerprint state (HRTI, ICAL, REFC, SUBR,
TIME, and TURT where enabled) as a JSON object mapping handprint names
to strings — the same shape the CLI reads/writes with
`--fingerprint-state` / `--dump-fingerprint-state`:

- The result's `fingerprintState` holds the state captured at the stop
  point. A missing key means the fingerprint has no state (stateless,
  or nothing recorded yet). Fingerprints that decline capture — for
  example FILE/SOCK holding open handles/sockets, which are never
  serialized — are listed in `fingerprintStateUnavailable` with the
  handprint and reason instead of being silently omitted.
- Passing `fingerprintState` restores that state before execution,
  overriding any fingerprint state inside a resumed token. Keys must
  name enabled fingerprints that support state capture; values are
  validated (shape and fingerprint-side ranges) and capped at 64
  entries and 1,000,000 characters per value and in total, with
  violations reported as `invalid_request`.
- Values are fingerprint-defined strings when the fingerprint
  implements `IFingerprintStateText`; otherwise the host converts the
  fingerprint's integer state entries generically as
  `v1:<key>=<value>,<value>;<key>=...` (for example HRTI's mark age is
  `v1:0=<microseconds>`). The state token's internal entry-list format
  is unchanged.

## Target Frameworks

`net11.0`

## See also

- [Esolang.Funge](https://github.com/Esolang-NET/Funge) — parser, processor, source generator, and the `dotnet-funge` CLI.

<!-- Release note: .mcp/server.json hardcodes the package version (two places);
     update it together with Directory.Build.props on every version bump. -->
