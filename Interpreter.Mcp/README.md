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

## See also

- [Esolang.Funge](https://github.com/Esolang-NET/Funge) — parser, processor, source generator, and the `dotnet-funge` CLI.

<!-- Release note: .mcp/server.json hardcodes the package version (two places);
     update it together with Directory.Build.props on every version bump. -->
