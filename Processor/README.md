# Esolang.Funge.Processor

Execution engine for [Funge-98](https://github.com/catseye/Funge-98/blob/master/doc/funge98.markdown) programs.

## Overview

`FungeProcessor` executes a `FungeSpace` loaded by `Esolang.Funge.Parser`.  
It implements the full Funge-98 core instruction set including concurrent Instruction Pointers.

### Supported instructions

| Category | Instructions |
|---|---|
| Stack | `0`–`9` `a`–`f` (push), `:` (dup), `$` (pop), `\` (swap), `n` (clear) |
| Arithmetic | `+` `-` `*` `/` `%` |
| Comparison | `` ` `` `!` |
| Direction | `>` `<` `^` `v` `h` `l` `?` `[` `]` `r` `x` `m` |
| Movement | `#` (trampoline), `;` (jump over), `j` (jump forward) |
| String mode | `"` |
| Branching | `_` `|` `w` |
| I/O | `.` `,` `&` `~` |
| Storage | `p` (put), `g` (get) |
| Reflection | `k` (iterate) |
| Concurrency | `t` (split IP) |
| Stack stack | `{` `}` `u` |
| Misc | `z` (no-op), `q` (quit) |
| Reflected | `(` `)` (fingerprints not implemented) |

## Funge-98 Compliance

Targets **Funge-98** with 3D navigation (`h`/`l`/`m`). Fingerprint extensions are intentionally out of scope.

| Category | Instructions | Status |
|---|---|---|
| Stack | `0`–`9` `a`–`f` `:` `$` `\` `n` | ✅ |
| Arithmetic | `+` `-` `*` `/` `%` | ✅ |
| Comparison | `` ` `` `!` | ✅ |
| Direction (cardinal) | `>` `<` `^` `v` `?` | ✅ |
| Direction (Funge-98) | `[` `]` `r` `x` `w` | ✅ |
| Branching | `_` `\|` | ✅ |
| Movement | `#` `;` `j` | ✅ |
| Iteration | `k` | ✅ |
| String / char | `"` `'` `s` | ✅ |
| Storage (self-modifying) | `g` `p` (with storage offset) | ✅ |
| I/O | `.` `,` `&` `~` | ✅ |
| Concurrency | `t` | ✅ |
| Stack stack | `{` `}` `u` | ✅ |
| System info | `y` | ✅ |
| Misc | `z` `@` `q` | ✅ |
| File I/O | `i` `o` | ✅ |
| System exec | `=` | ✅ |
| Fingerprint load/unload | `(` `)` | ⚠️ Stub (see below) |
| Fingerprint instructions | `A`–`Z` | ❌ Always reflects |
| 3D (Trefunge) | `h` `l` `m` | ✅ |

### Fingerprint support detail

| Instruction | Status | Behaviour |
| --- | --- | --- |
| `(` Load Fingerprint | ⚠️ Stub | Pops count `n`, discards `n` chars; pushes fingerprint ID `0` and success flag `1`. No dispatch table is registered. |
| `)` Unload Fingerprint | ⚠️ Stub | Pops count `n`, discards `n` chars; pushes fingerprint ID `0` and success flag `1`. No dispatch table is modified. |
| `A`–`Z` Fingerprint Instructions | ❌ Reflects | Always reverses delta. No fingerprint dispatch table is maintained. |

## Installation

```
dotnet add package Esolang.Funge.Processor
```

## Usage

```csharp
using Esolang.Funge.Parser;
using Esolang.Funge.Processor;

var space = FungeParser.ParseFile("hello.b98");
var proc = new FungeProcessor(space);
int exitCode = await proc.RunToEndAsync();
```

`FungeProcessor` executes programs via an event stream. You can run it to completion using `RunToEndAsync()` (or the synchronous `Run()`), which defaults to `Console.In` / `Console.Out`.  
For fine-grained control, use `RunAsyncEnumerable()` to handle I/O events manually.

`Run()` and `RunToEndAsync()` accept optional `TextReader` and `TextWriter` arguments, and an optional `CancellationToken`. They return the exit code set by `q` (0 if not used).

## Steps and step events

`FungeContext` carries the program space, `FungeProcessorOptions`, an
optional step limit, and run results. `FungeProcessor` takes a context as
its primary constructor; the space-based constructors remain and expose
their context through `FungeProcessor.Context`.

```csharp
var context = new FungeContext(space, options) { MaxSteps = 1_000_000 };
var proc = new FungeProcessor(context);
await foreach (var ev in proc.RunAsyncEnumerable(emitStepEvents: true))
{
    if (ev is IOEvent.StepEvent step)
        Console.WriteLine($"{step.Steps}: {context.LastStep}");
}
Console.WriteLine(context.Steps);
```

One step is one instruction execution by one instruction pointer, totaled
over all instruction pointers: a fingerprint call counts as one step, `k`
operand executions count in addition to `k` itself, and string-mode/space
cells count (a contiguous whitespace run in string mode collapses
SGML-style into one step) while cells skipped by `#`/`;`/`j`, fetched by
`'`, stored over by `s`, or skipped as a `0k` operand do not. Exceeding
`MaxSteps` throws `FungeStepLimitException` before the exceeding
instruction runs. `Steps` counts completed steps. Step content is on the
context (`LastStep`), not on the step event. A step that may wait for
input is published on `WaitingForInput` before it runs (for fingerprint
instructions, from the declared descriptor ahead of dispatch) and cleared
when it completes; unanswered input still reflects, and suspend/resume is
not yet supported. One context must not be shared by concurrent runs.

## References

- [Funge-98 Specification](https://codeberg.org/catseye/Funge-98/src/branch/master/doc/funge98.markdown) — Chris Pressey, Cat's Eye Technologies
- [Funge-98 — Esolangs Wiki](https://esolangs.org/wiki/Funge-98)
- [Mycology — Funge-98 compliance test suite](https://github.com/Deewiant/Mycology)

## Target Frameworks

`net10.0` · `net11.0`

AOT / trimming compatible.

## Execution state capture/restore

`FungeProcessor.TryCaptureExecutionState` captures the complete resumable state (`FungeExecutionState`: instruction pointers, stack stacks, loaded semantics, funge-space changes, fingerprint-internal state, random seed + consumed draws) at a step boundary, and `RestoreExecutionState` continues a fresh processor from it — the mechanism behind the MCP `funge_step`/`funge_run` state tokens. Enable `FungeProcessorOptions.EnableExecutionStateCapture` to also capture at the input event of an instruction that may wait for input and after a `MaxSteps` stop at a step boundary (a limit stop inside nested `k` iteration declines). This is separate from the bounded display snapshot `FungeContext.CaptureState`.

`FungeStateTokenCodec` serializes a captured state (plus the source or its hash, enabled fingerprint names, cumulative steps/input consumption, the input-closed declaration, and the host-access gates — never environment variables or arguments) to an opaque base58 state token and back — the format the MCP `funge_step` and `funge_run` tools issue — so any host can suspend an execution and resume it later, possibly in another process, from the same token.
