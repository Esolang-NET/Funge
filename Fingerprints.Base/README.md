# Esolang.Funge.Fingerprints.Base

`BASE` fingerprint (handprint `0x42415345`) for [Funge-98](https://github.com/catseye/Funge-98/blob/master/doc/funge98.markdown).

## Overview

Provides numeric base conversion I/O instructions.

## Supported Instructions

| Instruction | Behaviour |
|---|---|
| `B` | Output the top stack value in binary. |
| `H` | Output the top stack value in hexadecimal. |
| `I` | Read one input line using the specified base and push the parsed value. |
| `N` | Output `n` in base `b`. |
| `O` | Output the top stack value in octal. |

`I` and `N` accept bases 2 through 36 (digits above 9 are `A`-`Z`) and reflect on a base outside that range; `I` also reflects at EOF and does not consume the input line when the base is invalid. Input digits are case-insensitive, and an unparseable line pushes `0`. Negative values use the two's-complement form in bases 2/8/16 and sign-magnitude in other bases.

## Installation

```bash
dotnet add package Esolang.Funge.Fingerprints.Base
```

## Usage

```csharp
using Esolang.Funge;
using Esolang.Funge.Fingerprints.Base;

Console.WriteLine(Program.Run());

static partial class Program
{
    [GenerateFungeMethod("program.b98", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string Run();

    static IEnumerable<IFingerprint> GetFingerprints()
        => [new BaseFingerprint()];
}
```

## References

- https://web.archive.org/web/20230617132045/https://rcfunge98.com/rcsfingers.html#BASE
