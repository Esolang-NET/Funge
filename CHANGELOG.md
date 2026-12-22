# Changelog

All notable changes to this repository are documented in this file.

The format is based on Keep a Changelog.

## [Unreleased]

### Added

- `Esolang.Funge.Generator`: a `string?` input parameter is now accepted, matching the Piet generator. The shared signature binder leaves a nullable string unhandled, so the Funge generator normalizes it to the string input itself; a `null` argument is treated as empty input (`input ?? string.Empty`), with no CS8602/CS8604 warning in the generated code. A scalar `string?` is always the input, even when named `args`/`envs` (the args/envs heuristic only matches `string[]` / `IEnumerable<string>` containers, which still bind alongside a `string?` input in either parameter order). Declaring two input parameters — `string` plus `string?`, two `string?`, or a reader plus `string?` — is reported as the existing duplicate-parameter diagnostic FG0006, and a by-reference `string?` (`ref string?`) stays unsupported (FG0003). The FG0009 message now lists `string?` among the input forms.

## [4.1.2] - 2026-12-22

### Changed

- Version set to `4.1.2`, aligned with the shared Abstractions 4.1.2 release. The `Esolang.Generator.Abstractions`, `Esolang.Interpreter.Abstractions`, and `Esolang.Processor.Abstractions` dependencies are updated to `4.1.2`, which escapes keyword names in binder expressions and fixes logger auto-detection accessibility.

### Added

