# Esolang.Funge

[![.NET](https://github.com/Esolang-NET/Funge/actions/workflows/dotnet.yml/badge.svg)](https://github.com/Esolang-NET/Funge/actions/workflows/dotnet.yml)

> **Version note:** This README describes **4.3.0**. Step execution, state tokens, and the
> fingerprint descriptor / parameter-injection form are 4.0.0 features and are not available in 3.2.2.
> `string?` Generator input is a 4.2.0 feature and is not available in 4.1.2.

## Quick Start (Generator)

Write Funge-98 once, call it as a C# method.

```csharp
using Esolang.Funge;

Console.WriteLine(Program.HelloWorld());
Console.WriteLine(Program.HelloWorldInline());

// Merges with the compiler-generated partial Program class
// that hosts the top-level statements above.
static partial class Program
{
    // File-based
    [GenerateFungeMethod("Programs/hello.b98")]
    public static partial string HelloWorld();

    // Or inline — no .b98 file needed
    [GenerateFungeMethod(InlineSource = "64+\"!dlroW ,olleH\">:#,_@")]
    public static partial string HelloWorldInline();
}

// output:
// Hello, World!
// Hello, World!
```

## Generator Guide

For detailed Generator signatures and patterns, see:

- [Generator README](./Generator/README.md)

### Generator Signatures

| Attribute Argument | `partial` Method Parameters | `partial` Method Return Types |
| :--- | :--- | :--- |
| `string` (path) or `InlineSource` | Input: `string`, `string?`, `TextReader`, `PipeReader` (all may be nullable; a `null` `string?` is empty input). Output sink: `TextWriter`, `PipeWriter` (nullable forms accepted). Arguments/environment: `string[]`, `IEnumerable<string>` (bound by parameter name). Also `CancellationToken` and `ILogger` / `ILogger<T>` | `void`, `int`, `string`, `string?`, `Task`, `Task<int>`, `Task<string>`, `Task<string?>`, `ValueTask`, `ValueTask<int>`, `ValueTask<string>`, `ValueTask<string?>`, `IEnumerable<byte>`, `IAsyncEnumerable<byte>` |

See the [Generator README](./Generator/README.md) for how parameters are bound and which
combinations are rejected. Fingerprint handlers can likewise be declared with
`[FingerprintInstruction]` on a `partial class` (parameter injection); of the built-in
fingerprint instructions, 322/322 declare descriptors and 319/322 use the parameter-injection
form (the remaining three are FING).

For runnable examples, see:

- [UseConsole sample](./samples/Generator.UseConsole/README.md)

## Funge-98 Support Status

| Area | Status |
|---|---|
| Core Funge-98 instructions | ✅ |
| 3D navigation (`h` `l` `m`) | ✅ |
| Coordinates and storage space | ✅ 3D (`X`,`Y`,`Z`) |
| Fingerprint load/unload (`(` `)`) | ✅ Full dispatch (requires fingerprint registration) |
| Fingerprint instructions (`A`–`Z`) | ✅ Dispatched when fingerprint loaded; reflects otherwise |
| File I/O (`i` `o`) | ✅ |
| System exec (`=`) | ✅ |
| System info (`y`) | ✅ |

Details:

- Parser behavior and space model: [Parser README](./Parser/README.md)
- Runtime execution and instruction compliance: [Processor README](./Processor/README.md)
- Generated runtime subset and limitations: [Generator README](./Generator/README.md)
- CLI behavior and scope: [Interpreter README](./Interpreter/README.md)

## Fingerprint Support

Install all built-in fingerprints at once with the [`Esolang.Funge.Fingerprints`](./Fingerprints/README.md) meta-package, or reference individual packages below. Every built-in fingerprint assembly also carries a `FingerprintExport` declaration, so a project referencing the individual packages can opt in to compile-time autoload (`<FungeAutoload>true</FungeAutoload>` with `Esolang.Funge.Generator`) and get a generated `AutoLoadFingerprintCollection.CreateAll()` / `CreateSandboxSafe()` over exactly the referenced fingerprints; see the [Generator README](./Generator/README.md#fingerprint-autoload-fungeautoload). To see which fingerprints a host can enable and what their instructions do, use `dotnet-funge fingerprints [NAME] [--json]` (all 37) or the MCP `funge_fingerprints` tool (the sandbox-safe 32); the explanations come from each instruction's descriptor `Description`, declared with `[FingerprintInstruction(Description = ...)]`.

| Fingerprint | Handprint | Package | Status |
|---|---|---|---|
| [`NULL`](./Abstractions/README.md) | `0x4E554C4C` | [Esolang.Funge.Abstractions](./Abstractions/README.md) | ✅ All 26 instructions reflect |
| [`3DSP`](./Fingerprints.ThreeDsp/README.md) | `0x33445350` | [Esolang.Funge.Fingerprints.ThreeDsp](./Fingerprints.ThreeDsp/README.md) | ✅ A B C D L M N P R S T U V X Y Z |
| [`ARRY`](./Fingerprints.Arry/README.md) | `0x41525259` | [Esolang.Funge.Fingerprints.Arry](./Fingerprints.Arry/README.md) | ✅ A B C D E F G |
| [`BASE`](./Fingerprints.Base/README.md) | `0x42415345` | [Esolang.Funge.Fingerprints.Base](./Fingerprints.Base/README.md) | ✅ B H I N O |
| [`BOOL`](./Fingerprints.Bool/README.md) | `0x424F4F4C` | [Esolang.Funge.Fingerprints.Bool](./Fingerprints.Bool/README.md) | ✅ A N O X |
| [`CPLI`](./Fingerprints.Cpli/README.md) | `0x43504C49` | [Esolang.Funge.Fingerprints.Cpli](./Fingerprints.Cpli/README.md) | ✅ A D M O S V |
| [`DATE`](./Fingerprints.Date/README.md) | `0x44415445` | [Esolang.Funge.Fingerprints.Date](./Fingerprints.Date/README.md) | ✅ A C D J T W Y |
| [`DIRF`](./Fingerprints.Dirf/README.md) | `0x44495246` | [Esolang.Funge.Fingerprints.Dirf](./Fingerprints.Dirf/README.md) | ✅ C M R |
| [`EVAR`](./Fingerprints.Evar/README.md) | `0x45564152` | [Esolang.Funge.Fingerprints.Evar](./Fingerprints.Evar/README.md) | ✅ G N P V |
| [`FILE`](./Fingerprints.File/README.md) | `0x46494C45` | [Esolang.Funge.Fingerprints.File](./Fingerprints.File/README.md) | ✅ C D G L O P R S W |
| [`FING`](./Fingerprints.Fing/README.md) | `0x46494E47` | [Esolang.Funge.Fingerprints.Fing](./Fingerprints.Fing/README.md) | ✅ X Y Z |
| [`FIXP`](./Fingerprints.Fixp/README.md) | `0x46495850` | [Esolang.Funge.Fingerprints.Fixp](./Fingerprints.Fixp/README.md) | ✅ A B C D I J N O P Q R S T U V X |
| [`FPDP`](./Fingerprints.Fpdp/README.md) | `0x46504450` | [Esolang.Funge.Fingerprints.Fpdp](./Fingerprints.Fpdp/README.md) | ✅ A B C D E F G H I K L M N P Q S T V X Y |
| [`FPRT`](./Fingerprints.Fprt/README.md) | `0x46505254` | [Esolang.Funge.Fingerprints.Fprt](./Fingerprints.Fprt/README.md) | ✅ D F I L S |
| [`FPSP`](./Fingerprints.Fpsp/README.md) | `0x46505350` | [Esolang.Funge.Fingerprints.Fpsp](./Fingerprints.Fpsp/README.md) | ✅ A B C D E F G H I K L M N P Q S T V X Y |
| [`FRTH`](./Fingerprints.Frth/README.md) | `0x46525448` | [Esolang.Funge.Fingerprints.Frth](./Fingerprints.Frth/README.md) | ✅ D L O P R |
| [`HRTI`](./Fingerprints.Hrti/README.md) | `0x48525449` | [Esolang.Funge.Fingerprints.Hrti](./Fingerprints.Hrti/README.md) | ✅ E G M S T |
| [`ICAL`](./Fingerprints.Ical/README.md) | `0x4943414C` | [Esolang.Funge.Fingerprints.Ical](./Fingerprints.Ical/README.md) | ✅ A F I N O R S X |
| [`IMTH`](./Fingerprints.Imth/README.md) | `0x494D5448` | [Esolang.Funge.Fingerprints.Imth](./Fingerprints.Imth/README.md) | ✅ A B C D E F G H I L N R S T U X Z |
| [`INDV`](./Fingerprints.Indv/README.md) | `0x494E4456` | [Esolang.Funge.Fingerprints.Indv](./Fingerprints.Indv/README.md) | ✅ G P V W |
| [`JSTR`](./Fingerprints.Jstr/README.md) | `0x4A535452` | [Esolang.Funge.Fingerprints.Jstr](./Fingerprints.Jstr/README.md) | ✅ G P |
| [`LONG`](./Fingerprints.Long/README.md) | `0x4C4F4E47` | [Esolang.Funge.Fingerprints.Long](./Fingerprints.Long/README.md) | ✅ A B D E L M N O P R S Z |
| [`MODE`](./Fingerprints.Mode/README.md) | `0x4D4F4445` | [Esolang.Funge.Fingerprints.Mode](./Fingerprints.Mode/README.md) | ✅ H I Q S |
| [`MODU`](./Fingerprints.Modu/README.md) | `0x4D4F4455` | [Esolang.Funge.Fingerprints.Modu](./Fingerprints.Modu/README.md) | ✅ M R U |
| [`ORTH`](./Fingerprints.Orth/README.md) | `0x4F525448` | [Esolang.Funge.Fingerprints.Orth](./Fingerprints.Orth/README.md) | ✅ A E G O P S V W X Y Z |
| [`RAND`](./Fingerprints.Rand/README.md) | `0x52414E44` | [Esolang.Funge.Fingerprints.Rand](./Fingerprints.Rand/README.md) | ✅ I M R S T |
| [`REFC`](./Fingerprints.Refc/README.md) | `0x52454643` | [Esolang.Funge.Fingerprints.Refc](./Fingerprints.Refc/README.md) | ✅ D R |
| [`ROMA`](./Fingerprints.Roma/README.md) | `0x524F4D41` | [Esolang.Funge.Fingerprints.Roma](./Fingerprints.Roma/README.md) | ✅ C D I L M V X |
| [`SETS`](./Fingerprints.Sets/README.md) | `0x53455453` | [Esolang.Funge.Fingerprints.Sets](./Fingerprints.Sets/README.md) | ✅ A C D G I M P R S U W X Z |
| [`SOCK`](./Fingerprints.Sock/README.md) | `0x534F434B` | [Esolang.Funge.Fingerprints.Sock](./Fingerprints.Sock/README.md) | ✅ A B C I K L O R S W |
| [`STCK`](./Fingerprints.Stck/README.md) | `0x5354434B` | [Esolang.Funge.Fingerprints.Stck](./Fingerprints.Stck/README.md) | ✅ B C D G K N P R S T U W Z |
| [`STRN`](./Fingerprints.Strn/README.md) | `0x5354524E` | [Esolang.Funge.Fingerprints.Strn](./Fingerprints.Strn/README.md) | ✅ A C D F G I L M N P R S V |
| [`SUBR`](./Fingerprints.Subr/README.md) | `0x53554252` | [Esolang.Funge.Fingerprints.Subr](./Fingerprints.Subr/README.md) | ✅ A C J O R |
| [`TERM`](./Fingerprints.Term/README.md) | `0x5445524D` | [Esolang.Funge.Fingerprints.Term](./Fingerprints.Term/README.md) | ✅ C D G H L S U |
| [`TIME`](./Fingerprints.Time/README.md) | `0x54494D45` | [Esolang.Funge.Fingerprints.Time](./Fingerprints.Time/README.md) | ✅ D F G H L M O S W Y |
| [`TOYS`](./Fingerprints.Toys/README.md) | `0x544F5953` | [Esolang.Funge.Fingerprints.Toys](./Fingerprints.Toys/README.md) | ✅ A B C D E F G H I J K L M N O P Q R S T U V W X Y Z |
| [`TURT`](./Fingerprints.Turt/README.md) | `0x54555254` | [Esolang.Funge.Fingerprints.Turt](./Fingerprints.Turt/README.md) | ✅ A B C D E F H I L N P Q R T U |

To register fingerprints with the Generator, set the attribute's `FingerprintsProvider` field — see [Generator README](./Generator/README.md).
Note the trust boundary: a generated method embeds a compile-time-chosen program, so the generated runtime
deliberately has no capability gates (`=` / `i` / `o` always enabled), no resource limits, no step
counting/limit/events, and no state-token capture or resume; those controls live in the Processor, CLI,
and MCP hosts. See [Generator README](./Generator/README.md#trust-boundary-what-the-generated-runtime-deliberately-does-not-do).

## Install

```bash
dotnet add package Esolang.Funge.Generator
dotnet add package Esolang.Funge.Parser
dotnet add package Esolang.Funge.Processor
dotnet add package Esolang.Funge.Fingerprints
dotnet tool install -g dotnet-funge
dotnet tool install -g dotnet-funge-mcp
```

The MCP server is also distributed as `.mcpb` (MCP Bundle) assets on each
GitHub Release (`dotnet-funge-mcp-<tag>-<rid>.mcpb` for win-x64, linux-x64,
osx-x64, and osx-arm64) for MCP hosts that install bundles directly; see the
[dotnet-funge-mcp README](./Interpreter.Mcp/README.md#install). On other
platforms, `dnx dotnet-funge-mcp` runs the same server via NuGet.

## Choose Package

| Want to do | Package |
|---|---|
| Generate C# methods from Funge-98 at compile time | Esolang.Funge.Generator |
| Parse source into a `FungeSpace` | Esolang.Funge.Parser |
| Execute Funge-98 in-process | Esolang.Funge.Processor |
| Implement or use built-in fingerprint abstractions | Esolang.Funge.Abstractions |
| Install all built-in Funge-98 fingerprints at once | Esolang.Funge.Fingerprints |
| Use 3DSP fingerprint (3D space manipulation) | Esolang.Funge.Fingerprints.ThreeDsp |
| Use ARRY fingerprint (array-like space access) | Esolang.Funge.Fingerprints.Arry |
| Use BASE fingerprint (base conversion I/O) | Esolang.Funge.Fingerprints.Base |
| Use BOOL fingerprint (Boolean logic) | Esolang.Funge.Fingerprints.Bool |
| Use CPLI fingerprint (complex integer math) | Esolang.Funge.Fingerprints.Cpli |
| Use DATE fingerprint (calendar arithmetic) | Esolang.Funge.Fingerprints.Date |
| Use DIRF fingerprint (directory operations) | Esolang.Funge.Fingerprints.Dirf |
| Use EVAR fingerprint (environment variables) | Esolang.Funge.Fingerprints.Evar |
| Use FILE fingerprint (file I/O) | Esolang.Funge.Fingerprints.File |
| Use FING fingerprint (fingerprint semantics manipulation) | Esolang.Funge.Fingerprints.Fing |
| Use FIXP fingerprint (fixed-point math) | Esolang.Funge.Fingerprints.Fixp |
| Use FPDP fingerprint (double-precision floating-point math) | Esolang.Funge.Fingerprints.Fpdp |
| Use FPRT fingerprint (formatted output) | Esolang.Funge.Fingerprints.Fprt |
| Use FPSP fingerprint (single-precision floating-point math) | Esolang.Funge.Fingerprints.Fpsp |
| Use FRTH fingerprint (Forth-style stack helpers) | Esolang.Funge.Fingerprints.Frth |
| Use HRTI fingerprint (high-resolution timer) | Esolang.Funge.Fingerprints.Hrti |
| Use ICAL fingerprint (INTERCAL-like extensions) | Esolang.Funge.Fingerprints.Ical |
| Use IMTH fingerprint (integer math helpers) | Esolang.Funge.Fingerprints.Imth |
| Use INDV fingerprint (indirect vector access) | Esolang.Funge.Fingerprints.Indv |
| Use JSTR fingerprint (Jesse van Herk's string extensions) | Esolang.Funge.Fingerprints.Jstr |
| Use LONG fingerprint (two-cell signed integers) | Esolang.Funge.Fingerprints.Long |
| Use MODE fingerprint (standard execution modes H/I/Q/S) | Esolang.Funge.Fingerprints.Mode |
| Use MODU fingerprint (modulo math) | Esolang.Funge.Fingerprints.Modu |
| Use ORTH fingerprint (orthogonal easement) | Esolang.Funge.Fingerprints.Orth |
| Use RAND fingerprint (random numbers) | Esolang.Funge.Fingerprints.Rand |
| Use REFC fingerprint (referenced cells) | Esolang.Funge.Fingerprints.Refc |
| Use ROMA fingerprint (Roman numerals) | Esolang.Funge.Fingerprints.Roma |
| Use SETS fingerprint (set operations) | Esolang.Funge.Fingerprints.Sets |
| Use SOCK fingerprint (TCP/IP sockets) | Esolang.Funge.Fingerprints.Sock |
| Use STCK fingerprint (stack manipulation) | Esolang.Funge.Fingerprints.Stck |
| Use STRN fingerprint (string manipulation) | Esolang.Funge.Fingerprints.Strn |
| Use SUBR fingerprint (subroutine call/return/jump) | Esolang.Funge.Fingerprints.Subr |
| Use TERM fingerprint (terminal control) | Esolang.Funge.Fingerprints.Term |
| Use TIME fingerprint (system time) | Esolang.Funge.Fingerprints.Time |
| Use TOYS fingerprint (Funge-98 standard toys) | Esolang.Funge.Fingerprints.Toys |
| Use TURT fingerprint (simple turtle graphics & SVG export) | Esolang.Funge.Fingerprints.Turt |
| Run Funge-98 from CLI | dotnet-funge |
| Run Funge-98 from AI agents (MCP) | dotnet-funge-mcp |

## NuGet

| Project | NuGet | Summary |
|---|---|---|
| [dotnet-funge](./Interpreter/README.md) | [![NuGet: dotnet-funge](https://img.shields.io/nuget/v/dotnet-funge?logo=nuget)](https://www.nuget.org/packages/dotnet-funge/) | Funge-98 command-line interpreter. |
| [dotnet-funge-mcp](./Interpreter.Mcp/README.md) | [![NuGet: dotnet-funge-mcp](https://img.shields.io/nuget/v/dotnet-funge-mcp?logo=nuget)](https://www.nuget.org/packages/dotnet-funge-mcp/) | Funge-98 Model Context Protocol (MCP) server. |
| [Esolang.Funge.Generator](./Generator/README.md) | [![NuGet: Esolang.Funge.Generator](https://img.shields.io/nuget/v/Esolang.Funge.Generator?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Generator/) | Funge-98 source generator. |
| [Esolang.Funge.Parser](./Parser/README.md) | [![NuGet: Esolang.Funge.Parser](https://img.shields.io/nuget/v/Esolang.Funge.Parser?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Parser/) | Funge-98 source parser. |
| [Esolang.Funge.Processor](./Processor/README.md) | [![NuGet: Esolang.Funge.Processor](https://img.shields.io/nuget/v/Esolang.Funge.Processor?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Processor/) | Funge-98 execution engine. |
| [Esolang.Funge.Abstractions](./Abstractions/README.md) | [![NuGet: Esolang.Funge.Abstractions](https://img.shields.io/nuget/v/Esolang.Funge.Abstractions?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Abstractions/) | Fingerprint abstractions and `NULL` fingerprint. |
| [Esolang.Funge.Fingerprints](./Fingerprints/README.md) | [![NuGet: Esolang.Funge.Fingerprints](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints/) | Meta-package bundling all built-in Funge-98 fingerprints. |
| [Esolang.Funge.Fingerprints.ThreeDsp](./Fingerprints.ThreeDsp/README.md) | [![NuGet: Esolang.Funge.Fingerprints.ThreeDsp](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.ThreeDsp?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.ThreeDsp/) | 3DSP fingerprint (3D space manipulation). |
| [Esolang.Funge.Fingerprints.Arry](./Fingerprints.Arry/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Arry](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Arry?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Arry/) | ARRY fingerprint (array-like space access). |
| [Esolang.Funge.Fingerprints.Base](./Fingerprints.Base/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Base](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Base?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Base/) | BASE fingerprint (base conversion I/O). |
| [Esolang.Funge.Fingerprints.Bool](./Fingerprints.Bool/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Bool](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Bool?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Bool/) | BOOL fingerprint (Boolean logic). |
| [Esolang.Funge.Fingerprints.Cpli](./Fingerprints.Cpli/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Cpli](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Cpli?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Cpli/) | CPLI fingerprint (complex integer math). |
| [Esolang.Funge.Fingerprints.Date](./Fingerprints.Date/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Date](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Date?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Date/) | DATE fingerprint (calendar arithmetic). |
| [Esolang.Funge.Fingerprints.Dirf](./Fingerprints.Dirf/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Dirf](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Dirf?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Dirf/) | DIRF fingerprint (directory operations). |
| [Esolang.Funge.Fingerprints.Evar](./Fingerprints.Evar/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Evar](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Evar?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Evar/) | EVAR fingerprint (environment variables). |
| [Esolang.Funge.Fingerprints.File](./Fingerprints.File/README.md) | [![NuGet: Esolang.Funge.Fingerprints.File](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.File?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.File/) | FILE fingerprint (file I/O). |
| [Esolang.Funge.Fingerprints.Fing](./Fingerprints.Fing/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Fing](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Fing?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Fing/) | FING fingerprint (fingerprint semantics manipulation). |
| [Esolang.Funge.Fingerprints.Fixp](./Fingerprints.Fixp/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Fixp](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Fixp?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Fixp/) | FIXP fingerprint (fixed-point math). |
| [Esolang.Funge.Fingerprints.Fpdp](./Fingerprints.Fpdp/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Fpdp](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Fpdp?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Fpdp/) | FPDP fingerprint (double-precision floating-point math). |
| [Esolang.Funge.Fingerprints.Fprt](./Fingerprints.Fprt/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Fprt](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Fprt?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Fprt/) | FPRT fingerprint (formatted output). |
| [Esolang.Funge.Fingerprints.Fpsp](./Fingerprints.Fpsp/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Fpsp](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Fpsp?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Fpsp/) | FPSP fingerprint (single-precision floating-point math). |
| [Esolang.Funge.Fingerprints.Frth](./Fingerprints.Frth/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Frth](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Frth?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Frth/) | FRTH fingerprint (Forth-style stack helpers). |
| [Esolang.Funge.Fingerprints.Hrti](./Fingerprints.Hrti/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Hrti](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Hrti?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Hrti/) | HRTI fingerprint (high-resolution timer). |
| [Esolang.Funge.Fingerprints.Ical](./Fingerprints.Ical/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Ical](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Ical?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Ical/) | ICAL fingerprint (INTERCAL-like extensions). |
| [Esolang.Funge.Fingerprints.Imth](./Fingerprints.Imth/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Imth](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Imth?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Imth/) | IMTH fingerprint (integer math helpers). |
| [Esolang.Funge.Fingerprints.Indv](./Fingerprints.Indv/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Indv](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Indv?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Indv/) | INDV fingerprint (indirect vector access). |
| [Esolang.Funge.Fingerprints.Jstr](./Fingerprints.Jstr/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Jstr](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Jstr?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Jstr/) | JSTR fingerprint (Jesse van Herk's string extensions). |
| [Esolang.Funge.Fingerprints.Long](./Fingerprints.Long/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Long](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Long?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Long/) | LONG fingerprint (two-cell signed integers). |
| [Esolang.Funge.Fingerprints.Mode](./Fingerprints.Mode/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Mode](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Mode?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Mode/) | MODE fingerprint (standard execution modes H/I/Q/S). |
| [Esolang.Funge.Fingerprints.Modu](./Fingerprints.Modu/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Modu](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Modu?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Modu/) | MODU fingerprint (modulo math). |
| [Esolang.Funge.Fingerprints.Orth](./Fingerprints.Orth/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Orth](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Orth?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Orth/) | ORTH fingerprint (orthogonal easement). |
| [Esolang.Funge.Fingerprints.Rand](./Fingerprints.Rand/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Rand](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Rand?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Rand/) | RAND fingerprint (random numbers). |
| [Esolang.Funge.Fingerprints.Refc](./Fingerprints.Refc/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Refc](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Refc?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Refc/) | REFC fingerprint (referenced cells). |
| [Esolang.Funge.Fingerprints.Roma](./Fingerprints.Roma/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Roma](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Roma?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Roma/) | ROMA fingerprint (Roman numerals). |
| [Esolang.Funge.Fingerprints.Sets](./Fingerprints.Sets/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Sets](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Sets?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Sets/) | SETS fingerprint (set operations). |
| [Esolang.Funge.Fingerprints.Sock](./Fingerprints.Sock/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Sock](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Sock?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Sock/) | SOCK fingerprint (TCP/IP sockets). |
| [Esolang.Funge.Fingerprints.Stck](./Fingerprints.Stck/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Stck](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Stck?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Stck/) | STCK fingerprint (stack manipulation). |
| [Esolang.Funge.Fingerprints.Strn](./Fingerprints.Strn/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Strn](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Strn?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Strn/) | STRN fingerprint (string manipulation). |
| [Esolang.Funge.Fingerprints.Subr](./Fingerprints.Subr/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Subr](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Subr?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Subr/) | SUBR fingerprint (subroutine call/return/jump). |
| [Esolang.Funge.Fingerprints.Term](./Fingerprints.Term/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Term](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Term?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Term/) | TERM fingerprint (terminal control). |
| [Esolang.Funge.Fingerprints.Time](./Fingerprints.Time/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Time](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Time?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Time/) | TIME fingerprint (system time). |
| [Esolang.Funge.Fingerprints.Toys](./Fingerprints.Toys/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Toys](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Toys?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Toys/) | TOYS fingerprint (Funge-98 standard toys). |
| [Esolang.Funge.Fingerprints.Turt](./Fingerprints.Turt/README.md) | [![NuGet: Esolang.Funge.Fingerprints.Turt](https://img.shields.io/nuget/v/Esolang.Funge.Fingerprints.Turt?logo=nuget)](https://www.nuget.org/packages/Esolang.Funge.Fingerprints.Turt/) | TURT fingerprint (simple turtle graphics & SVG export). |

## Framework Support

| Project | Target frameworks |
|---|---|
| Esolang.Funge.Generator | netstandard2.0 |
| Esolang.Funge.Parser | netstandard2.0, net10.0, net11.0 |
| Esolang.Funge.Processor | net10.0, net11.0 |
| Esolang.Funge.Abstractions | netstandard2.0, netstandard2.1, net10.0, net11.0 |
| Esolang.Funge.Fingerprints | netstandard2.0, netstandard2.1, net10.0, net11.0 |
| Esolang.Funge.Fingerprints.* (all 36 fingerprint packages) | netstandard2.0, netstandard2.1, net10.0, net11.0 |
| dotnet-funge | net11.0 |
| dotnet-funge-mcp | net11.0 |

## Changelog

- [CHANGELOG](./CHANGELOG.md)

## License

This project is licensed under the MIT License - see the [LICENSE](./LICENSE) file for details.

## See also

- [Funge-98 specification](https://github.com/catseye/Funge-98/blob/master/doc/funge98.markdown)
- [Befunge-93 / Befunge-98 on Esolangs wiki](https://esolangs.org/wiki/Befunge)
