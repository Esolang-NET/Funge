## Release 0.1.0.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|--------------------
FG0001 | Funge | Error | Invalid source path parameter
FG0002 | Funge | Error | Unsupported return type
FG0003 | Funge | Error | Unsupported parameter type
FG0004 | Funge | Error | Source file not found
FG0005 | Funge | Warning | Language version too low
FG0006 | Funge | Error | Duplicate parameter type
FG0007 | Funge | Error | Return type and output parameter conflict
FG0008 | Funge | Warning | Output interface required
FG0009 | Funge | Warning | Input interface required
FG0010 | Funge | Hidden | Unused input interface

## Release 1.0.0.0

### Changed Rules

Rule ID | New Category | New Severity | Old Category | Old Severity | Notes
--------|--------------|--------------|--------------|--------------|--------------------
FG0008 | Funge | Info | Funge | Warning | Static best-effort diagnostic; runtime throws if reached without output interface
FG0009 | Funge | Info | Funge | Warning | Static best-effort diagnostic; runtime throws if reached without input interface

## Release 2.0.0.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|--------------------
FG0011 | Funge | Error | Method must be partial

## Release 2.0.4.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|--------------------
FG0012 | Funge | Error | Invalid fingerprints provider

## Release 4.0.0.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|--------------------
FG0013 | Funge | Error | Invalid fingerprint instruction letter
FG0014 | Funge | Error | Duplicate fingerprint instruction letter
FG0015 | Funge | Error | Unsupported fingerprint instruction signature
FG0016 | Funge | Error | Fingerprint class must be partial
FG0017 | Funge | Error | Fingerprint class must not be nested
FG0018 | Funge | Warning | Fingerprints provider required
FG0019 | Funge | Warning | Ambiguous Funge source file
FG0020 | Funge | Hidden | Unused output interface
FG0021 | Funge | Hidden | Unused args/envs parameter
FG0022 | Funge | Hidden | Unused fingerprints provider

## Release 4.1.0.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|---------
FG0023 | Funge | Info | Fingerprint instruction has no description

## Release 4.2.0.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|---------
FG0024 | Funge | Info | Fingerprints discovered by autoload
FG0025 | Funge | Error | Duplicate fingerprint handprint in autoload
FG0026 | Funge | Error | Invalid fingerprint export declaration
FG0027 | Funge | Warning | FungeAutoloadExclude names an undiscovered fingerprint
