# Esolang.Funge.Generator

Roslyn source generator that compiles [Funge-98](https://github.com/catseye/Funge-98/blob/master/doc/funge98.markdown) programs into C# partial methods at build time.

> **Version note:** This README describes **4.1.2**. The fingerprint descriptor /
> parameter-injection form below is a 4.0.0 feature and is not available in 3.2.2.

## Overview

Add `[GenerateFungeMethod]` to a `partial` method declaration.  
The generator reads the Funge-98 source (from a file or inline) and emits a complete C# implementation.

### Supported return types

| Return type | Description |
| --- | --- |
| `void` | Run to completion; discard output |
| `int` | Return program exit code (`q` pops stack top, otherwise `0`) |
| `string` | Collect all output and return as a string |
| `string?` | Collect all output and return as a string (nullable form of `string`) |
| `Task` | Async run; discard output |
| `Task<int>` | Async run; return program exit code |
| `Task<string>` | Async run; return output string |
| `Task<string?>` | Async run; return output string (nullable form of `Task<string>`) |
| `ValueTask` | Async run; discard output |
| `ValueTask<int>` | Async run; return program exit code |
| `ValueTask<string>` | Async run; return output string |
| `ValueTask<string?>` | Async run; return output string (nullable form of `ValueTask<string>`) |
| `IEnumerable<byte>` | Yield output bytes synchronously |
| `IAsyncEnumerable<byte>` | Yield output bytes asynchronously |

### Supported parameter types

| Parameter type | Role |
| --- | --- |
| `string` / `string?` | Input fed to the program (`&` / `~`); a `null` `string?` argument is empty input |
| `string[]` or `IEnumerable<string>` | Command-line arguments or environment variables. The generator binds these by both type and name heuristics: parameter names containing `arg` map to command-line arguments, and names containing `env` map to environment variables. Reported by `y`. |
| `System.IO.TextReader` | Input reader |
| `System.IO.Pipelines.PipeReader` | Input as pipe |
| `System.IO.TextWriter` | Explicit output sink for methods that do not return output text/bytes (including `void`, `int`, `Task`, `Task<int>`, `ValueTask`, `ValueTask<int>`) |
| `System.IO.Pipelines.PipeWriter` | Explicit pipe output sink for methods that do not return output text/bytes (including `void`, `int`, `Task`, `Task<int>`, `ValueTask`, `ValueTask<int>`) |
| `CancellationToken` | Cancellation (any signature, synchronous or async; see the trust-boundary notes below) |
| `Microsoft.Extensions.Logging.ILogger` / `ILogger<T>` | Optional logger for the generated runtime trace (see Logger Support below); nullable forms (`ILogger?` / `ILogger<T>?`) are also accepted |

Input (`string`, `TextReader`, `PipeReader`) and output-sink
(`TextWriter` / `PipeWriter`) parameters may also be declared in nullable
form (`string?`, `TextReader?`, `PipeWriter?`, and so on; `string?` input
was added after 4.1.2 and is not yet released). Passing an actual `null` string is empty
input, and an actual `null` reader/writer is treated as `TextReader.Null` /
`TextWriter.Null` (input reads as EOF, output is discarded). A scalar
`string?` is always the input, even when named `args` or `envs`: the
args/envs heuristic only matches the `string[]` / `IEnumerable<string>`
containers. Declaring two input parameters (for example `string` plus
`string?`, or two `string?`) is reported as FG0006. A `string[]` /
`IEnumerable<string>` parameter whose name contains neither `arg` nor
`env` is not bound and is reported as an unsupported parameter (FG0003),
as is any other parameter type (for example `byte[]`).

## Installation

```bash
dotnet add package Esolang.Funge.Generator
```

## Usage

### File-based

Add `.b98` files to your project using the `FungeSource` item group:

```xml
<ItemGroup>
  <FungeSource Include="Programs\*.b98" />
</ItemGroup>
```

Then call the generated methods from top-level statements and declare the
partial methods on a `static partial class Program`, which merges with the
compiler-generated partial `Program` class that hosts the top-level
statements:

```csharp
using Esolang.Funge;

Console.WriteLine(Program.HelloWorld());

static partial class Program
{
    // Returns the program output as a string
    [GenerateFungeMethod("Programs/hello.b98")]
    public static partial string HelloWorld();

    // With custom arguments and environment variables (reported by 'y' instruction).
    // Parameter names matter here: names containing 'arg' bind as args, and names containing 'env' bind as envs.
    [GenerateFungeMethod("Programs/sysinfo.b98")]
    public static partial int RunWithArgs(string[] args, string[] envs);

    // Async variant
    [GenerateFungeMethod("Programs/hello.b98")]
    public static partial Task<string> HelloWorldAsync(CancellationToken cancellationToken = default);

    // With explicit TextWriter output
    [GenerateFungeMethod("Programs/hello.b98")]
    public static partial void HelloWorldWriter(System.IO.TextWriter output);

    // Exit code return can be combined with explicit output
    [GenerateFungeMethod("Programs/hello.b98")]
    public static partial Task<int> HelloWorldExitCodeAsync(System.IO.Pipelines.PipeWriter output, CancellationToken cancellationToken = default);

    // With string input
    [GenerateFungeMethod("Programs/echo.b98")]
    public static partial string Echo(string input);
}
```

### Inline source

Funge-98 code can be embedded directly as a string literal using `InlineSource`—no `.b98` file needed:

```csharp
using Esolang.Funge;

Console.WriteLine(Program.HelloWorldInline());

static partial class Program
{
    [GenerateFungeMethod(InlineSource = "64+\"!dlroW ,olleH\">:#,_@")]
    public static partial string HelloWorldInline();
}
```

## 3D (Trefunge) support

The generator fully supports 3D Funge-98 (Trefunge) programs.  
Within a source file, the form-feed character (`\f`, U+000C) separates Z-layers.

```.b98
# Layer Z=0 — jump into layer Z=1
l
```

### (form-feed character here separates layers)

```.b98
# Layer Z=1 — runs the Hello World program
>64+"!dlroW ,olleH">:#,_@
```

**3D direction instructions:**

| Instruction | Description |
| --- | --- |
| `h` | Set delta to High `(0, 0, −1)` |
| `l` | Set delta to Low `(0, 0, +1)` |
| `m` | Pop value; zero → Low, non-zero → High |

The generated runtime automatically handles XYZ coordinates, Z-axis wrapping, and 3D `g`/`p`/`x` operands.

## Logger Support

The generator automatically detects and injects logging support if an `ILogger` or `ILogger<T>` is available. It searches in the following order:

1. **Method Parameters**: If a parameter of type `ILogger` or `ILogger<T>` is declared, it is used directly.
2. **Class Fields**: If no method parameter is provided, the generator searches for a field of type `ILogger` or `ILogger<T>` within the containing class (including accessible fields in base classes).
3. **Primary Constructor Parameters**: If no method parameter or field is found and the generated method is an instance method, a primary constructor parameter of type `ILogger` or `ILogger<T>` on the containing class is used. Parameters of an ordinary (non-primary) constructor are not detected; assign such a logger to a field instead.

**Example:**
```csharp
using Esolang.Funge;
using Microsoft.Extensions.Logging;

// Logger detected as primary constructor parameter
public partial class MyPrograms(ILogger<MyPrograms> logger)
{
    [GenerateFungeMethod("Programs/hello.b98")]
    public partial void HelloWorld(); // 'logger' parameter will be used automatically
}
```

## Generated code

Generated declarations (the `GenerateFungeMethodAttribute` class, each generated partial method, and the `FungeRuntime` type with its nested types and methods) carry `[GeneratedCode("Esolang.Funge.Generator", "<version>")]`, where the version is the generator package version. Coverage and analysis tools that filter by attribute can therefore include or exclude the emitted code without relying on file-name patterns. Your partial containing type is not attributed.

## Declaring fingerprint instructions (`[FingerprintInstruction]`)

The same generator package also builds the `IFingerprint.Instructions`
dictionary for a fingerprint class, so handlers and their static metadata
(descriptors) cannot drift apart. Declare the class `partial`
(the standard fingerprints use `sealed partial class`; `sealed` is not required),
implement `IFingerprint` (`Handprint` only — `Instructions` is generated),
and mark one method per instruction letter with
`[FingerprintInstruction('A')]`. This needs a reference to
`Esolang.Funge.Abstractions` (for `IFingerprint` and the attribute) in
addition to this generator package:

```csharp
using Esolang.Funge;

public sealed partial class MyFingerprint : IFingerprint
{
    public int Handprint { get; } = FingerprintHandprint.Compute("MYFP");

    // No operands; the int result is pushed.
    [FingerprintInstruction('A', Description = "Pushes 42.")]
    static int PushAnswer() => 42;

    // Operands are popped in parameter order (here: b is the top
    // cell, then a); the result is pushed.
    [FingerprintInstruction('B', Description = "Pops b, pops a, pushes a - b.")]
    static int Subtract(int b, int a) => a - b;

    [FingerprintInstruction('C', Effects = FingerprintEffects.MayReflect,
        Description = "Reflects the instruction pointer.")]
    static void Reflect(IFungeExecutionContext ctx) => ctx.Reflect();
}
```

Parameter injection: each parameter declares one operand popped from the
stack, in parameter order. Recognized parameter types are `int` (one
cell), `VectorOperand` (one vector), `string` (one 0-terminated string,
0gnirts), `CountedCells` (a count cell followed by that many cells),
`WholeStack` (the whole top-of-stack-stack),
`IFungeExecutionContext` (the execution context; not an operand, may
appear in any position), and `CancellationToken` (the execution's
cancellation token; not an operand, may appear in any position, at
most once — a duplicate is FG0015). A handler that waits without
emitting I/O events should observe the token, directly or through
the token-taking `FungeIoContextExtensions` I/O overloads, so the
wait stops when the host cancels the execution; the generated
adapter is registered in the cancellation-aware handler shape
either way. Recognized return types are `void` and
`ValueTask` (no result), `int` (pushed), `VectorOperand` (pushed as a
vector), and `string` (pushed as a 0gnirts). Side effects that do not
appear in the signature — input, output, file system, reflection, and so
on — are declared with the attribute's `Effects`
(`FingerprintEffects` flags), and a human-readable explanation
(including stack usage) with its `Description`; the generator emits a
`FingerprintInstructionDescriptor` (operands in pop order, effects, and
description) for every instruction, so hosts can present the
fingerprint without running it (the `dotnet-funge fingerprints`
subcommand and the MCP `funge_fingerprints` tool are built on this).
Invalid letters, duplicates, unsupported signatures, and non-`partial`
or nested containing classes are reported as FG0013–FG0017, and a
missing `Description` as the Info diagnostic FG0023 (see Diagnostics).

The hand-written `FingerprintBuilder` registration remains available for
dynamic or third-party registration, including cancellation-aware
handler overloads (`Func<IFungeExecutionContext, CancellationToken,
ValueTask>` and the matching `Action` form, with or without a
descriptor); handlers added without a descriptor
get the conservative `FingerprintInstructionDescriptor.Unknown`. Of the
built-in fingerprint instructions, 322/322 declare descriptors and
319/322 use this parameter-injection form; the remaining three (FING)
register through `FingerprintBuilder` with explicit descriptors.

## Fingerprint autoload (`FungeAutoload`)

A fingerprint class that is public, non-generic, and declares a public
constant `NAME` (for example `public const string NAME = "MYFP";`, with
`Handprint` computed from it) also gets a generated assembly-level
`[assembly: FingerprintExport(typeof(MyFingerprint), "MYFP")]`
declaration, marking the host-access built-ins (`DIRF`, `EVAR`, `FILE`,
`SOCK`, `TURT`) with `RequiresHostAccess = true`. All 36 built-in
fingerprint packages carry such a declaration (hand-written for `FING`,
which declares its instructions through `FingerprintBuilder`, and for
`NULL` in `Esolang.Funge.Abstractions`). A fingerprint without a `NAME`
constant or without any `[FingerprintInstruction]` method declares the
attribute by hand instead; a hand-written declaration suppresses the
generated one for that type.

A consuming project opts in to compile-time autoload with the
`FungeAutoload` MSBuild property:

```xml
<PropertyGroup>
  <FungeAutoload>true</FungeAutoload>
  <!-- Optional: drop discovered names from both factories. -->
  <FungeAutoloadExclude>FILE;SOCK</FungeAutoloadExclude>
</PropertyGroup>
```

The generator then collects the `FingerprintExport` declarations from
the referenced assemblies (and hand-written ones in the consuming
assembly itself) — declaration-based discovery only, undeclared types
are never scanned for — and generates
`Esolang.Funge.Fingerprints.Autoload.AutoLoadFingerprintCollection` in
the consuming assembly: an `IReadOnlyList<IFingerprint>` +
`IDisposable` collection whose static `CreateAll()` /
`CreateSandboxSafe()` factories construct fresh instances on every
call (no shared instances, so fingerprint state cannot leak between
executions), with `CreateSandboxSafe()` excluding declarations marked
`RequiresHostAccess`. Dispose the collection after execution to
release members holding host resources (such as `FILE` or `SOCK`).
Use it directly as `FungeProcessorOptions.Fingerprints`, or from a
`FingerprintsProvider`:

```csharp
using Esolang.Funge.Fingerprints.Autoload;

public static IEnumerable<IFingerprint> GetFingerprints()
    => AutoLoadFingerprintCollection.CreateSandboxSafe();
```

The discovered set is reported as the Info diagnostic FG0024, so what
a transitive dependency brings in is visible instead of silent
(raise its severity with `dotnet_diagnostic.FG0024.severity` to
surface it in command-line build output); a
duplicate handprint is the compile-time error FG0025, an unusable
declaration (not an `IFingerprint`, abstract, generic, inaccessible,
or no accessible all-optional-parameter constructor) is FG0026, and a
`FungeAutoloadExclude` name that was not discovered is the warning
FG0027. Exclusion is applied before validation and the duplicate
check, so excluding a broken or duplicate declaration by name is a
working remedy. Autoload constructs fingerprints under their default
names only; renamed instances (for example `new FileFingerprint("FLE2")`)
are registered manually alongside it. Referencing this generator
without `FungeAutoload=true` generates no collection and registers
nothing. A fingerprint assembly referenced only under a non-`global`
extern alias is not supported: the generated factory names types
through `global::`, so reference fingerprint packages normally.

## Diagnostics

| ID | Severity | Description |
| --- | --- | --- |
| [FG0001](Rules/FG0001.md) | Error | `sourcePath` is empty and `InlineSource` is not set |
| [FG0002](Rules/FG0002.md) | Error | Unsupported return type |
| [FG0003](Rules/FG0003.md) | Error | Unsupported parameter type |
| [FG0004](Rules/FG0004.md) | Error | Source file not found in `AdditionalFiles` |
| [FG0005](Rules/FG0005.md) | Warning | C# language version is too low (requires ≥ C# 9) |
| [FG0006](Rules/FG0006.md) | Error | Duplicate input/output parameter |
| [FG0007](Rules/FG0007.md) | Error | Return type conflicts with explicit output parameter |
| [FG0008](Rules/FG0008.md) | Info | Program appears to use output (`.`/`,`) but no output parameter or output return type is declared (static best-effort scan; runtime throws if reached) |
| [FG0009](Rules/FG0009.md) | Info | Program appears to use input (`&`/`~`) but no input parameter is declared (static best-effort scan; runtime throws if reached) |
| [FG0010](Rules/FG0010.md) | Hidden | Input parameter declared but program never reads input |
| [FG0011](Rules/FG0011.md) | Error | Method must be partial |
| [FG0012](Rules/FG0012.md) | Error | `FingerprintsProvider` member not found or not a valid method/property returning `IEnumerable<IFingerprint>` |
| [FG0013](Rules/FG0013.md) | Error | `[FingerprintInstruction]` letter is not in `A`–`Z` |
| [FG0014](Rules/FG0014.md) | Error | Duplicate `[FingerprintInstruction]` letter in the same fingerprint class |
| [FG0015](Rules/FG0015.md) | Error | Unsupported fingerprint instruction signature (parameter/return type, by-reference or nullable parameter, generic method, or a containing type that is not a non-static, non-file class) |
| [FG0016](Rules/FG0016.md) | Error | Fingerprint class using `[FingerprintInstruction]` must be declared `partial` |
| [FG0017](Rules/FG0017.md) | Error | Fingerprint class using `[FingerprintInstruction]` must not be nested |
| [FG0018](Rules/FG0018.md) | Warning | Program appears to use fingerprint load/unload (`(` / `)`) but no `FingerprintsProvider` is specified (without one, load/unload only appear to succeed and `A`–`Z` always reflect) |
| [FG0019](Rules/FG0019.md) | Warning | Source path does not uniquely match an `AdditionalFiles` candidate (tied candidates, or only a file-name match for a directory-qualified path); the first candidate is used |
| [FG0020](Rules/FG0020.md) | Hidden | Output declared but program never writes output |
| [FG0021](Rules/FG0021.md) | Hidden | `args`/`envs` parameter declared but program never uses `y` |
| [FG0022](Rules/FG0022.md) | Hidden | `FingerprintsProvider` specified but program never loads/unloads a fingerprint |
| [FG0023](Rules/FG0023.md) | Info | `[FingerprintInstruction]` method declares no `Description`; hosts presenting the fingerprint have no explanation to show for that instruction |
| [FG0024](Rules/FG0024.md) | Info | Fingerprints discovered by autoload (`FungeAutoload=true`); lists the registered names and the host-access exclusions of `CreateSandboxSafe()` |
| [FG0025](Rules/FG0025.md) | Error | Duplicate fingerprint handprint in autoload |
| [FG0026](Rules/FG0026.md) | Error | Invalid fingerprint export declaration (cannot be constructed by autoload) |
| [FG0027](Rules/FG0027.md) | Warning | `FungeAutoloadExclude` names an undiscovered fingerprint |

## Funge-98 Compliance

The generated runtime (`FungeRuntime`) implements Funge-98 core execution including Trefunge 3D navigation (`h` / `l` / `m`),
concurrency (`t`), and stack stack operations (`{` / `}` / `u`). Fingerprints dispatch when instances are supplied
through `FingerprintsProvider` (see below); without a provider, `(` / `)` are stubs that only appear to succeed and `A`–`Z` reflect, which FG0018 warns about when the program uses `(` or `)`.

| Category | Instructions | Status |
| --- | --- | --- |
| Stack | `0`–`9` `a`–`f` `:` `$` `\` `n` | ✅ |
| Arithmetic | `+` `-` `*` `/` `%` | ✅ |
| Comparison | `` ` `` `!` | ✅ |
| Direction | `>` `<` `^` `v` `h` `l` `?` `[` `]` `r` `x` `m` `w` | ✅ |
| Branching | `_` `\|` | ✅ |
| Movement | `#` `;` `j` | ✅ |
| String / char | `"` `'` `s` | ✅ (stringmode contiguous spaces are SGML-style) |
| Storage (self-modifying) | `g` `p` (with storage offset) | ✅ |
| I/O | `.` `,` `&` `~` | ✅ |
| Misc | `z` `@` | ✅ |
| Exit code | `q` | ✅ pops stack top and returns it as method exit code (`@` returns `0`) |
| Iteration | `k` | ✅ |
| Concurrency | `t` | ✅ |
| Stack stack | `{` `}` `u` | ✅ |
| System info | `y` | ✅ |
| File I/O | `i` `o` | ✅ |
| System exec | `=` | ✅ |
| Fingerprint load/unload | `(` `)` | ✅ With `FingerprintsProvider`; ⚠️ stub without one |
| Fingerprint instructions | `A`–`Z` | ✅ Dispatched when loaded; reflects otherwise |
| 3D (Trefunge) | `h` `l` `m` | ✅ |
| ND-generalized space | dimensions > 3 | ❌ not implemented |

### Fingerprint support detail

Supply fingerprint instances at runtime through the attribute's
`FingerprintsProvider` field, naming a method or property on the
containing type that returns `IEnumerable<IFingerprint>`:

```csharp
using Esolang.Funge;
using Esolang.Funge.Fingerprints.Mode; // Esolang.Funge.Fingerprints.Mode package

static partial class Program
{
    public static IEnumerable<IFingerprint> GetFingerprints()
        => [new ModeFingerprint()];

    [GenerateFungeMethod(InlineSource = "\"EDOM\"4($$123Q...@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string QueueMode();
}
```

| Instruction | With provider | Without provider |
| --- | --- | --- |
| `(` Load Fingerprint | Loads semantics from the supplied instances by handprint. | ⚠️ Stub: pops count `n`, discards `n` chars; pushes fingerprint ID `0` and success flag `1`. |
| `)` Unload Fingerprint | Unloads semantics. | ⚠️ Stub: pops count `n`, discards `n` chars; pushes fingerprint ID `0` and success flag `1`. |
| `A`–`Z` Fingerprint Instructions | Dispatched to loaded semantics; reflects when nothing is loaded for the letter. | ❌ Always reflects. |

### Trust boundary: what the generated runtime deliberately does not do

A generated method embeds a program the developer chose at compile
time, so its trust boundary differs from hosts that run other
people's programs (the MCP server) or arbitrary files (the CLI step
tooling). By design, the generated runtime has **none** of the
Processor/MCP execution controls, and this is specification, not an
omission to be filled in later:

- **No capability gates.** `=` (system execution) and `i` / `o`
  (file input/output) are always enabled and call `Process` / `File`
  directly; the `y` capability flags always advertise them
  (`0x0F`). There is no equivalent of
  `FungeProcessorOptions.EnableSystemExecution` /
  `EnableFileInput` / `EnableFileOutput`. Do not embed a program you
  do not trust, and do not feed it untrusted input that can steer it
  into `=` / `i` / `o` — use `Esolang.Funge.Processor` with gates
  disabled, or the MCP server, for that.
- **No resource limits.** Stack cells, funge-space cells, live
  instruction pointers, and cells per instruction are unbounded
  (no equivalents of the Processor `Max*` options).
- **No step counting, step limit, or step events.** There is no
  `MaxSteps`, no `StepEvent` / `LastStep` / `WaitingForInput`
  observation, and no way to pause at a step boundary; the only
  observation hook is the optional `ILogger` trace. An infinite
  loop is a bug in your own embedded program, debugged as such.
  A declared `CancellationToken` parameter is honored on
  synchronous and async signatures alike: the generated runtime
  checks it once per instruction-pointer round
  (`ThrowIfCancellationRequested`), so a pure computation loop
  stops too, not only I/O awaits. A single long-running
  instruction (for example `k` with an astronomical count) is
  not interrupted until it returns to the round loop.
