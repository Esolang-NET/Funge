# dotnet-funge-mcp

Model Context Protocol (MCP) server for Funge-98 programs, served over stdio.

<!-- mcp-name: io.github.Esolang-NET/funge-mcp -->

## Install

```bash
dotnet tool install -g dotnet-funge-mcp
```

Or run it without installing, via `dnx`:

```bash
dnx dotnet-funge-mcp --yes
```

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
| `funge_run` | Run a Funge-98 program once and return its output and exit code. |
| `funge_step` | Re-execute a Funge-98 program up to a total step count and return the interpreter state at that point. |

`funge_run` is one-shot: input is supplied up front and there is no session
state or interactive I/O. The source space is parsed fresh for every run, so
`p` rewrites do not persist between calls.

Input semantics follow the `dotnet-funge` console interpreter: character
input (`~`) consumes one character from `input`, integer input (`&`) consumes
one line and parses it as an integer, and reads past the end (or an
unparsable integer line) reflect. Integer output (`.`) is appended as decimal
digits followed by a space; character output (`,`) as-is. Character I/O is
BMP-only: characters outside the Basic Multilingual Plane do not round-trip.

### Disabled host access

The host-touching core instructions are disabled in this execution mode and
cannot be re-enabled by the client:

- `=` (system execution) and `i`/`o` (file access) fail with
  `runtime_error`; the error message states that the instruction is disabled
  in this mode.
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
or network I/O and are rejected with `invalid_request`.

| Parameter | Default | Server-side cap | Meaning |
| --- | --- | --- | --- |
| `source` | (required) | 1,000,000 characters | Funge-98 source text |
| `input` | none | 65,536 characters | Input text for character/integer input |
| `fingerprints` | none | sandbox-safe set only | Fingerprint names to enable |
| `timeoutMs` | 5,000 | 30,000 | Timeout in milliseconds, including source parsing |
| `maxOutputBytes` | 65,536 | 1,048,576 | Maximum output bytes returned (UTF-8 bytes) |
| `maxSteps` | 10,000,000 | 100,000,000 | Maximum executed steps (one step is one instruction execution by one instruction pointer, totaled over all instruction pointers; a fingerprint call is one step) |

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
check this field for the outcome), `outputText`, `exitCode` (the value
popped by `q`, or 0 when the program ends without `q`; null unless
completed), `truncated`, `error`, and `steps` (completed steps; equal to
the effective step limit on `step_limit`, except when the limit stops the
run inside nested `k` iteration).

### `funge_step`

`funge_step` is the debugging counterpart of `funge_run`. It is stateless:
every call re-executes the program from the beginning up to a total step
count (`steps`, default 1,000, capped at 100,000,000; `0` observes the
initial state) and returns the interpreter state at that point. Increase
`steps` to advance, decrease it to go back, and pass the full `input` text
on every call; `inputConsumed` reports how much of it was read. Programs
using nondeterministic instructions (such as `?`, `y`, and the `RAND`,
`TIME`, `DATE`, `HRTI`, and `TOYS` fingerprints) may take a different
path on each call, so the same
call can return different states — that is inherent to those instructions.

If the program needs more input than supplied, the result status is
`waiting_input` and the input instruction does not complete (it does not
reflect; effects it already applied, such as a fingerprint adapter
popping its operands, are visible in `state` even though the step is not
counted); append input and call again, or pass `inputClosed: true` to
declare the input complete, in which case reads past the end reflect as in
`funge_run`. An integer (`&`) or line (`BASE` `I` / `STRN` `I`) input
whose line is not yet newline-terminated also waits, unless `inputClosed`
declares it the final line.

| Parameter | Default | Server-side cap | Meaning |
| --- | --- | --- | --- |
| `source` | (required) | 1,000,000 characters | Funge-98 source text |
| `input` | none | 65,536 characters | Input text in full |
| `fingerprints` | none | sandbox-safe set only | Fingerprint names to enable |
| `steps` | 1,000 | 100,000,000 | Total step count to reach from the start |
| `inputClosed` | `false` | — | Declare the input complete (EOF reflects) |
| `timeoutMs` | 5,000 | 30,000 | Timeout in milliseconds, including source parsing |
| `maxOutputBytes` | 65,536 | 1,048,576 | Maximum output bytes returned (UTF-8 bytes) |

The structured result contains `status` (`paused` when the requested step
count was reached, `waiting_input`, `completed` when the program finished
before the requested count, `timeout`, `output_limit`,
`invalid_request`, or `runtime_error`), `outputText` (output of completed
steps from the start; output of a step that did not complete is not
included), `steps`, `requestedSteps`, `truncated`, `inputConsumed`,
`waitingForInput` (the awaited input kind — `char`, `int`, or `line` —
and the waiting instruction, when waiting), `exitCode` (null unless
completed; a program ending exactly at the requested step count reports
`paused`, so increase `steps` by one to observe completion), `state`, and
`error`.

`state` reports the last completed step, the instruction pointers in
execution order (`id`, position — at a paused boundary, where the
instruction pointer sits after the completed step, before advancing to
the next cell — delta, storage offset, string mode, `isStopped`, active
`MODE` modes, the stack stack as nested arrays — bottom stack first, each
stack bottom element first — and loaded semantics letters), the steps
currently waiting for input (`state.waitingForInput`), and the
funge-space cells that differ from the
initial parsed source. Reporting is bounded: at most 256 instruction
pointers, 32 stacks per instruction pointer, 256 elements per stack, and
256 changed cells, with totals (`instructionPointerCount`,
`stackDepths`/`stackCount`, `spaceChangeCount`) and `stackTruncated`
reporting what was omitted. The same host-access gates, fingerprint
allowlist, and fixed resource limits as `funge_run` apply.

## See also

- [Esolang.Funge](https://github.com/Esolang-NET/Funge) — parser, processor, source generator, and the `dotnet-funge` CLI.

<!-- Release note: .mcp/server.json hardcodes the package version (two places);
     update it together with Directory.Build.props on every version bump. -->
