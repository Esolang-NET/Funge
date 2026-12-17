# Esolang.Funge.Abstractions

Shared abstractions and built-in fingerprint implementations for [Funge-98](https://github.com/catseye/Funge-98/blob/master/doc/funge98.markdown).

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
| `FingerprintInstructionDefinition` | Handler plus static descriptor (operands/effects) |
| `FingerprintInstructionAttribute` | Declares a handler method for source generation (parameter injection) |
| `FingerprintHandprint` | Utility to compute a handprint integer from a 4-letter name |
| `FingerprintBuilder` | Fluent builder for `IReadOnlyDictionary<char, FingerprintInstructionDefinition>` |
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

```csharp
using Esolang.Funge;

public sealed class MyFingerprint : IFingerprint
{
    public static readonly MyFingerprint Instance = new();

    // "MYFP" → 0x4D594650
    public int Handprint { get; } = FingerprintHandprint.Compute("MYFP");

    public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions { get; } =
        new FingerprintBuilder()
            .Add('A', static ctx => ctx.Push(42))
            .Add('B', static ctx => ctx.Reflect())
            // ...
            .BuildInstructions();
}
```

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

`netstandard2.0` · `netstandard2.1` · `net10.0`

AOT / trimming compatible.