- **No state capture or state tokens.** Execution state lives in
  local variables and cannot be captured, serialized, or resumed;
  generated methods neither issue nor accept the base58 state
  tokens the CLI and MCP exchange, and fingerprint state cannot be
  injected or dumped through a generated method. Use the CLI
  (`dotnet-funge step`, `--state`, `--fingerprint-state`) or MCP
  (`funge_step` / `funge_run`) for resumable execution.

Known semantic differences from `Esolang.Funge.Processor` that
follow from the generated runtime's shape:

- **Space bounds are fixed at the initial program bounds.**
  Instruction pointers wrap inside the initially embedded
  rectangle; `p` / `i` writes outside it do not expand the
  least-space bounds the way the Processor's space does, so
  wrapping and `y` least-point reporting can differ for
  self-modifying programs that grow the space.
- **`y` flags are always `0x0F`** (concurrency, file input, file
  output, and system execution all advertised), matching the
  always-enabled gates above; the Processor reflects its gate
  options in the flags. Arguments/environment reported by `y` come
  from the generated method's parameters, or the host process when
  no such parameter is declared.
- **Child instruction pointer IDs are the live IP count at split
  time** (`t`), so an ID can be reused after another IP terminates;
  Processor IDs are unique and monotonic within an execution.
  Per-IP fingerprint state keyed by ID can therefore collide in
  generated code in split/terminate patterns where the Processor
  would not.

## References

- [Funge-98 Specification](https://codeberg.org/catseye/Funge-98/src/branch/master/doc/funge98.markdown) — Chris Pressey, Cat's Eye Technologies
- [Funge-98 — Esolangs Wiki](https://esolangs.org/wiki/Funge-98)
- [Mycology — Funge-98 compliance test suite](https://github.com/Deewiant/Mycology)

## Target Frameworks

Generator: `netstandard2.0`  
Consumer projects using `[GenerateFungeMethod]`: `net10.0` · `net11.0`  
Consumer projects using only `[FingerprintInstruction]` (with
`Esolang.Funge.Abstractions`): `netstandard2.0` · `netstandard2.1` ·
`net10.0` · `net11.0`, matching the fingerprint packages
