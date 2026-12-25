# dotnet-funge

Command-line interpreter for [Funge-98](https://github.com/catseye/Funge-98/blob/master/doc/funge98.markdown) programs.

> **Version note:** This README describes **4.3.0**. The `step` subcommand and
> state-token acceptance are 4.0.0 features and are not available in 3.2.2.

## Installation

```bash
dotnet tool install -g dotnet-funge
```

## Usage

```bash
dotnet-funge --path <path>
```

| Option | Description |
| --- | --- |
| `--path`, `-p` | Path to a Funge-98 source file (`.b98`) |
| `--source`, `-s` | Inline Funge-98 source code (supports newlines) |

Specify exactly one of `--path` or `--source`.

### Example

```bash
dotnet-funge --path hello.b98
```

### Inline Source Example (PowerShell)

```powershell
$source = @'
v
>25*"!dlroW ,olleH",,,,@
'@
dotnet-funge --source $source
```

Standard input / output are connected to the running program (`~` / `&` for input, `,` / `.` for output).

The process exit code reflects the value passed to `q`; it is `0` if the program ends without `q`.
If execution is cancelled before or during startup, the CLI returns `0`.

Enable fingerprints individually, for example `--fingerprint-bool --fingerprint-hrti`.
`dotnet-funge fingerprints` lists every fingerprint that can be enabled (all 37)
with a summary and its instruction letters; `dotnet-funge fingerprints BOOL`
explains each instruction of one fingerprint (stack usage, declared operands,
and side effects), and `--json` prints the same catalog as JSON (the MCP
`funge_fingerprints` shape).
Unlike the MCP server, the CLI applies no fingerprint allowlist and no resource
limits, and `y` reports the real arguments and environment. The host-access
gates are opt-in per invocation, like fingerprints: `=` (system execution),
`i` (file input), and `o` (file output) are **disabled by default** and are
enabled individually with `--allow-system-execution`, `--allow-file-input`,
and `--allow-file-output`, or all together with `--allow-all` (which does not
enable fingerprints). A disabled instruction reflects — the Funge-98 behavior
for an unimplemented `=`, `i`, or `o` — without popping operands, and
warns once per gate on stderr, naming the flag that enables it; with
`step --json` the warning rides in the result's `warnings` field instead (the
same code/message shape as MCP). Programs can also detect the gates through
the `y` flags. The flags apply to the root command and `step` alike, for fresh
runs and state-token resumes; a token's stored gates never enable host access
by themselves. Gate flags alone do not switch a plain root run into the
bounded step/state mode: interactive console input/output stays connected
exactly as without them.

### Step execution and state tokens

`dotnet-funge step` executes up to a step count and reports the interpreter state,
with the same semantics as the MCP server's `funge_step`:

```bash
dotnet-funge step --path hello.b98 --steps 100
dotnet-funge step --source '12+.@' --steps 2 --json
dotnet-funge step --state <stateToken> --advance-steps 100
dotnet-funge --state <stateToken> --max-steps 100000
```

- `--steps N` is the cumulative total to reach (default 1000; `0` shows the initial
  state). A program ending exactly at `N` reports `paused`.
- `--input TEXT` supplies the input in full (`--input -` reads stdin to end);
  exhausting it stops with `waiting_input` unless `--input-closed` declares it
  complete, in which case reads past the end reflect. `--input -` does not imply
  `--input-closed`.
- Program output goes to stdout; the state display (status, instruction pointers,
  stack stacks, space changes, fingerprint state, and `stateToken`) goes to stderr.
  `--json` prints the same JSON shape as MCP `funge_step` (including `stateToken`)
  to stdout instead.
- `--state <token>` resumes a state token issued by `step`, a root `--max-steps`
  run, or MCP `funge_step` / `funge_run`; the source may then be omitted.
  `--advance-steps N` (step only) and `--max-steps N` (root only) bound the resumed
  execution. On the root command, `--state`, `--max-steps`, `--input`,
  `--input-closed`, `--timeout-ms`, `--max-output-bytes`, and the fingerprint-state
  options below switch from the interactive console run to this bounded mode, which
  prints a resumable `stateToken` to stderr on `step_limit` / `waiting_input` /
  boundary `timeout` stops.
- Gate handling differs by host on purpose: an issued token carries the gates
  the execution ran with as audit information (`gt`), but stored gates never
  enable host access on resume — the CLI takes its gates from the current
  invocation's `--allow-*` flags alone, and the MCP server rejects tokens
  carrying enabled gates. A CLI token issued without `--allow-*` flags carries
  no enabled gates and resumes in MCP; resuming a gates-enabled CLI token in
  the CLI needs the flags again, and an MCP-issued token resumed in the CLI
  runs with whatever gates the flags allow. (Fingerprints differ: a resumed
  token's enabled fingerprints are restored from the token, including
  host-access ones such as `FILE` in the CLI, so only resume tokens from
  sources you trust, or inspect them first with `dotnet-funge state`.)
- Exit codes: `completed` is the `q` value, `paused` / `step_limit` /
  `output_limit` are 0, `waiting_input` is 3, `timeout` is 124, and errors
  (including an invalid token; `invalid_request` with `--json`) are 1. A `q` value
  of 1, 3, or 124 collides with those codes and is reported as-is.
- `--timeout-ms N` and `--max-output-bytes N` bound the execution (defaults:
  none / unlimited).

### Inspecting a state token (`state`)

