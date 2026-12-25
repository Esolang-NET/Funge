# Esolang.Funge.Processor

Execution engine for [Funge-98](https://github.com/catseye/Funge-98/blob/master/doc/funge98.markdown) programs.

> **Version note:** This README describes **4.2.0**. Step execution, state tokens, and the
> fingerprint descriptor / parameter-injection form are 4.0.0 features and are not available in 3.2.2.

## Overview

`FungeProcessor` executes a `FungeSpace` loaded by `Esolang.Funge.Parser`.
It implements the full Funge-98 core instruction set including concurrent Instruction Pointers,
and dispatches fingerprint instructions (`A`–`Z`) to fingerprint implementations supplied
through `FungeProcessorOptions.Fingerprints` (see below).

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
| Misc | `z` (no-op), `q` (quit), `@` (stop) |
| Fingerprints | `(` (load), `)` (unload), `A`–`Z` (dispatch to loaded semantics; reflect when nothing is loaded) |

## Funge-98 Compliance

Targets **Funge-98** with 3D navigation (`h`/`l`/`m`), including fingerprint
load/unload and dispatch when fingerprint implementations are registered.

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
| File I/O | `i` `o` | ✅ (gateable via `FungeProcessorOptions.EnableFileInput` / `EnableFileOutput`) |
| System exec | `=` | ✅ (gateable via `FungeProcessorOptions.EnableSystemExecution`) |
| Fingerprint load/unload | `(` `)` | ✅ |
| Fingerprint instructions | `A`–`Z` | ✅ Dispatched when loaded; reflects otherwise |
| 3D (Trefunge) | `h` `l` `m` | ✅ |

### Fingerprint support detail

Fingerprint implementations are not bundled with this package; register the ones
the program may load through `FungeProcessorOptions.Fingerprints`. The individual
`Esolang.Funge.Fingerprints.*` packages provide the standard fingerprints, and the
`Esolang.Funge.Fingerprints` meta-package bundles all of them
(`StandardFingerprints.CreateAll()` / `CreateSandboxSafe()`).

| Instruction | Behaviour |
| --- | --- |
| `(` Load Fingerprint | Pops a count and that many characters forming the fingerprint name, looks the handprint up among the registered fingerprints, and on success pushes the semantics of each declared instruction letter onto that letter's semantics stack, then pushes the fingerprint ID and a success flag (`1`). When no registered fingerprint matches, it reflects. |
| `)` Unload Fingerprint | Pops a count and that many characters forming the fingerprint name and, when a matching fingerprint is registered, pops one semantics entry from each of its instruction letters, then pushes the fingerprint ID and a success flag (`1`). When no registered fingerprint matches, it reflects. |
| `A`–`Z` Fingerprint Instructions | Dispatched to the semantics currently loaded for the letter; reflects when nothing is loaded. Each loaded entry carries its handler plus a `FingerprintInstructionDescriptor` (declared operands and effects), so hosts can tell ahead of dispatch whether an instruction may wait for input. |

Of the built-in fingerprint instructions, 322/322 declare descriptors and
319/322 are declared in the parameter-injection form
(`[FingerprintInstruction]` on a `partial class` — the built-ins use
`sealed partial class`; see the
[Generator README](https://github.com/Esolang-NET/Funge/blob/main/Generator/README.md)). The remaining three (FING)
register through `FingerprintBuilder` with explicit descriptors.

## Installation

```bash
dotnet add package Esolang.Funge.Processor
```

## Usage

Execution is an event stream: `RunAsyncEnumerable()` yields I/O events
(`IOEvent`, from `Esolang.Processor`) for the host to answer, and ends with
an end event carrying the exit code. The same exit code is available as
`FungeContext.ExitCode` after the run.

```csharp
using Esolang.Funge.Parser;
using Esolang.Funge.Processor;
using Esolang.Processor;

var space = FungeParser.ParseFile("hello.b98");
var context = new FungeContext(space);
var processor = new FungeProcessor(context);

await foreach (var ioEvent in processor.RunAsyncEnumerable())
{
    switch (ioEvent)
    {
        case IOEvent.OutputCharEvent outputChar:
            Console.Write(outputChar.Output);
            break;
        case IOEvent.OutputIntEvent outputInt:
            Console.Write($"{outputInt.Output} ");
            break;
        case IOEvent.InputCharEvent inputChar:
            // Leave the event unanswered at end of input so the
            // instruction pointer reflects, as Funge-98 requires.
            if (Console.Read() is >= 0 and var ch)
                inputChar.Write((char)ch);
            break;
        case IOEvent.InputIntEvent inputInt:
            if (int.TryParse(Console.ReadLine(), out var value))
                inputInt.Write(value);
            break;
    }
}

Console.WriteLine(context.ExitCode);
```

An input event the host does not answer reflects the instruction pointer,
exactly as end-of-input does. `RunAsyncEnumerable` also accepts a
`CancellationToken`; cancellation yields a normal end event rather than
throwing. The space is executed in place (`p` rewrites mutate it), so a
fresh run needs a freshly parsed space.

To register fingerprints and set execution controls, pass
`FungeProcessorOptions` through the context (this example also needs the
`Esolang.Funge.Fingerprints.Mode` package):

```csharp
using Esolang.Funge.Fingerprints.Mode;
using Esolang.Funge.Parser;
using Esolang.Funge.Processor;

var space = FungeParser.ParseFile("program.b98");
var options = new FungeProcessorOptions
{
    Fingerprints = [new ModeFingerprint()],
    // Hosts running untrusted programs should also disable the
    // host-touching gates and set resource limits, for example:
    // EnableSystemExecution = false,
    // EnableFileInput = false,
    // EnableFileOutput = false,
    // MaxStackCells = 1_000_000,
    // A disabled instruction throws FungeInstructionDisabledException
    // by default; DisabledInstructionBehavior = Reflect instead
    // reflects it (the Funge-98 unimplemented behavior) and
    // OnInstructionDisabled notifies the host on every hit, in both
    // modes. The library gates default to enabled for compatibility;
    // the dotnet-funge CLI is stricter (opt-in --allow-* flags) and
    // MCP always disables them, both reflecting with a warning.
};
var processor = new FungeProcessor(new FungeContext(space, options));
```

The space-based constructors (`new FungeProcessor(space, options)` and the
parameter-based overload) remain available and expose their context through
`FungeProcessor.Context`.

## Steps and step events

`FungeContext` carries the program space, `FungeProcessorOptions`, an
optional step limit, and run results. `FungeProcessor` has a constructor
taking a context; the space-based constructors remain and expose
their context through `FungeProcessor.Context`.

```csharp
// space and options as in Usage above; IOEvent is in Esolang.Processor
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
when it completes; unanswered input still reflects. Suspending and
resuming execution is supported through execution-state capture and
state tokens (see below), not through the context alone. One context
must not be shared by concurrent runs.

## Execution state capture/restore

`FungeProcessor.TryCaptureExecutionState` captures the complete resumable state (`FungeExecutionState`: instruction pointers, stack stacks, loaded semantics, funge-space changes, fingerprint-internal state, random seed + consumed draws) at a step boundary, and `RestoreExecutionState` continues a fresh processor from it — the mechanism behind the MCP `funge_step`/`funge_run` state tokens. Enable `FungeProcessorOptions.EnableExecutionStateCapture` to also capture at the input event of an instruction that may wait for input and after a `MaxSteps` stop at a step boundary (a limit stop inside nested `k` iteration declines). This is separate from the bounded display snapshot `FungeContext.CaptureState`.

`FungeStateTokenCodec` serializes a captured state (plus the source or its hash, enabled fingerprint names, cumulative steps/input consumption, the input-closed declaration, and the host-access gates — never environment variables or arguments) to an opaque base58 state token and back — the format the MCP `funge_step` and `funge_run` tools issue — so any host can suspend an execution and resume it later, possibly in another process, from the same token.

## References

- [Funge-98 Specification](https://codeberg.org/catseye/Funge-98/src/branch/master/doc/funge98.markdown) — Chris Pressey, Cat's Eye Technologies
- [Funge-98 — Esolangs Wiki](https://esolangs.org/wiki/Funge-98)
- [Mycology — Funge-98 compliance test suite](https://github.com/Deewiant/Mycology)

## Target Frameworks

`net10.0` · `net11.0`

AOT / trimming compatible.