- `dotnet-funge-mcp`: `.mcpb` (MCP Bundle) distribution. The release workflow now packs one bundle per RID (`dotnet-funge-mcp-<tag>-<rid>.mcpb` for win-x64/linux-x64/osx-x64/osx-arm64) from the same standalone Native AOT executable extracted for the release assets — the executable is self-contained (the fingerprint `.pdb`/`.xml` files and `Esolang.Generator.Abstractions.dll` riding along in the RID packages are not read by the AOT binary, and the portable `any` package's DLLs belong to the non-AOT build), so each bundle ships `server/dotnet-funge-mcp[.exe]` alone with a `manifest.json` (manifest_version 0.3, binary server, per-RID `compatibility.platforms`, tools list, and `initialize`/`tools/list` static responses captured from the linux-x64 executable), a 512x512 icon, and the LICENSE. Bundles are built with the pinned, hash-verified `mcpb.cli` 0.3.5 before build-provenance attestation (the standalone executables and bundles are now attestation subjects too) and before NuGet staging, and the packed linux-x64 bundle is unpacked and smoke-tested against its static responses; the win-x64 executable is smoke-tested in the Native AOT CI Windows job. The MCP Registry submission (`publish-mcp.yml`) now injects the four bundles from the GitHub Release (asset URL + SHA-256, `registryType: "mcpb"`) into a generated `server.json` copy next to the NuGet package and fails clearly when the assets are missing; the repository `server.json` stays NuGet-only so hashes are never committed stale. On platforms without a bundle, `dnx dotnet-funge-mcp` remains the fallback and is named as such in the bundle manifest. No API or behavior change.

### Fixed

- `Esolang.Funge.Generator`: keyword-named user declarations now generate compilable code. Both generators emitted namespace segments, containing-type and method names, type parameter names (including `where` clauses), parameter names, the `FingerprintsProvider` member name and its static qualifier, the cancellation-token parameter name, and `[FingerprintInstruction]` handler names without verbatim escaping, so a declaration such as `partial class @event` or a parameter named `@class` broke the consumer's build; contextual keywords are escaped too, since the bare word is only valid in some positions. Generated names also no longer collide with user names: the method body's locals and local functions (`__cells`, `__minX`, `__fungeOutput`, `__RunTaskWithPipeWriter`, ...) are made fresh against the parameter and type parameter names, the fingerprint adapter's `__instructions` backing field is made fresh against the type's members, and handler calls are qualified (`this.` / fully qualified type) so a handler named `ctx`, `__vector`, `__Pop0gnirts`, and the like is not captured by the adapter lambda's own names. Generated declarations also use explicit types instead of `var`, which a user type or type parameter named `@var` would otherwise capture. Apart from verbatim escaping of contextual-keyword names (for example a parameter named `value` is now emitted as `@value`, which is the same identifier), the qualified handler calls, and the explicit types, the common case keeps the previous generated names and shape. (Input/output/logger expressions are constructed by the shared signature binder and are not changed here.)
- `Esolang.Funge.Generator`: the `[EnumeratorCancellation]` placement check now accepts both the raw and the verbatim-escaped form of the cancellation-token parameter name from the shared signature binder, so a keyword-named token (`CancellationToken @event`) on an `IAsyncEnumerable<byte>` method keeps the attribute when the binder starts returning escaped names; the identifier escaper is now explicitly idempotent, so an already-escaped binder name is not double-escaped in the generated body.
- `Esolang.Funge.Fingerprints.Time`: the `TIME` getters (`D`/`F`/`H`/`M`/`O`/`S`/`W`/`Y`) no longer push a local-time value and reflect when the host provides no instruction-pointer context. The GMT/local mode is per instruction pointer, so without that context the getter cannot know which clock to read; it now reflects and pushes nothing, exactly like the `G`/`L` mode switches. Hosts that provide the context (the Processor and the generated runtime both do) are unaffected.
- `Esolang.Funge.Fingerprints.Base`: `BASE` `N` no longer throws for a base other than 2/8/10/16, and `I` no longer pushes `0` for such a base. Both instructions now implement the specified base range 2-36 (digits above 9 are `A`-`Z`, input is case-insensitive) and reflect on a base outside that range; `I` reflects without consuming the input line. An unparseable line still pushes `0`, and negative values keep the established two's-complement form in bases 2/8/16 (sign-magnitude in other bases). The `I`/`N` instruction descriptions now state the base range.

## [4.1.1] - 2026-12-21

### Changed

- Version set to `4.1.1`. The `Esolang.Generator.Abstractions`, `Esolang.Interpreter.Abstractions`, and `Esolang.Processor.Abstractions` dependencies are updated to `4.1.1` (which includes the binder logger auto-detection fix).

### Fixed

- `dotnet-funge-mcp`: the portable `any` package now ships a symbol package (`dotnet-funge-mcp.any.<version>.snupkg`), matching `dotnet-funge`. `Interpreter.Mcp` carried an unconditional `<IncludeSymbols>false</IncludeSymbols>` that suppressed symbols for every pack; it is replaced by the CLI project's conditional override, which disables symbols only for the RID-less pointer package (which has no implementation files and would fail with NU5017), so RID-specific and `any` packs keep their symbols. The release workflow already stages the `any` package without `--no-symbols`, so the snupkg is registered on NuGet.org automatically from the next release; no workflow change was needed. No API or behavior change.
- `Esolang.Funge.Generator` README: corrected the documented logger auto-detection order to match the generator: method parameters first, then class fields (including accessible base-class fields), then primary constructor parameters (instance methods only). Parameters of an ordinary (non-primary) constructor are not detected. Documentation only; no behavior change.

- CI: the coverage job now adds the GitHub Packages NuGet source like the other jobs, so it can restore a just-released Abstractions version before NuGet.org promotion.

## [4.1.0] - 2026-12-21

### Added

- Version set to `4.1.0`. The `Esolang.Generator.Abstractions`, `Esolang.Interpreter.Abstractions`, and `Esolang.Processor.Abstractions` dependencies are updated to `4.1.0`.
- Fingerprint instruction descriptions: `[FingerprintInstruction]` gained a `Description` property and `FingerprintInstructionDescriptor` a matching `Description` property plus a new three-argument constructor overload (the existing constructor is unchanged, so this is not a binary break; `Description` is presentation metadata and is excluded from descriptor equality, so rewording one is not a behavioral change). The generator carries the attribute text into the generated descriptor as a string literal, so hosts can present an instruction without running it and without runtime reflection (Native AOT safe); generated code for instructions without a description keeps using the original two-argument constructor. All 322 built-in instructions now declare a description (migrated from the per-fingerprint README instruction tables, with FPDP expanded from FPSP's table at double precision; FING's three and NULL's 26 reflecting instructions declare theirs on the hand-written descriptors), and a missing or blank `Description` is reported as the new Info diagnostic FG0023 (execution is unaffected, so custom fingerprints without descriptions keep working).
- `dotnet-funge fingerprints [NAME] [--json]` subcommand and MCP `funge_fingerprints` tool: list the fingerprints the host can enable and what their instructions do. The CLI lists all 37 built-in fingerprints (summary plus instruction letters, or per-instruction explanations with declared operands/effects when a name is given); MCP lists only the sandbox-safe 32 and does not describe the excluded DIRF/EVAR/FILE/SOCK/TURT at all (naming one, or an unknown name, is `invalid_request` with the allowed list). Both share one catalog in the internal step engine: fingerprint name/summary are catalog data, instruction letters are read from the live `Instructions` dictionary, and explanations come from the descriptors above. `--json` prints the same structured shape as `funge_fingerprints`. The MCP Registry `server.json` description now mentions `funge_fingerprints` (versions unchanged, synchronized at release).

### Fixed

- `dotnet-funge`: the `--fingerprint-file`, `--fingerprint-roma`, `--fingerprint-strn`, and `--fingerprint-time` help texts listed stale instruction letters (for example TIME claimed `A N O X`); they now match the live instructions, guarded by a test comparing every `--fingerprint-*` help letter list against the catalog.
- `Esolang.Funge.Generator`: a generic `[GenerateFungeMethod]` method with type parameter constraints now compiles. The generated implementing declaration repeats the defining declaration's constraints (`where T : class`, `struct`, `unmanaged`, `notnull`, base-class / interface / type-parameter constraints including nullable annotations such as `class?` and `IDisposable?`, `new()`, and the C# 13 `allows ref struct` anti-constraint) instead of emitting only the type parameter names, which failed the consumer's build with CS0761 (inconsistent constraints between partial method declarations) for every constraint kind except an unconstrained or `notnull`-only parameter. Constraints on a generic containing type were and remain unaffected, since a partial type declaration may omit them.

### Changed

- `Esolang.Funge.Processor` / `Esolang.Funge.Generator`: stack cells are now stored in an array-backed ring-buffer deque (`IntDeque` in the Processor, mirrored as `RuntimeIntDeque` in the generated runtime) instead of a `LinkedList<int>` per stack, so pushing and popping at either end — including invert mode (push to bottom) and queue mode (pop from bottom) — allocate nothing once the buffer has grown to size, instead of allocating a linked-list node (48 bytes measured) per push. The stack stack itself remains a linked list of deques, since it only changes on `{` / `}` / split. No API or behavior change; measured with `GC.GetAllocatedBytesForCurrentThread` over 1,000,000 push/pop iterations (normal, invert+queue, and deep-stack churn), allocation dropped from 48,000,000 bytes to 0 in each mode, and a 59,049-iteration reference program's total allocation dropped from 1,285,441,400 to 1,240,601,704 bytes (the remainder is dominated by the per-instruction async iterator tracked separately).
- `dotnet-funge` / `dotnet-funge-mcp` (linux-x64): the Native AOT binaries are now built on ubuntu-24.04 instead of ubuntu-22.04, because the ubuntu-22.04 GitHub Actions runner enters brownout on 2027-03-23 and is removed on 2027-04-17. The required glibc rises accordingly, from at most 2.34 to 2.38 (the highest required GLIBC symbol measured on the CI artifact, `fmod@GLIBC_2.38`; ubuntu-24.04 ships glibc 2.39), so the `dnx`-selected AOT packages and the standalone executables now need a correspondingly newer Linux distribution. The build stays pinned to a fixed Ubuntu version rather than `ubuntu-latest` so a future `latest` migration does not silently raise the floor again (ubuntu-latest previously produced a glibc 2.43 requirement).

## [4.0.1] - 2026-12-18

### Added

- Version set to `4.0.1`. The `Esolang.Generator.Abstractions`, `Esolang.Interpreter.Abstractions`, and `Esolang.Processor.Abstractions` dependencies remain at `4.0.0`.
- Release automation: the GitHub Release now also carries standalone Native AOT executables (`dotnet-funge-<tag>-<rid>` and `dotnet-funge-mcp-<tag>-<rid>`, `.exe` on win-x64, for win-x64/linux-x64/osx-x64/osx-arm64), extracted from the RID tool packages so they are byte-identical to the packaged binaries — the same single-file assets that were added by hand for v4.0.0.

### Fixed

- `dotnet-funge-mcp`: shortened the MCP Registry `server.json` description to 79 characters so it fits the registry's 100-character limit; no API or behavior change.
- `dotnet-funge` / `dotnet-funge-mcp`: the RID-less (meta) tool packages are now top-level pointer packages listing the RID-specific packages, so `dnx` / `dotnet tool install` select the Native AOT package for the current platform (falling back to the portable `any` package on other platforms) instead of always running the portable DLL build.
- `dotnet-funge` / `dotnet-funge-mcp` (linux-x64): the Native AOT binaries are now built on ubuntu-22.04 instead of ubuntu-latest, lowering the required glibc from 2.43 to the 2.35 generation so `dnx`-selected AOT packages also run on older Linux distributions.

## [4.0.0] - 2026-12-18

### Added

- `Esolang.Funge.Generator`: new diagnostics FG0018–FG0022. FG0018 (Warning) reports a program that uses fingerprint load/unload (`(` / `)`) without a `FingerprintsProvider` — without a provider the generated runtime only appears to load (it pushes the success flag `1` without registering semantics) and `A`–`Z` always reflect. FG0019 (Warning) reports a source path that does not uniquely match an `AdditionalFiles` candidate — several candidates tied at the best match rank, or a directory-qualified path that only matches by file name (candidates are now ranked exact path > path suffix > file name only instead of first-match-of-any-kind, `./` and duplicate separators are normalized, and the first candidate is still used). FG0020–FG0022 (Hidden) are the unused-side counterparts of FG0010: unused output, unused `args`/`envs` parameters when the program never uses `y`, and an unused `FingerprintsProvider` when the program never loads/unloads a fingerprint. All of these use the same static best-effort scan of the initial program space as FG0008–FG0010, so instructions written at runtime with `p` are not seen. Source matching also honors the `FungeLogicalPath` metadata, and the packaged `.targets` now keeps the relative directory in the intermediate `.funge.txt` path and in the default logical path (previously same-named `FungeSource` files in different directories overwrote each other in the intermediate directory and collapsed into a single `AdditionalFiles` item), neutralizing `..` segments and drive-letter colons so copies stay inside the intermediate output directory.
- `dotnet-funge`: added a `step` subcommand and state-token acceptance, aligning the CLI with MCP `funge_step` / `funge_run` through a shared internal step engine (`Interpreter.Step`, not a published package; its assembly ships inside both tool packages). `dotnet-funge step (--path P | --source S) [--steps N] [--input TEXT] [--input-closed] [--json] [--fingerprint-* ...]` executes to a cumulative step total (default 1,000, `0` shows the initial state), supplies input in full (`--input -` reads stdin; exhausting it stops with `waiting_input` unless `--input-closed` declares EOF), writes program output to stdout and the state display (including `stateToken`) to stderr, and with `--json` prints the same JSON shape as MCP `funge_step`. `step --state <token> [--advance-steps N]` resumes a token from `step`, a root run, or MCP without repeating the source, and the root command gained `--state` plus `--max-steps` for source-less step-bounded runs (root `--input`/`--input-closed`/`--timeout-ms`/`--max-output-bytes`/fingerprint-state options likewise select the bounded mode; a plain root invocation keeps the interactive console behavior). Exit codes are the `q` value on `completed`, 0 on `paused`/`step_limit`/`output_limit`, 3 on `waiting_input`, 124 on `timeout`, and 1 on errors (invalid tokens are `invalid_request` with `--json`). The CLI deliberately applies none of the MCP restrictions — no fingerprint allowlist (all 37 `--fingerprint-*` switches work in step mode), no capability gates, no resource limits, real `y` arguments/environment — and gate handling differs by host: CLI-issued tokens carry the enabled gates and resume in the CLI as-is (MCP still rejects enabled-gate tokens), while an MCP-issued gate-disabled token resumed in the CLI stays gate-disabled.
- Fingerprint state JSON route (CLI + MCP): `funge_run` / `funge_step` gained an appended `fingerprintState` parameter (object mapping handprint names to strings) and `fingerprintState` / `fingerprintStateUnavailable` result fields, and the CLI gained `--fingerprint-state <path|->` / `--dump-fingerprint-state <path|->` (JSON object file, string values) on both the root and `step` commands. Captured state is reported at the stop point (a missing key means no state; fingerprints declining capture — FILE/SOCK holding open handles/sockets — are listed as unavailable with the reason instead of being silently omitted), supplied state is restored before execution and overrides a resumed token's fingerprint state, and entry/value/total size caps plus restore-side validation are enforced (stricter in MCP than the CLI). `Esolang.Funge.Abstractions` gained the optional `IFingerprintStateText` capability (extends `IFingerprintStateCapture`) for fingerprints defining their own string form; no built-in fingerprint implements it yet, so the host converts the existing integer entry lists generically as `v1:<key>=<value>,<value>;<key>=...`, and the state token's internal entry-list format is unchanged.
- `Esolang.Funge.Generator`: documented the generated runtime's trust boundary in the Generator README (and summarized it in the root README): a generated method embeds a compile-time-chosen program, so by design it has no capability gates (`=` / `i` / `o` always enabled, `y` flags always `0x0F`), no resource limits, no step counting/limit/events, and no state-token capture or fingerprint-state exchange — those controls live in the Processor, CLI, and MCP hosts. Also documented the known semantic differences (space bounds fixed at the initial rectangle instead of expanding, child IP IDs reusing the live IP count, runtime-resolved fingerprint dispatch through the attribute's `FingerprintsProvider` field) and corrected the stale fingerprint-support tables that still described `(` / `)` / `A`–`Z` as stubs/reflects and the provider as a separate attribute.
- `dotnet-funge-mcp`: `funge_step` gained state tokens for incremental execution alongside stateless re-execution, aligning with `brainfuck_step` and `piet_step`. Every resumable stop (`paused`, `waiting_input`, and a `timeout` landing on a step boundary) returns an opaque copyable `stateToken` (compressed — smallest of uncompressed/Deflate/Brotli — plus base58, in the shared `ES` magic/version/language-tag/flags/CRC32 format); passing it back as `state` with `advanceSteps` (default 1,000, capped at 100,000,000; mutually exclusive with `steps`) resumes from that exact state without re-executing, so nondeterministic instructions (`?`, `RAND`, …) stay continuous. On resume, `input` is the logical input from the cumulative `inputConsumed` offset, `outputText` is the increment since the token, and `steps`/`requestedSteps`/`inputConsumed` are cumulative. Tokens embed the source and enabled fingerprints by default (`includeStateSource: false` embeds only a SHA-256 source hash and requires the source again on resume); foreign-language, corrupted, oversized, and source/fingerprint-mismatched tokens are `invalid_request`, and the fingerprint allowlist, host gates, and resource limits are re-applied on restore so a crafted token cannot enable `FILE`/`SOCK`/etc. The `inputClosed` declaration is stored in the token once the supplied input was fully consumed (while an unconsumed tail remains the token stays open so the tail, which the token does not carry, can be re-supplied), so resuming a closed token accepts no appended input and cannot reopen it, and tokens carrying enabled host-access gates are rejected by MCP. Stops that cannot be resumed (paused inside nested `k`, mid-instruction `output_limit`/`runtime_error`, oversized state) return `stateToken: null` with `stateTokenUnavailableReason`; `completed` returns null with no reason. `funge_run` accepts the same token as `state` (plus `includeStateSource` for the token it issues): it resumes from the token for up to `maxSteps` more steps in that call (`maxSteps` bounds the call, while `steps`/`inputConsumed` in the result are cumulative and `outputText` is only the call's increment), with source/fingerprints restored from the token and validated as on a `funge_step` resume (hash-only tokens require the source, mismatches are `invalid_request`, enabled gates are rejected), so an initial token from `funge_step` `steps: 0` can be run without repeating the source. Input supplied to `funge_run` is always declared complete for the call, so its issued tokens store `inputClosed` once that input was fully consumed (staying open while a remainder can be re-supplied) and a closed token rejects appended input; continuable run results (`step_limit`, and a `timeout` landing on a step boundary) carry a fresh `stateToken` (with `stateTokenUnavailableReason` when issuance is given up), and the run result gained cumulative `inputConsumed`.
- `Esolang.Funge.Processor`: added the state token codec as public API — `FungeStateTokenCodec` (`Encode`/`Decode`/`SourceHash`, with `FungeStateTokenData`, `FungeStateTokenDecodeResult`, and `FungeStateTokenException`/`FungeStateTokenErrorKind`) serializes a suspended execution (source or its SHA-256 hash, enabled fingerprint names, cumulative steps/input consumption, the input-closed declaration, the host-access gates (`FungeStateTokenGates`; environment variables and arguments are never stored), and the `FungeExecutionState`) to an opaque base58 token in the format shared with the Brainfuck/Piet processors (magic `ES`, version, language tag, compression/source-embedded flags, smallest of uncompressed/Deflate/Brotli, CRC32, LEB128 varint payload), so hosts such as the MCP server and the CLI resume from the same token; decoding validates magic/version/language/flags, CRC, and size caps (1,000,000 token characters, 16 MB decompressed payload) and reports malformed/version/language/limit rejections distinctly without echoing token content, and encoding returns null instead of issuing a token past those caps. Also added full execution-state capture/restore — `FungeProcessor.TryCaptureExecutionState` / `RestoreExecutionState` with `FungeExecutionState` (instruction pointers in execution order positioned at their next cell, stack stacks, loaded semantics identified by fingerprint handprint + letter, funge-space changes and bounds, fingerprint-internal state, and random seed + consumed raw draws, replayed on restore) — separate from the bounded display snapshot `FungeContext.CaptureState`. Capture works at a completed-step boundary and, with the new opt-in `FungeProcessorOptions.EnableExecutionStateCapture`, at the input event of a may-wait instruction (returning the state from before it, since it may already have popped operands); nested-`k` and mid-instruction stops decline with a reason, and with capture enabled a run stopped by `MaxSteps` at a step boundary also leaves a capturable state (a limit stop inside nested `k` declines). Restore validates untrusted states (unique IP IDs, semantics resolving against the enabled fingerprints, resource limits) and continues step counting cumulatively, including against `MaxSteps`. The random source now derives every value from raw 32-bit draws (`RAND R` float included, in both the Processor and generated runtimes) so seed + draw count fully determines the sequence; `RAND S` reseeding resets the count.
- `Esolang.Funge.Abstractions`: added the optional `IFingerprintStateCapture` capability (`FingerprintStateEntry` key/values) for fingerprints with mutable internal state, implemented by HRTI (marks as elapsed microseconds, re-anchored on restore so suspended time does not count), ICAL, REFC, SUBR, TIME, and TURT (full drawing), and by FILE/SOCK, which decline capture while handles/sockets are open so hosts give up serializing instead of losing live resources. `Esolang.Funge.Parser`: added `FungeSpace.HasBounds`.
- `Esolang.Funge.Processor`: added `FungeContext`, an execution context carrying the program space, `FungeProcessorOptions`, an optional step limit (`MaxSteps`, default unlimited), and run results (`Steps`, `LastStep`, `ExitCode`); `FungeProcessor` now takes a context as its primary constructor, with the existing space-based constructors kept for compatibility and exposing their context through `FungeProcessor.Context`. One step is one instruction execution by one instruction pointer, totaled over all instruction pointers: a fingerprint call counts as one step, `k` operand executions count in addition to `k` itself, and string-mode/space cells count (a contiguous whitespace run in string mode collapses SGML-style into one step) while cells skipped by `#`/`;`/`j`, fetched by `'`, stored over by `s`, or skipped as a `0k` operand do not. Exceeding the limit throws the new `FungeStepLimitException` before the exceeding instruction runs; `Steps` counts completed steps, so it can be below `MaxSteps` when the limit stops a run inside nested `k` iteration. One context must not be shared by concurrent runs.
- `Esolang.Funge.Processor`: `RunAsyncEnumerable` gained the `emitStepEvents` enumeration argument (`RunAsyncEnumerable(bool emitStepEvents = false, CancellationToken cancellationToken = default)`, following the `IEventProcessor` interface; existing positional `CancellationToken` arguments must become named or move after it). When enabled, an `IOEvent.StepEvent` is yielded after each completed step, following any I/O events that step produced, with the completed-step count increasing by one per event. Step content lives on the context instead of the event: `FungeContext.LastStep` (`FungeStepInfo`: instruction pointer ID, cell, position, may-wait-for-input, and the declared fingerprint descriptor when one dispatched) is updated before the step event is yielded. A step that may wait for input is published on `FungeContext.WaitingForInput` before it runs — for fingerprint instructions from the declared descriptor ahead of dispatch (BASE `I` / STRN `I`, and conservatively for descriptor-less registrations), for core `&`/`~` always — and cleared when it completes, so the enumerating consumer can see which instruction requested input at an input event. This is observation only: unanswered input still reflects, and suspend/resume is not yet supported.
- `dotnet-funge-mcp`: added the `funge_step` tool, the debugging counterpart of `funge_run`, aligning with `brainfuck_step` and `piet_step`. It is stateless: every call re-executes from the beginning up to a total step count (`steps`, default 1,000, capped at 100,000,000; `0` observes the initial state) and returns the interpreter state at that point (last completed step, instruction pointers with their stack stacks, and funge-space changes from the initial source, all bounded with totals and `stackTruncated`). Input is passed in full each time with `inputConsumed` reporting consumption; exhausting it stops with `waiting_input` (the input instruction does not reflect) unless `inputClosed` declares the input complete, in which case reads past the end reflect as in `funge_run`, and an unterminated final integer/line input waits unless `inputClosed` declares it the final line. Output contains completed steps only. A program ending exactly at the requested step count reports `paused`, not `completed`. Nondeterministic instructions (such as `?`, `y`, `RAND`, `TIME`, `DATE`, `HRTI`, and `TOYS`) may take a different path on each call, as documented in the tool description and README. The same host gates, fingerprint allowlist, and resource limits as `funge_run` apply.
- `Esolang.Funge.Processor`: added `FungeContext.CaptureState(...)`, returning a bounded snapshot of the interpreter state at a step boundary (`FungeStateSnapshot`: last completed step, instruction pointers as `FungeInstructionPointerSnapshot` with position/delta/offset, string mode, MODE modes, stack stack, and loaded semantics, funge-space changes from the initial space as `FungeSpaceChange`, and waiting steps), callable at an event boundary or after a run ends; space changes are recorded for runs with `emitStepEvents` enabled. `Esolang.Funge.Parser`: added `FungeSpace.SnapshotCells()` returning a copy of the stored cells.
- `dotnet-funge-mcp`: `funge_run` gained a `maxSteps` parameter (default 10,000,000, capped at 100,000,000), a `steps` result field, and a `step_limit` status, aligning the execution bounds with `dotnet-brainfuck-mcp` and `dotnet-piet-mcp`. The parameter is appended after the existing tool parameters (before `cancellationToken`, so positional-token callers of `FungeMcpTools.RunAsync` must name it) and the result field after the existing `FungeRunResult` fields, matching the Piet shape.
- Fingerprint instruction metadata (breaking, for 4.0.0): `IFingerprint.Instructions` now maps letters to `FingerprintInstructionDefinition` (handler plus `FingerprintInstructionDescriptor`: operands in pop order and declared `FingerprintEffects`), and semantics stacks (`IFungeSemanticsContext`) hold definitions so metadata travels through load/unload and FING swap/copy. Handlers registered without a descriptor (existing `FingerprintBuilder.Add` calls, or the implicit conversion from a bare handler) get the conservative `FingerprintInstructionDescriptor.Unknown` (operand shape unknown, every effect assumed, may wait for input).
- `Esolang.Funge.Generator`: new `FingerprintInstructionGenerator`. Declare handlers on a `sealed partial class` with `[FingerprintInstruction('A', Effects = ...)]`; method parameters declare operands by parameter injection (`int` cell, `VectorOperand`, `string` 0gnirts, `CountedCells`, `WholeStack`, plus `IFungeExecutionContext`), and the generator emits the `Instructions` dictionary with descriptors, detecting duplicate/invalid letters and unsupported signatures (FG0013–FG0017). No hand-written `FingerprintBuilder` registration is needed for migrated fingerprints. All standard fingerprints are migrated: 319/322 instructions are in parameter-injection form and 322/322 declare descriptors (FING's three through the builder; NULL's 26 MayReflect-only declarations are outside the denominator). A few descriptors declare only the always-popped prefix where the remaining stack access is data-dependent: TOYS `F` (size-product cells popped in the handler after validation; no operand kind expresses a product count), STCK `U`/`B`/`K` and FRTH `L`/`P` (index/control cells declared; the rest of the top stack is rearranged or peeked at through the context), and FILE handle instructions peek at the handle cell instead of popping it, so it is not a declared operand. Counted operands are capped at 1,000,000 cells by the generated adapter (reflecting beyond that), which also bounds IMTH and STCK counted instructions that previously had no upper bound. BASE `I` and STRN `I` declare `InputLine`, so hosts can tell ahead of dispatch that they may wait for input. All standard fingerprint classes are now `sealed partial class`.

### Fixed

- `Esolang.Funge.Generator`: the generated partial declaration of the containing type now repeats `readonly` and `ref` modifiers, so generated methods can live in `readonly partial struct`, `ref partial struct`, `readonly ref partial struct`, and `readonly partial record struct` containing types without the partial declarations disagreeing on the type kind.
- `Esolang.Funge.Generator`: the FG0008 diagnostic message no longer shows the XML entity references `&lt;`/`&gt;` literally; it now reads `IEnumerable<byte>`.
- `Esolang.Funge.Generator`: nullable reader/writer parameters (`TextReader?` / `PipeReader?` / `TextWriter?` / `PipeWriter?`) no longer produce CS8602/CS8604 warnings in the generated code; a null argument is treated as `TextReader.Null` / `TextWriter.Null` (input reads as EOF, output is discarded).
- Documentation audit fixes for 4.0.0: the root and main package READMEs now state that they describe 4.0.0 (step execution, state tokens, and the fingerprint descriptor / parameter-injection form are not in 3.2.2), with install commands left in their plain form for the 4.0.0 release. Corrected the Generator signature tables in the root and Generator READMEs to match the signature binder (removed the unsupported `byte[]` input; added `string` input, the generic `Task<int>` / `Task<string>` / `ValueTask<int>` / `ValueTask<string>` and nullable `string?` / `Task<string?>` / `ValueTask<string?>` returns, and `ILogger` / `ILogger<T>`), documented `[FingerprintInstruction]` parameter injection with diagnostics FG0013–FG0017 and the built-in counts (322/322 descriptors declared, 319/322 parameter-injection), and rewrote the stale Processor README (fingerprint load/unload/dispatch is implemented, not stubbed/reflecting; the `RunToEndAsync()` / `Run()` sample that no longer compiles is replaced with the `FungeContext` + `RunAsyncEnumerable()` event-stream form, and the step/state-token sections no longer contradict each other). Fixed the FILE fingerprint README's obsolete standalone `[FingerprintsProvider(...)]` attribute form, added the missing `using` directives to the 16 fingerprint package usage samples so `new XxxFingerprint()` resolves, updated stale target-framework lists in the Parser, Interpreter (now `net11.0` only, matching the tool), Generator (distinguishing `[GenerateFungeMethod]` consumers from `[FingerprintInstruction]`-only consumers), Abstractions, and FILE READMEs (dropped `net8.0` / `net9.0`, added `net11.0`), and added a target-framework section to the MCP README, updated the MCP Registry `server.json` description to mention `funge_step` and state tokens (versions unchanged), filled every empty XML documentation tag (`<param>` / `<returns>` / `<summary>`) with a real description, corrected the `IFungeInputContext.ReadIntAsync` summary (it returns `0`, not `null`, when no integer is supplied), the `FungeContext` remarks that still said suspend/resume was unsupported, and a stray "dotnet-brainfuck" in the `dotnet-funge` entry-point documentation. No API or behavior change.
- `Esolang.Funge.Processor` and generated code: `j` now jumps over s cells and then advances normally (`1j` acts like `#`, `0j` continues to the next cell); previously it landed s cells away, so `0j` looped forever.
- `Esolang.Funge.Processor`: fixed a race in fingerprint IO where one instruction emitting multiple IO events could throw `ArgumentOutOfRangeException` before the consumer registered its response waiter.
- `Esolang.Funge.Generator`: fixed generated-code defects surfaced by the new generated-code coverage probe: nested/generic containing types and generic methods, static `FingerprintsProvider` qualification, nullable annotations in emitted signatures, `Task`/`ValueTask` PipeWriter writer disposal, fingerprint async faults being swallowed, a split child re-executing `t` (also fixed in `Esolang.Funge.Processor`).
- `Esolang.Funge.Generator`: diagnostic documentation and analyzer release tracking finalized for 4.0.0 — FG0012 (shipped in 2.0.4) and FG0013–FG0022 are recorded in `AnalyzerReleases.Shipped.md` under their release sections (2.0.4.0 / 4.0.0.0) with `AnalyzerReleases.Unshipped.md` emptied, the `Generator/Rules/FG0012.md`–`FG0022.md` diagnostic pages are added and linked from the Generator README diagnostics table, and the FG0016 message now gives the standard form as `sealed partial class`. No API or behavior change.

### Changed

- `Esolang.Funge.Generator`: FG0005 (language version too low, Warning) now requires C# 9.0 instead of C# 8.0, because the generated code uses C# 9.0 elements such as extended partial methods and `is not` patterns. Severity and category are unchanged, so no `AnalyzerReleases` changed-rule entry applies (the release-tracking analyzer rejects a changed-rule entry whose category and severity are unchanged).
- The MCP structured-result records (`FungeRunResult`, `FungeStepResult`, and the step-state records) moved from the `Esolang.Funge.Interpreter.Mcp` namespace to `Esolang.Funge.Interpreter.Step` in the shared internal step engine, and both results gained appended `fingerprintState` / `fingerprintStateUnavailable` fields (the run result also gained `waitingForInput`, always null from MCP `funge_run`, whose input is always declared complete; `waiting_input` is a CLI root status). The `fingerprintState` tool parameter is appended before `cancellationToken`, so positional-token callers of `FungeMcpTools.RunAsync` / `StepAsync` must name it.
- Generator examples in the root README, `Generator/README.md`, the Abstractions/fingerprint package READMEs, and the `samples/Generator.UseConsole` sample (code and README) now use the top-level statements form: the generated methods are declared on a `static partial class Program` that merges with the compiler-generated partial `Program` class hosting the top-level statements, instead of a separate sample class (`FungeSample` / `MyPrograms`). The `dotnet-funge` entry point declaration is likewise a `static partial class Program`, and the `dotnet-funge-mcp` entry point moved from an explicit `static class Program` with `Main` to top-level statements plus an `[ExcludeFromCodeCoverage] static partial class Program` declaration. No API or behavior change.
- Updated `Esolang.Generator.Abstractions`, `Esolang.Interpreter.Abstractions`, and `Esolang.Processor.Abstractions` dependencies to `4.0.0`, and aligned this repository's version to `4.0.0` (dropping the `alpha.4` version suffix), including the MCP Registry `server.json` versions. This release consolidates the `4.0.0-alpha.3` / `4.0.0-alpha.4` prerelease line, which was set in the repository only and never released: everything described under `4.0.0` below ships for the first time in `4.0.0`.
- Adopted the shared Abstractions additions from the unreleased `4.0.0-alpha.3` stage, which adds `IOEvent.StepEvent`, the `emitStepEvents` parameter on `IEventProcessor.RunAsyncEnumerable`, and the shared state token base (`StateTokenLanguage`, `StateTokenFormat`, `StateTokenBase58`, `StateTokenPayloadWriter`/`Reader`) that `FungeStateTokenCodec` now builds on instead of a per-repository copy of the envelope/compression/base58/varint code (format version 1 tokens issued before the move still decode, and vice versa).
- `Esolang.Funge.Generator`: generated declarations (the `GenerateFungeMethodAttribute` class, each generated partial method and its local functions, and the `FungeRuntime` type with its nested types and methods) now carry `[GeneratedCode("Esolang.Funge.Generator", "<version>")]`, with the version taken from the generator assembly's informational version, so coverage and analysis tools can include or exclude the emitted code by attribute instead of by file name. The user's partial containing type is deliberately not attributed, since attributes on partial parts would merge onto user code.
- CI now enforces 100% product line coverage (union over all test projects on net11.0) with a branch ratchet, reports coverage in the job summary and a single updated PR comment, and measures the generator's emitted runtime separately through `Generator.CoverageProbe`. Deterministic-build PathMap moved from `Directory.Build.props` to `Directory.Build.targets` so implicit Debug builds no longer rewrite PDB source paths and silently break coverage collection.

## [3.2.2] - 2026-12-15

### Fixed

- `dotnet-funge-mcp`: corrected the MCP Registry server name casing to `io.github.Esolang-NET/funge-mcp` (and the matching `mcp-name` ownership marker in the package README). The registry's GitHub namespace permission check is case-sensitive against the organization login, so the lowercase name from 3.2.1 was rejected with 403 on publish.

## [3.2.1] - 2026-12-15

### Changed

- `dotnet-funge-mcp`: prepared for listing in the official MCP Registry. Added the ownership-verification marker (`mcp-name: io.github.esolang-net/funge-mcp`) to the package README, corrected `registryBaseUrl` in `.mcp/server.json` to `https://api.nuget.org/v3/index.json`, and added `"runtimeHint": "dnx"` so registry clients invoke the server via `dnx`.

## [3.2.0] - 2026-12-15

### Added

- Added `dotnet-funge-mcp` (`Esolang.Funge.Interpreter.Mcp`): a Model Context Protocol (MCP) server over stdio exposing a single `funge_run` tool for one-shot Funge-98 execution with time and output limits, exit-code reporting, and opt-in sandbox-safe fingerprints. The host-touching core instructions (`=`, `i`, `o`) are gated off and `y` exposes no host arguments or environment. It ships as a separate Native AOT dotnet tool package with the `McpServer` package type and `.mcp/server.json`, keeping the MCP SDK out of the `dotnet-funge` CLI binary.
- `Esolang.Funge.Processor`: added `FungeProcessorOptions` (with a matching `FungeProcessor` constructor overload) grouping command-line arguments, environment variables, fingerprints, input/output switches, and capability gates for the host-touching core instructions: `EnableSystemExecution` (`=`), `EnableFileInput` (`i`), and `EnableFileOutput` (`o`). All gates default to enabled, preserving existing behavior; a gated instruction throws the new `FungeInstructionDisabledException`. The existing parameter-based constructor is unchanged. Note: `new FungeProcessor(space, null)` is ambiguous between the two constructors (CS0121); pass a named argument (`options: null`) or a cast.
- `Esolang.Funge.Processor`: added resource limits to `FungeProcessorOptions` — `MaxStackCells` (total stack cells across all IPs, including `t` clones and loaded semantics), `MaxSpaceCells` (stored funge-space cells), `MaxInstructionPointers` (`t` split quota), and `MaxCellsPerInstruction` (count operands of `{`, `}`, `u`, `(`, `)`, `j`, `k`, plus a per-fingerprint-instruction context operation budget covering bulk fingerprint loops such as TOYS rectangle copies). All default to `null` (unlimited); exceeding a limit throws the new `FungeResourceLimitException`. Single-instruction loops also check cancellation periodically, so timeouts bound them even without a configured limit. `dotnet-funge-mcp` applies fixed limits (1,000,000 stack cells, 2,000,000 space cells, 10,000 IPs, 1,000,000 cells per instruction) and reports breaches as `runtime_error`.
- `Esolang.Funge.Parser`: added `FungeSpace.CellCount` (number of stored non-space cells).

### Changed

- `Esolang.Funge.Fingerprints.Fprt`: formats with width over 100,000 or precision over 1,000 now reflect instead of allocating a program-controlled giant string (negative precision previously threw `FormatException`). `Esolang.Funge.Fingerprints.Toys` / `.Jstr` / `.Sets` / `.Subr`: bulk operations sized by a stack-controlled count over 1,000,000 cells now reflect instead of allocating count-sized arrays.
- `Esolang.Funge.Processor`: `y` capability flags now reflect the `=`/`i`/`o` gates instead of always advertising them as supported.

- `dotnet-funge`: enabled `StripSymbols` for Native AOT tool packages, separating native symbols into a `.dbg` file instead of embedding them in the executable, and excluding symbol files from the publish output so they are not shipped in the RID tool packages. This reduces the linux-x64 executable from about 12.6 MB to about 4.6 MB.

## [3.1.0] - 2026-12-04

### Added

- `Esolang.Funge.Abstractions` / `Esolang.Funge.Processor` / `Esolang.Funge.Generator`: added `IFungeModeContext` and wired per-IP standard Funge-98 execution modes (`HoverMode`, `InvertMode`, `QueueMode`, `SwitchMode`) across both Processor and Generator runtimes (including mode inheritance on `t` split).
- `Esolang.Funge.Fingerprints.Mode`: new package implementing the `MODE` fingerprint (`0x4D4F4445`) with instructions `H` (hovermode), `I` (invertmode), `Q` (queuemode), and `S` (switchmode), targeting `netstandard2.0`, `netstandard2.1`, `net10.0`, and `net11.0`.
- `Esolang.Funge.Fingerprints` / `Esolang.Funge.Interpreter`: included `ModeFingerprint` in `StandardFingerprints.CreateAll()` and `CreateSandboxSafe()`, and added `--fingerprint-mode` CLI switch.

### Fixed

- `Esolang.Funge.Processor`: scoped cached fingerprint execution context factories per `InstructionPointer` instead of per `FungeProcessor`, fixing multi-IP (`t`) fingerprint execution.

## [3.0.0] - 2026-12-04

### Added

- Added `.NET 11` (`net11.0`) target framework support across libraries, tests, and `dotnet-funge` CLI tool, and upgraded C# language version to C# 15 (`LangVersion=15`).
- `Esolang.Funge.Fingerprints`: new meta-package bundling all 35 built-in Funge-98 fingerprint packages with `StandardFingerprints.CreateAll()`, `StandardFingerprints.CreateSandboxSafe()`, and disposable `FingerprintCollection`.
- `Esolang.Funge.Fingerprints.Arry`: new package implementing the `ARRY` fingerprint (`0x41525259`) with instructions `A`–`G`, targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Base`: new package implementing the `BASE` fingerprint (`0x42415345`) with instructions `B`, `H`, `I`, `N`, and `O`, targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Bool`: new package implementing the `BOOL` fingerprint (`0x424F4F4C`) with instructions `A`, `N`, `O`, and `X`, targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Date`: new package implementing the `DATE` fingerprint (`0x44415445`) with instructions `A`, `C`, `D`, `J`, `T`, `W`, and `Y`, targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Fing`: new package implementing the `FING` fingerprint (`0x46494E47`) with instructions `X` (swap semantics), `Y` (drop semantic), and `Z` (copy semantic), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Modu`: new package implementing the `MODU` fingerprint (`0x4D4F4455`) with instructions `M`, `R`, and `U`, targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Roma`: new package implementing the `ROMA` fingerprint (`0x524F4D41`) with instructions `C`, `D`, `I`, `L`, `M`, `V`, and `X`, targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Sock`: new package implementing the `SOCK` fingerprint (`0x534F434B`) with TCP/IP socket instructions `A`, `B`, `C`, `I`, `K`, `L`, `O`, `R`, `S`, and `W`, targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Strn`: new package implementing the `STRN` fingerprint (`0x5354524E`) with instructions `A`, `C`, `D`, `F`, `G`, `I`, `L`, `M`, `N`, `P`, `R`, `S`, and `V`, targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Subr`: new package implementing the `SUBR` fingerprint (`0x53554252`) with subroutine instructions `A` (absolute mode), `C` (call), `J` (jump), `O` (relative mode), and `R` (return), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Time`: new package implementing the `TIME` fingerprint (`0x54494D45`) with instructions `D`, `F`, `G`, `H`, `L`, `M`, `O`, `S`, `W`, and `Y`, targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Turt`: new package implementing the `TURT` fingerprint (`0x54555254`) with turtle graphics instructions `A`, `B`, `C`, `D`, `E`, `F`, `H`, `I`, `L`, `N`, `P`, `Q`, `R`, `T`, and `U` and SVG export, targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Abstractions` / `Esolang.Funge.Processor` / `Esolang.Funge.Generator`: added `IFungeSemanticsContext` and wired both `IFungePositionContext` (with `SuppressAdvance()`) and `IFungeSemanticsContext` across Processor and Generator runtimes.
- `Esolang.Funge.Fingerprints.ThreeDsp`: new package implementing the `3DSP` fingerprint (`0x33445350`) with instructions `A` (add), `B` (subtract), `C` (cross product), `D` (dot product), `L` (length), `M` (component multiply), `N` (normalize), `P` (copy matrix), `R` (rotation matrix), `S` (scale matrix), `T` (translation matrix), `U` (duplicate), `V` (perspective), `X` (transform vector), `Y` (multiply matrices), `Z` (scale), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Cpli`: new package implementing the `CPLI` fingerprint (`0x43504C49`) with instructions `A` (add), `D` (divide), `M` (multiply), `O` (output), `S` (subtract), `V` (magnitude), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Dirf`: new package implementing the `DIRF` fingerprint (`0x44495246`) with instructions `C` (change directory), `M` (make directory), `R` (remove directory), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Evar`: new package implementing the `EVAR` fingerprint (`0x45564152`) with instructions `G` (get variable), `N` (count variables), `P` (put variable), `V` (get variable by index), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Fpdp`: new package implementing the `FPDP` fingerprint (`0x46504450`) with instructions `A` (add), `B` (sin), `C` (cos), `D` (divide), `E` (asin), `F` (from int), `G` (atan), `H` (acos), `I` (truncate), `K` (ln), `L` (log10), `M` (multiply), `N` (negate), `P` (print), `Q` (sqrt), `S` (subtract), `T` (tan), `V` (abs), `X` (exp), `Y` (pow), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Fprt`: new package implementing the `FPRT` fingerprint (`0x46505254`) with instructions `D` (format double), `F` (format float), `I` (format integer), `L` (format long), `S` (format string), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Fpsp`: new package implementing the `FPSP` fingerprint (`0x46505350`) with instructions `A` (add), `B` (sin), `C` (cos), `D` (divide), `E` (asin), `F` (from int), `G` (atan), `H` (acos), `I` (truncate), `K` (ln), `L` (log10), `M` (multiply), `N` (negate), `P` (print), `Q` (sqrt), `S` (subtract), `T` (tan), `V` (abs), `X` (exp), `Y` (pow), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Hrti`: new package implementing the `HRTI` fingerprint (`0x48525449`) with instructions `E` (erase mark), `G` (granularity), `M` (mark), `S` (second microseconds), `T` (time since mark), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Ical`: new package implementing the `ICAL` fingerprint (`0x4943414C`) with instructions `A` (unary and), `F` (forget), `I` (mingle), `N` (next), `O` (unary or), `R` (resume), `S` (select), `X` (unary xor), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Jstr`: new package implementing the `JSTR` fingerprint (`0x4A535452`) with instructions `G` (get string), `P` (put string), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Orth`: new package implementing the `ORTH` fingerprint (`0x4F525448`) with instructions `A` (bitwise and), `E` (bitwise xor), `G` (get cell), `O` (bitwise or), `P` (put cell), `S` (write string), `V` (set delta x), `W` (set delta y), `X` (set position x), `Y` (set position y), `Z` (skip if zero), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Refc`: new package implementing the `REFC` fingerprint (`0x52454643`) with instructions `D` (dereference), `R` (remember), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Sets`: new package implementing the `SETS` fingerprint (`0x53455453`) with instructions `A` (add element), `C` (count), `D` (duplicate), `G` (get from space), `I` (intersect), `M` (member), `P` (print), `R` (remove element), `S` (subtract), `U` (union), `W` (write to space), `X` (exchange), `Z` (discard), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Term`: new package implementing the `TERM` fingerprint (`0x5445524D`) with instructions `C` (clear screen), `D` (cursor down), `G` (goto position), `H` (home), `L` (clear to end of line), `S` (clear to end of screen), `U` (cursor up), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Toys`: new package implementing the `TOYS` fingerprint (`0x544F5953`) with instructions `A`–`Z` (26 instructions: replicate, butterfly, copy ascending, decrement, sum, fill from stack, get to stack, shift, increment, shift column, copy descending, peek left, move ascending, negate, shift row, product, set previous, peek right, fill space, set direction, random direction, move descending, wait, increment X, increment Y, increment Z), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Fixp`: new package implementing the `FIXP` fingerprint (`0x46495850`) with instructions `A`, `B`, `C`, `D`, `I`, `J`, `N`, `O`, `P`, `Q`, `R`, `S`, `T`, `U`, `V`, and `X`, targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Frth`: new package implementing the `FRTH` fingerprint (`0x46525448`) with instructions `D`, `L`, `O`, `P`, and `R`, targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Imth`: new package implementing the `IMTH` fingerprint (`0x494D5448`) with instructions `A`, `B`, `C`, `D`, `E`, `F`, `G`, `H`, `I`, `L`, `N`, `R`, `S`, `T`, `U`, `X`, and `Z`, targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Indv`: new package implementing the `INDV` fingerprint (`0x494E4456`) with instructions `G`, `P`, `V`, and `W`, targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Long`: new package implementing the `LONG` fingerprint (`0x4C4F4E47`) with instructions `A`, `B`, `D`, `E`, `L`, `M`, `N`, `O`, `P`, `R`, `S`, and `Z`, targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Rand`: new package implementing the `RAND` fingerprint (`0x52414E44`) with instructions `I`, `M`, `R`, `S`, and `T`, targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Fingerprints.Stck`: new package implementing the `STCK` fingerprint (`0x5354434B`) with instructions `B`, `C`, `D`, `G`, `K`, `N`, `P`, `R`, `S`, `T`, `U`, `W`, and `Z`, targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Interpreter`: expanded built-in fingerprint CLI switches (`--fingerprint-*`) to cover the newly added fingerprint set.

### Changed

- **Breaking**: Dropped EOL `.NET 8` (`net8.0`) and `.NET 9` (`net9.0`) target frameworks across packages and tests; updated `dotnet-funge` CLI tool to target `net11.0`.
- Updated `Esolang.Generator.Abstractions`, `Esolang.Interpreter.Abstractions`, and `Esolang.Processor.Abstractions` dependencies to `3.0.0`.
- `Esolang.Funge.Interpreter`: included `osx-x64` in `ToolPackageRuntimeIdentifiers` to match the published Native AOT tool packages.
- `Esolang.Funge.Processor`: removed unused `System.IO.Pipelines` package reference.
- `Esolang.Funge.Parser`: `FungeParser.Parse(...)` and `FungeParser.ParseFile(...)` now accept an optional `CancellationToken` (default-enabled) and perform cooperative cancellation during parsing; `Esolang.Funge.Generator` and `Esolang.Funge.Interpreter` now propagate cancellation tokens into parser calls.
- `Esolang.Funge.Abstractions` / `Esolang.Funge.Processor` / `Esolang.Funge.Generator`: fingerprint execution now uses async instruction delegates (`Func<IFungeExecutionContext, ValueTask>`) and capability-aware execution contexts (including input/output and instruction-pointer lifecycle/context interfaces) for richer extension interoperability.

## [2.0.5] - 2026-12-03

### Added

- Added SLSA build provenance attestations (`actions/attest-build-provenance`) for `.nupkg` and `.snupkg` artifacts in the release workflow.

### Changed

- Enabled `ContinuousIntegrationBuild=true` during release builds and packing for reproducible builds.
- Upgraded GitHub Actions workflow actions (`actions/checkout`, `actions/setup-dotnet`, `actions/upload-artifact`, `actions/download-artifact`).

## [2.0.4] - 2026-12-02

### Added

- `Esolang.Funge.Abstractions`: new package providing fingerprint abstractions (`IFingerprint`, `NullFingerprint`) targeting `netstandard2.0`, `netstandard2.1`, and `net10.0` with AOT compatibility.
- `Esolang.Funge.Fingerprints.File`: new package implementing the `FILE` fingerprint (`0x46494C45`) with instructions `C` (close), `D` (delete), `G` (get binary), `M` (move), `O` (open), `P` (put string), `R` (read), `S` (size), `W` (write byte), targeting `netstandard2.0`, `netstandard2.1`, and `net10.0`.
- `Esolang.Funge.Generator`: new `[FingerprintsProvider]` attribute to register custom fingerprints; the generated runtime now dispatches fingerprint instructions through registered `IFingerprint` implementations.
- `Esolang.Funge.Processor`: fingerprint load/unload (`(` `)`) now dispatches instructions through registered `IFingerprint` implementations; unrecognised fingerprints reflect as per spec.
- `Esolang.Funge.Interpreter`: added `--fingerprint-null` and `--fingerprint-file` CLI options.

### Changed

- Upgraded the .NET SDK version to `11.0.0` in `global.json` and CI workflows.
- Migrated NuGet.org release workflow to Trusted Publishing (OIDC) and Staged Publishing (`dotnet package stage push`).

## [2.0.0] - 2026-06-03

### Added

- `Esolang.Funge.Interpreter`: added `--path` / `-p` for file input and `--source` / `-s` for inline Funge-98 source, including multiline source text.
- `.github/workflows/dotnet.yml`: updated the CI tool E2E step to exercise the interpreter's new inline-source execution path.
- `Esolang.Funge.Generator`: documented the argument-binding heuristics for `string[]` / `IEnumerable<string>` parameters, including the `arg` / `env` name conventions used for `y`.
- `Esolang.Funge.Generator`: Added FG0011 diagnostic for enforcing partial method declaration.

## [1.1.1] - 2026-05-25

- `Esolang.Funge.Generator`: Implement logging support for runtime instructions and events (instruction execution, fingerprint operations).
- `Esolang.Funge.Generator`/`Processor`: Implement stub support for fingerprint instructions (`(` and `)`) to allow them to proceed without reflection, and fix corresponding test failures.

### Added

- `Esolang.Funge.Generator`: Generated Funge methods now support `string[]` or `IEnumerable<string>` parameters to pass custom command-line arguments and environment variables to the Funge program.
- `Esolang.Funge.Generator`: The `y` (System Information) instruction in the generated runtime now fully reports arguments and environment variables passed to the method, defaulting to host process data if `null`.
- `Esolang.Funge.Generator.Tests`: Added `Runtime_SystemInfo_ReportsCustomArgs` to verify custom argument passing via the `y` instruction.
- `Esolang.Funge.Generator.Tests`: Added coverage for `int` / `Task<int>` / `ValueTask<int>` signatures with explicit `TextWriter` and `PipeWriter` output, including runtime validation of exit-code returns plus pipe output.
- `Esolang.Funge.Processor.Tests`: Added unit tests for the `u` (Stack Stack Transfer) instruction.
- `Esolang.Funge.Processor.Tests`: Added unit tests for `StackStack` and `IP` functionality.

### Changed

- `Esolang.Funge.Generator`: The `=` (Execute) instruction in the generated runtime now uses `ProcessStartInfo.ArgumentList` on supported platforms (.NET Core 2.1+, .NET Standard 2.1+, .NET 5+) for improved security and robustness.
- `Esolang.Funge.Generator`: Cleaned up the `FungeRuntime.g.cs` template to remove redundant code and optimize generated output layout.
- `Esolang.Funge.Generator`: Explicit `TextWriter` / `PipeWriter` output parameters now compose with exit-code returns (`int`, `Task<int>`, `ValueTask<int>`), while `FG0007` remains reserved for return-based output conflicts (`string` / byte-sequence returns).
- `Esolang.Funge.Processor`: Refactored numerical (`.`) and character (`,`) output instructions for better consistency and maintainability.
- `Esolang.Funge.Processor`: Improved string mode handling and runtime output processing.
- `Esolang.Funge.Processor`: Fix `k` instruction logic and simplify fingerprints.
- Package metadata: added/expanded NuGet `PackageTags` for packable Funge packages (`Generator`, `Parser`, `Processor`, `dotnet-funge`) including `funge`, `funge-98`, and `befunge` tags for better discoverability.
- Code style: Use `var` instead of explicit types for improved readability.

### Fixed

- `Esolang.Funge.Generator.Tests`: Fixed incorrect test assertions in `FungeMethodGeneratorTests`.
- `Esolang.Funge.Processor`: Fix `0k` instruction test logic.

## [1.1.0] - 2026-05-08

### Added

- `Esolang.Processor.Abstractions` (`Esolang.Processor` namespace): shared execution abstractions package (`IProcessor<TProgram>`, `ITextProcessor<TProgram>`, `IPipeProcessor<TProgram>`).
- `Esolang.Funge.Processor.Tests`: coverage for `RunToEnd(...)` and `RunToEndAsync(...)` on `FungeProcessor`.
- `Esolang.Funge.Generator.Tests`: 3D runtime coverage for `h` / `l` / `m` and 3D `g` / `p` behavior.
- `samples/Generator.UseConsole/Programs/hello3d.b98`: minimal Trefunge sample using form-feed (`\f`) layer separation.
- `Esolang.Funge.Generator.Tests`: runtime coverage for storage offset-aware `g` / `p`, stack stack transfer via `u`, and `y` capability flags.

### Changed

- `Esolang.Funge.Processor`: `FungeProcessor` now implements `ITextProcessor<FungeSpace>` and exposes `RunToEnd(...)` / `RunToEndAsync(...)` while preserving existing `Run(...)` behavior.
- `Esolang.Funge.Processor`: switched abstraction source from local `Processor/IProcessor.cs` to `Esolang.Processor.Abstractions` package.
- `dotnet-funge` (`Esolang.Funge.Interpreter`): command execution path now calls `RunToEnd(...)`.
- `Esolang.Funge.Generator`: added return-type support for `int`, `Task<int>`, and `ValueTask<int>`, and aligned `q` handling to return the popped exit code (`@` returns `0`).
- `Esolang.Funge.Parser`: parser and space model now support 3D coordinates (`X`, `Y`, `Z`), with form-feed (`\f`) treated as a Z-layer separator.
- `Esolang.Funge.Processor`: enabled Trefunge 3D navigation instructions `h` / `l` / `m`, extended `?` to 6 directions, and upgraded `g` / `p` / `x` to 3D operands.
- `Esolang.Funge.Processor`: implemented filesystem instructions `i` / `o` (file input/output).
- `Esolang.Funge.Processor`: implemented system execution instruction `=` (returns process exit code on stack).
- `Esolang.Funge.Generator`: generated runtime now uses 3D execution space (XYZ bounds/cells), supports `h` / `l` / `m`, and handles 3D `g` / `p` / `x` semantics.
- `Esolang.Funge.Generator`: generated runtime now supports filesystem instructions `i` / `o`.
- `Esolang.Funge.Generator`: generated runtime now supports system execution instruction `=`.
- `Esolang.Funge.Processor`: `y` now includes command-line arguments and environment variables, uses Funge-98 date/time encoding (base-256), reports least-stack-area bounds as relative extents, and aligns positive-`c` pick behavior with full-stack semantics.
- `dotnet-funge` (`Esolang.Funge.Interpreter`): processor construction now passes command-line arguments and environment variables for `y` system-info reporting.
- `Esolang.Funge.Generator`: generated runtime now supports concurrency (`t`), stack stack operations (`{` / `}` / `u`), `y` system-info, and applies storage offset semantics to `g` / `p` and file I/O least-point handling.
- `Esolang.Funge.Generator`: method return handling now dispatches via runtime facade APIs (`RunSync` / `RunTask*` / `RunValueTask*` / `RunEnumerable` / `RunAsyncEnumerable`), and synchronous signatures can cooperatively cancel infinite execution via `CancellationToken`.
- `Esolang.Funge.Generator`: runtime source emission now includes only the facade methods required by generated signatures (Piet-style minimal runtime emission), and facade source blocks are generated with raw string literals for cleaner output layout.
- `Esolang.Funge.Generator`: generated runtime class and internal runtime entry methods are now annotated with `EditorBrowsable(EditorBrowsableState.Never)` to reduce IntelliSense surface for internal-use APIs.
- Docs: updated package README compliance tables and added 3D notes/examples (including `\f` layer separator guidance).
- Repository hygiene: ignore `*.csproj.lscache` (C# Dev Kit cache) to avoid generated noise in working trees.
- Build/package baseline: incremented `AssemblyVersion` / `FileVersion` to `1.1.0.3` and `Version` to `1.1.0`.

## [1.0.1] - 2026-05-07

### Changed

- `Esolang.Funge.Generator`, `Esolang.Funge.Parser`, `Esolang.Funge.Processor`: package metadata now includes `PackageReadmeFile` and packs each project `README.md`.
- Build/package baseline: incremented `AssemblyVersion` / `FileVersion` to `1.0.1.2` and `Version` to `1.0.1`.

## [1.0.0] - 2026-05-06

### Added

- Initial implementation of Funge-98 (Befunge-98) parser, processor and interpreter.
- `Esolang.Funge.Parser`: FungeSpace (sparse infinite 2D grid), FungeVector, FungeParser.
- `Esolang.Funge.Processor`: FungeProcessor supporting core Funge-98 instruction set, stack stack, concurrent IPs.
- `dotnet-funge`: Command-line interpreter for `.b98` files.

### Changed

- Build/package baseline: incremented `AssemblyVersion` / `FileVersion` to `1.0.0.1`.
- `dotnet-funge`: enabled trimming/AOT analyzer-related properties and marked tool package as AOT-compatible for `net8.0+`.
- `dotnet-funge`: package metadata now includes `PackageReadmeFile` and packs `Interpreter/README.md`.
- `Esolang.Funge.Generator`: `FG0008` / `FG0009` severity changed from Warning to Info.
- `Esolang.Funge.Generator`: runtime now throws when input/output instructions are executed without a declared input/output interface.

[Unreleased]: https://github.com/Esolang-NET/Funge/compare/v4.1.2...HEAD
[4.1.2]: https://github.com/Esolang-NET/Funge/compare/v4.1.1...v4.1.2
[4.1.1]: https://github.com/Esolang-NET/Funge/compare/v4.1.0...v4.1.1
[4.1.0]: https://github.com/Esolang-NET/Funge/compare/v4.0.1...v4.1.0
[4.0.1]: https://github.com/Esolang-NET/Funge/compare/v4.0.0...v4.0.1
[4.0.0]: https://github.com/Esolang-NET/Funge/compare/v3.2.2...v4.0.0
[3.2.2]: https://github.com/Esolang-NET/Funge/compare/v3.2.1...v3.2.2
[3.2.1]: https://github.com/Esolang-NET/Funge/compare/v3.2.0...v3.2.1
[3.2.0]: https://github.com/Esolang-NET/Funge/compare/v3.1.0...v3.2.0
[3.1.0]: https://github.com/Esolang-NET/Funge/compare/v3.0.0...v3.1.0
[3.0.0]: https://github.com/Esolang-NET/Funge/compare/v2.0.5...v3.0.0
[2.0.5]: https://github.com/Esolang-NET/Funge/compare/v2.0.4...v2.0.5
[2.0.4]: https://github.com/Esolang-NET/Funge/compare/v2.0.0...v2.0.4
[2.0.0]: https://github.com/Esolang-NET/Funge/compare/v1.1.1...v2.0.0
[1.1.1]: https://github.com/Esolang-NET/Funge/tree/v1.1.1
[1.1.0]: https://github.com/Esolang-NET/Funge/tree/v1.1.0
[1.0.1]: https://github.com/Esolang-NET/Funge/tree/v1.0.1
[1.0.0]: https://github.com/Esolang-NET/Funge/tree/v1.0.0