`dotnet-funge state <stateToken>` prints the token's contents as one
line of compact JSON and executes nothing — the same envelope as the
MCP `funge_state` tool. Keys are 1–2 characters and null/false/0
values are omitted (a missing key reads as the default): `v` format
version (1), `lg` language tag (3 for Funge), `sr` embedded source or
`sh` source hash (hex) for a hash-only token, `fp` the enabled
fingerprint names and `gt` the host-access gates in effect (`se`
system execution, `fi` file input, `fo` file output; only enabled
gates appear) — both always present as audit information — `st`
cumulative steps, `ic` input consumed, `cl` input closed, and `x` the
execution state (instruction pointers with stack stacks and loaded
semantics, changed funge-space cells `sc`, random seed/draws,
fingerprint-internal state `fs`). Changed cells are capped at 100,000
entries in the JSON, with `x.sct` reporting the total when truncated.
No host policy is applied when decoding: a token carrying enabled
gates or fingerprints the MCP server would reject still prints,
because seeing what a token carries is the point. A malformed,
foreign-language, or oversized token exits 1 with the reason on
stderr.

The reverse direction is CLI-only: `dotnet-funge state --from-json
<file>` (`-` reads stdin) turns a state JSON document — as printed
above, possibly edited — back into a state token on stdout. The
document must embed the source (`sr`): a hash-only document (`sh`
without `sr`), a truncated changed-cell list (`x.sct`), enabled
host-access gates (`gt`), fingerprints outside the sandbox-safe
allowlist (DIRF/EVAR/FILE/SOCK/TURT and unknown names, by name in `fp`
or by handprint in semantics/`fs`), and a completed state (`x.qt`, or
no live `x.ip`) are refused at encode time with the reason (and a
stable warning code) on stderr. The document is validated
structurally (unknown/duplicate keys, types, ranges, bounds and
changed cells against the embedded source, semantics resolving
against the enabled fingerprints) and the issued token is decoded
back and compared before it is handed out.

Fingerprint-internal state (`x.fs`) is the one lossy part: it is
shown when decoding (with a warning on stderr; the MCP `funge_state`
result carries the same warning in its `warnings` field), but the
normal reverse path does not restore it — the fingerprints stay
enabled and their state restarts empty, and `--from-json` warns that
it was dropped. `dotnet-funge state --from-json <file> --force` is
the escape hatch: it shape-validates `x.fs` against the fingerprint
instances and restores it, still with a warning. `--force` covers
nothing else: gates, non-allowlist fingerprints, `x.sct`, hash-only
and completed states are still refused, and structural validation
and the round-trip check still apply. MCP has no reverse tool and
never restores fingerprint state from JSON.

```bash
dotnet-funge state <stateToken>
# {"v":1,"lg":3,"sr":"12+.@","fp":[],"gt":{},"st":4,"x":{...}}
dotnet-funge state <stateToken> > state.json   # edit state.json
# (a token issued with --allow-* flags carries gt enabled: clear
#  it to {} first; the re-issued token then has gates disabled)
dotnet-funge state --from-json state.json      # prints a new token
dotnet-funge state --from-json state.json --force  # also restore x.fs
```

### Fingerprint state

Stateful fingerprints (HRTI, ICAL, REFC, SUBR, TIME, TURT) exchange state with the
host as a JSON object mapping handprint names to strings — the same
`fingerprintState` shape as MCP `funge_run` / `funge_step`:

```bash
dotnet-funge step --source '"ITRH"4(M@' --steps 9 --fingerprint-hrti   --dump-fingerprint-state state.json
dotnet-funge step --source '"ITRH"4(T.@' --steps 100 --fingerprint-hrti   --fingerprint-state state.json
```

`--fingerprint-state <path|->` restores state before execution (`-` reads stdin;
it cannot be combined with `--input -`), overriding any fingerprint state inside a
resumed token. `--dump-fingerprint-state <path|->` writes the captured state as
JSON (`-` writes to stdout after the program output; with `step --json` the
dictionary is already in the result). A missing key means the fingerprint has no
state. Fingerprints holding live resources (FILE/SOCK with open handles/sockets)
decline capture: they are omitted from the dump and reported separately as
unavailable with the reason, never silently dropped. Values are
fingerprint-defined strings when the fingerprint implements
`IFingerprintStateText`; otherwise the host converts the fingerprint's integer
state entries generically as `v1:<key>=<value>,<value>;<key>=...`.

## Funge-98 Compliance

Delegates execution to `Esolang.Funge.Processor`, including Trefunge 3D directions (`h`/`l`/`m`).  
For detailed processor-level behavior, refer to the processor package documentation.

| Area | Status |
| --- | --- |
| Core instruction set (stack, arithmetic, comparison, direction, I/O, storage, movement) | ✅ |
| Funge-98 extensions (`k` iterate, `t` concurrency, `{`/`}`/`u` stack stack) | ✅ |
| System info (`y`) | ✅ |
| Standard I/O (`&` `~` `,` `.`) connected to stdin / stdout | ✅ |
| Exit code via `q` | ✅ |
| Fingerprints (`(` `)` `A`–`Z`) | ✅ opt-in per fingerprint via `--fingerprint-<name>` switches (all 37, including `FILE`/`SOCK`) |
| File I/O (`i` `o`) | ✅ opt-in via `--allow-file-input` / `--allow-file-output` (reflect + warn by default) |
| System exec (`=`) | ✅ opt-in via `--allow-system-execution` (reflect + warn by default) |
| 3D / Trefunge (`h` `l` `m`) | ✅ |

## References

- [Funge-98 Specification](https://codeberg.org/catseye/Funge-98/src/branch/master/doc/funge98.markdown) — Chris Pressey, Cat's Eye Technologies
- [Funge-98 — Esolangs Wiki](https://esolangs.org/wiki/Funge-98)
- [Mycology — Funge-98 compliance test suite](https://github.com/Deewiant/Mycology)

## Target Frameworks

`net11.0`
