# Esolang.Funge.Fingerprints

Meta-package that bundles all built-in Funge-98 fingerprint packages (`NULL`, `3DSP`, `ARRY`, `BASE`, `BOOL`, `CPLI`, `DATE`, `DIRF`, `EVAR`, `FILE`, `FING`, `FIXP`, `FPDP`, `FPRT`, `FPSP`, `FRTH`, `HRTI`, `ICAL`, `IMTH`, `INDV`, `JSTR`, `LONG`, `MODE`, `MODU`, `ORTH`, `RAND`, `REFC`, `ROMA`, `SETS`, `SOCK`, `STCK`, `STRN`, `SUBR`, `TERM`, `TIME`, `TOYS`, `TURT`) together with convenience factory helpers.

> **Version note:** This README describes **4.0.0**; features described here may not be available in 3.2.2.

## Install

```bash
dotnet add package Esolang.Funge.Fingerprints
```

## Usage

```csharp
using Esolang.Funge.Fingerprints;
using Esolang.Funge.Parser;
using Esolang.Funge.Processor;

using var fingerprints = StandardFingerprints.CreateAll();
var space = FungeParser.Parse("4\"AMOR\"(X.@");
var processor = new FungeProcessor(space, fingerprints: fingerprints);
```

For environments that should disallow filesystem, environment-variable, or socket access, use `StandardFingerprints.CreateSandboxSafe()`.
