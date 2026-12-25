# Esolang.Funge.Abstractions

Shared abstractions and built-in fingerprint implementations for [Funge-98](https://github.com/catseye/Funge-98/blob/master/doc/funge98.markdown).

> **Version note:** This README describes **4.3.0**. The fingerprint descriptor /
> parameter-injection form and the state-capture capabilities are 4.0.0 features
> and are not available in 3.2.2.

## Overview

This package provides the interfaces and types needed to implement custom Funge-98 fingerprints,
and ships a set of standard fingerprints that have no external dependencies.

### Core types

| Type | Description |
|---|---|
| `IFingerprint` | Interface for fingerprint implementations |
| `IFungeExecutionContext` | Execution context passed to each fingerprint instruction |
| `IFungeRandomContext` | Optional capability exposing the runtime shared random-number source |
| `IFungeStackContext` | Optional capability exposing the current top-stack depth |
| `FingerprintInstructionDefinition` | Handler plus static descriptor (operands/effects/description) |
| `FingerprintInstructionAttribute` | Declares a handler method for source generation (parameter injection) |
| `FingerprintHandprint` | Utility to compute a handprint integer from a 4-letter name |
| `FingerprintBuilder` | Fluent builder for `IReadOnlyDictionary<char, FingerprintInstructionDefinition>` |
| `IFungeCancellableInputContext` / `IFungeCancellableOutputContext` | Optional capabilities whose I/O waits observe a `CancellationToken` |
| `FungeIoContextExtensions` | Token-taking I/O overloads; dispatch to the cancellable capability when present, otherwise race the token-less wait against the token |
| `NullFingerprint` | Built-in `NULL` fingerprint (all 26 instructions reflect) |
| `IFingerprintStateCapture` | Optional capability to capture/restore fingerprint-internal state as integer entries (for resumable execution states); fingerprints holding live resources (open files/sockets) decline capture |
| `IFingerprintStateText` | Optional capability (extends `IFingerprintStateCapture`) to capture/restore fingerprint state as a fingerprint-defined string for the CLI/MCP `fingerprintState` dictionary; hosts otherwise convert the entry list generically (`v1:<key>=<values>;...`) |

## Built-in Fingerprints

| Fingerprint | Handprint | `A`–`Z` behaviour |
|---|---|---|
| `NULL` | `0x4E554C4C` | All 26 instructions reflect the IP |

## Installation

```bash
dotnet add package Esolang.Funge.Abstractions
```

## Usage

### Using the built-in NULL fingerprint

```csharp
using Esolang.Funge;

// Singleton — no allocation needed
IFingerprint nullFp = NullFingerprint.Instance;
```

### Implementing a custom fingerprint

Declare handlers with `[FingerprintInstruction]` on a `partial class`
(the standard fingerprints use `sealed partial class`; `sealed` is not required)
(parameter injection: parameters declare operands popped in parameter order,
the return value is pushed, `Effects` declares side effects, and
`Description` carries a human-readable explanation including stack
usage into the descriptor). The
`Esolang.Funge.Generator` package then generates the `Instructions`
dictionary, including a `FingerprintInstructionDescriptor` per instruction,
so this form needs that package referenced as well:

```csharp
using Esolang.Funge;

public sealed partial class MyFingerprint : IFingerprint
{
    // "MYFP" → 0x4D594650
    public int Handprint { get; } = FingerprintHandprint.Compute("MYFP");

    [FingerprintInstruction('A', Description = "Pushes 42.")]
    static int PushAnswer() => 42;

    [FingerprintInstruction('B', Effects = FingerprintEffects.MayReflect,
        Description = "Reflects the instruction pointer.")]
    static void Reflect(IFungeExecutionContext ctx) => ctx.Reflect();
}
```

Of the built-in fingerprint instructions, 322/322 declare descriptors and
319/322 use this parameter-injection form (the remaining three are FING).
A handler may also declare a `CancellationToken` parameter (not an
operand, at most once) to observe host cancellation while waiting
without emitting I/O events; the token-taking
`FungeIoContextExtensions` overloads do the same for input/output
waits. The hand-written `FingerprintBuilder` registration remains
available for dynamic or third-party registration, including
cancellation-aware handler overloads; handlers added without a
descriptor get the conservative
`FingerprintInstructionDescriptor.Unknown`. See the
[Generator README](https://github.com/Esolang-NET/Funge/blob/main/Generator/README.md) for the recognized parameter and
return types and diagnostics FG0013–FG0017 and FG0023.

### Registering with the Generator

```csharp
using Esolang.Funge;

Console.WriteLine(Program.Run());

static partial class Program
{
    [GenerateFungeMethod("program.b98", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string Run();

    static IEnumerable<IFingerprint> GetFingerprints()
        => [NullFingerprint.Instance];
}
```

## Target Frameworks

`netstandard2.0` · `netstandard2.1` · `net10.0` · `net11.0`

AOT / trimming compatible.
