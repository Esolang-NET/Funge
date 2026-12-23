using Esolang.Funge.Parser;
using Esolang.Funge.Processor;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Esolang.Funge.Interpreter.Step;

/// <summary>
/// Why a state JSON conversion did not proceed exactly as asked:
/// a rejection reason when the <c>Try*</c> method returns
/// <see langword="false"/>, or the fingerprint-state notice when it
/// returns <see langword="true"/> with a warning list.
/// </summary>
enum FungeStateJsonWarningCode
{
    /// <summary>The token given to TryGetState was rejected as malformed.</summary>
    InvalidToken,
    /// <summary>The text is not well-formed JSON (including an unpaired surrogate, raw or \u-escaped).</summary>
    InvalidJson,
    /// <summary>An object carries a key the envelope does not define.</summary>
    UnknownKey,
    /// <summary>An object carries the same key more than once.</summary>
    DuplicateKey,
    /// <summary>A required key (<c>v</c>, <c>lg</c>, <c>sr</c>, <c>x</c>, or a structural field) is absent.</summary>
    MissingKey,
    /// <summary><c>v</c> is not the supported format version (1), or the token format version is unsupported.</summary>
    UnsupportedVersion,
    /// <summary><c>lg</c> is not the Funge language tag (3), or the token is for another language.</summary>
    LanguageMismatch,
    /// <summary>Only <c>sh</c> is present: a hash-only document cannot be turned back into a token.</summary>
    HashOnlySource,
    /// <summary>Both <c>sr</c> and <c>sh</c> are present.</summary>
    ConflictingSource,
    /// <summary>The embedded source is empty or cannot round-trip through UTF-8 token storage.</summary>
    InvalidSource,
    /// <summary>A value has the wrong JSON type or shape, or is inconsistent with the rest of the state.</summary>
    InvalidValue,
    /// <summary>A value or count exceeds a state token size limit.</summary>
    LimitExceeded,
    /// <summary>A host-access gate (<c>gt</c>) is enabled; gates are refused when issuing from JSON.</summary>
    GatesNotAllowed,
    /// <summary>A fingerprint outside the sandbox-safe allowlist is named, by name or by handprint.</summary>
    FingerprintNotAllowed,
    /// <summary><c>sct</c> is present: the changed-cell list was truncated, so the state is incomplete.</summary>
    SpaceChangesTruncated,
    /// <summary>The state is completed (quit, or no live instruction pointers); no token is issued for it.</summary>
    CompletedState,
    /// <summary>
    /// Fingerprint-internal state (<c>fs</c>) is present but is not
    /// restored by the normal path: TryGetState shows it with this
    /// warning, and TrySetState without force drops it (the
    /// fingerprints stay enabled; their state restarts empty).
    /// </summary>
    FingerprintStateNotRestorable,
    /// <summary>
    /// Fingerprint-internal state (<c>fs</c>) was restored because
    /// force was requested (CLI <c>--force</c> only; MCP has no
    /// equivalent and never restores it).
    /// </summary>
    FingerprintStateRestored,
    /// <summary>The validated state does not fit in a state token.</summary>
    TokenTooLarge,
    /// <summary>The issued token did not decode back to the validated state.</summary>
    RoundTripMismatch,
}

/// <summary>
/// One warning from a state JSON conversion: a stable
/// <see cref="Code"/> plus a human-readable <see cref="Message"/>
/// that never echoes source or token contents (an offending key is
/// named only when it is short printable ASCII).
/// </summary>
/// <param name="Code">Machine-readable warning code.</param>
/// <param name="Message">Human-readable detail.</param>
sealed record FungeStateJsonWarning(
    FungeStateJsonWarningCode Code,
    string Message);

// The JSON-to-token direction of the state form, plus the
// TryGetState/TrySetState pair both directions share: synchronous,
// false plus a warning list on rejection, and a warning list on
// success only when fingerprint-internal state (fs) is involved.
// Only the CLI exposes the reverse direction (dotnet-funge state
// --from-json [--force]); there is deliberately no MCP reverse
// tool, and MCP never restores fs. The conversion lives in the
// Step layer, not the Processor, because validating semantics and
// (under --force) fingerprint state needs the built-in fingerprint
// instances and the sandbox-safe allowlist, which the Processor
// deliberately does not know.
static class FungeStateJsonConversion
{
    /// <summary>
    /// Maximum accepted state JSON text length in characters. Far
    /// above anything a token this library issues can expand to
    /// (the changed-cell list is capped in JSON, every other field
    /// by the token decode caps); it exists so a hostile or
    /// accidental multi-gigabyte document is refused before it is
    /// parsed. Callers reading JSON from a stream should cap the
    /// read at this length (plus one character, so the refusal
    /// still triggers) instead of buffering unboundedly first.
    /// </summary>
    internal const int MaxJsonLength = 64 * 1024 * 1024;

    const string FingerprintStateShownMessage =
        "fingerprint-internal state (x.fs) is shown for inspection, " +
        "but it is not restored when the JSON is turned back into a " +
        "token: the fingerprints stay enabled and their state " +
        "restarts empty (the CLI state --from-json --force flag is " +
        "the only escape hatch; MCP never restores it).";
    const string FingerprintStateDroppedMessage =
        "fingerprint-internal state (x.fs) was dropped: the " +
        "fingerprints stay enabled and their state restarts empty. " +
        "Pass --force to restore it anyway.";
    const string FingerprintStateRestoredMessage =
        "fingerprint-internal state (x.fs) was restored under " +
        "--force, bypassing the normal policy of dropping it.";

    /// <summary>
    /// Decodes a state token into the JSON envelope form. Returns
    /// <see langword="false"/> with the rejection in
    /// <paramref name="warnings"/> when the token is rejected; on
    /// success <paramref name="warnings"/> is empty unless the
    /// token carries fingerprint-internal state, which is shown in
    /// the envelope but is not restorable by the normal reverse
    /// path.
    /// </summary>
    internal static bool TryGetState(
        string token,
        [NotNullWhen(true)] out FungeStateJsonEnvelope? envelope,
        out IReadOnlyList<FungeStateJsonWarning> warnings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(token);
        try
        {
            var data = FungeStateTokenCodec.Decode(token, cancellationToken).Data;
            envelope = FungeStateTokenJson.FromData(data);
            warnings = HasFingerprintState(data.ExecutionState.FingerprintStates)
                ?
                [
                    new FungeStateJsonWarning(
                        FungeStateJsonWarningCode.FingerprintStateNotRestorable,
                        FingerprintStateShownMessage),
                ]
                : [];
            return true;
        }
        catch (FungeStateTokenException ex)
        {
            envelope = null;
            warnings =
            [
                new FungeStateJsonWarning(
                    ex.Kind switch
                    {
                        FungeStateTokenErrorKind.VersionMismatch
                            => FungeStateJsonWarningCode.UnsupportedVersion,
                        FungeStateTokenErrorKind.LanguageMismatch
                            => FungeStateJsonWarningCode.LanguageMismatch,
                        FungeStateTokenErrorKind.LimitExceeded
                            => FungeStateJsonWarningCode.LimitExceeded,
                        _ => FungeStateJsonWarningCode.InvalidToken,
                    },
                    ex.Message),
            ];
            return false;
        }
    }

    /// <summary>
    /// Turns a state JSON document back into a state token: parses
    /// and structurally validates the envelope (unknown/duplicate
    /// keys, types, ranges, instruction-pointer and space-bound
    /// consistency with the embedded source, semantics resolving
    /// against the enabled fingerprints), refuses a hash-only
    /// document, a truncated changed-cell list (<c>sct</c>),
    /// enabled host-access gates, fingerprints outside the
    /// sandbox-safe allowlist, and a completed state, issues the
    /// token with the source embedded, and decodes the issued
    /// token back to confirm it carries exactly the validated
    /// state. Fingerprint-internal state (<c>x.fs</c>) is dropped
    /// with a warning unless <paramref name="forceFingerprintState"/>
    /// is set, in which case it is shape-validated against the
    /// fingerprint instances and restored, still with a warning.
    /// Force covers nothing else: every other refusal above still
    /// applies, as do structural validation and the round-trip
    /// check.
    /// </summary>
    internal static bool TrySetState(
        string json,
        bool forceFingerprintState,
        [NotNullWhen(true)] out string? token,
        out IReadOnlyList<FungeStateJsonWarning> warnings,
        CancellationToken cancellationToken = default)
        => TrySetStateCore(
            json, forceFingerprintState, VerifyIssuedToken,
            out token, out warnings, cancellationToken);

    // TrySetState with the issued-token verification step
    // injectable, so tests can drive the round-trip rejection
    // that a correct issuance never produces.
    internal static bool TrySetStateCore(
        string json,
        bool forceFingerprintState,
        Func<FungeStateTokenData, string, CancellationToken,
            FungeStateJsonWarning?> verifyIssuedToken,
        [NotNullWhen(true)] out string? token,
        out IReadOnlyList<FungeStateJsonWarning> warnings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(json);
        cancellationToken.ThrowIfCancellationRequested();
        token = null;
        if (json.Length > MaxJsonLength)
        {
            warnings =
            [
                new FungeStateJsonWarning(
                    FungeStateJsonWarningCode.LimitExceeded,
                    $"The state JSON exceeds the maximum length of {MaxJsonLength} characters."),
            ];
            return false;
        }
        if (HasUnpairedSurrogate(json))
        {
            // JsonDocument.Parse would silently replace a lone
            // surrogate in the UTF-16 text with U+FFFD, issuing a
            // token for a corrupted source.
            warnings =
            [
                new FungeStateJsonWarning(
                    FungeStateJsonWarningCode.InvalidJson,
                    "The state JSON contains an unpaired surrogate."),
            ];
            return false;
        }

        var instances = new List<IFingerprint>();
        try
        {
            FungeStateTokenData data;
            bool hasFingerprintState;
            try
            {
                using var document = ParseDocument(json);
                (data, hasFingerprintState) = ReadEnvelope(
                    document.RootElement, forceFingerprintState, instances);
            }
            catch (InvalidOperationException)
            {
                // A \u-escaped unpaired surrogate is pure ASCII in
                // the raw text, so it passes HasUnpairedSurrogate and
                // JsonDocument.Parse, then System.Text.Json throws
                // InvalidOperationException when the string (or an
                // object key) is unescaped during reading.
                throw Reject(
                    FungeStateJsonWarningCode.InvalidJson,
                    "The state JSON contains an unpaired surrogate.");
            }
            var issued = FungeStateTokenCodec.Encode(
                data, includeSource: true, cancellationToken);
            if (issued is null)
            {
                warnings =
                [
                    new FungeStateJsonWarning(
                        FungeStateJsonWarningCode.TokenTooLarge,
                        "The state does not fit in a state token " +
                        "(payload or compressed-size limit)."),
                ];
                return false;
            }
            if (verifyIssuedToken(data, issued, cancellationToken) is { } mismatch)
            {
                warnings = [mismatch];
                return false;
            }
            token = issued;
            warnings = hasFingerprintState
                ?
                [
                    new FungeStateJsonWarning(
                        forceFingerprintState
                            ? FungeStateJsonWarningCode.FingerprintStateRestored
                            : FungeStateJsonWarningCode.FingerprintStateNotRestorable,
                        forceFingerprintState
                            ? FingerprintStateRestoredMessage
                            : FingerprintStateDroppedMessage),
                ]
                : [];
            return true;
        }
        catch (RejectException ex)
        {
            warnings = [new FungeStateJsonWarning(ex.Code, ex.Message)];
            return false;
        }
        finally
        {
            // The validation instances are fresh and never run;
            // dispose any that hold resources (none in the current
            // sandbox-safe set do, but the contract allows it).
            FingerprintFactory.DisposeAsync(instances)
                .GetAwaiter().GetResult();
        }
    }

    static JsonDocument ParseDocument(string json)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            throw Reject(
                FungeStateJsonWarningCode.InvalidJson,
                "The state JSON is not well-formed JSON.");
        }
    }

    internal static FungeStateJsonWarning? VerifyIssuedToken(
        FungeStateTokenData data, string token, CancellationToken cancellationToken)
    {
        FungeStateTokenData decoded;
        try
        {
            decoded = FungeStateTokenCodec.Decode(token, cancellationToken).Data;
        }
        catch (FungeStateTokenException)
        {
            return RoundTripMismatch();
        }
        return DataEquals(data, decoded) ? null : RoundTripMismatch();

        static FungeStateJsonWarning RoundTripMismatch() => new(
            FungeStateJsonWarningCode.RoundTripMismatch,
            "The issued token did not decode back to the validated state.");
    }

    static bool HasFingerprintState(
        IReadOnlyList<FungeFingerprintState> fingerprintStates)
        => fingerprintStates.Any(static state => state.Entries.Count > 0);

    static bool HasUnpairedSurrogate(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]))
            {
                if (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1]))
                    return true;
                i++;
            }
            else if (char.IsLowSurrogate(text[i]))
            {
                return true;
            }
        }
        return false;
    }

    // ── Envelope reading ─────────────────────────────────────────────

    static void CheckVersionAndLanguage(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return;
        foreach (var property in root.EnumerateObject())
        {
            if (property.Name == "v")
            {
                var version = IntValue(property.Value, "envelope.v");
                if (version != 1)
                    throw Reject(FungeStateJsonWarningCode.UnsupportedVersion,
                        $"State JSON format version {version} is not supported (expected 1).");
            }
            else if (property.Name == "lg")
            {
                var language = IntValue(property.Value, "envelope.lg");
                if (language != 3)
                    throw Reject(FungeStateJsonWarningCode.LanguageMismatch,
                        $"State JSON language tag {language} is not Funge (3).");
            }
        }
    }

    static (FungeStateTokenData Data, bool HasFingerprintState) ReadEnvelope(
        JsonElement root, bool forceFingerprintState,
        List<IFingerprint> instances)
    {
        // Version/language first, before the key allowlist: a
        // document from a future format version or another language
        // may carry keys this schema does not define, and should
        // still report as UnsupportedVersion/LanguageMismatch.
        CheckVersionAndLanguage(root);
        var envelope = Props(root,
            ["v", "lg", "sr", "sh", "fp", "gt", "st", "ic", "cl", "x"], "envelope");
        _ = RequiredInt(envelope, "v", "envelope");
        _ = RequiredInt(envelope, "lg", "envelope");

        var hasSource = envelope.ContainsKey("sr");
        var hasHash = envelope.ContainsKey("sh");
        if (hasSource && hasHash)
            throw Reject(FungeStateJsonWarningCode.ConflictingSource,
                "Both sr and sh are present; they are mutually exclusive.");
        if (!hasSource && !hasHash)
            throw Reject(FungeStateJsonWarningCode.MissingKey,
                "The envelope is missing the required key 'sr'.");
        if (!hasSource)
            throw Reject(FungeStateJsonWarningCode.HashOnlySource,
                "The document carries only the source hash (sh): " +
                "hash-only documents cannot be turned back into a token; " +
                "embed the source as sr.");
        var source = RequiredString(envelope, "sr", "envelope");
        if (source.Length == 0)
            throw Reject(FungeStateJsonWarningCode.InvalidSource,
                "The embedded source (sr) must not be empty.");
        if (source.Length > FungeStateTokenCodec.MaxSourceLength)
            throw Reject(FungeStateJsonWarningCode.LimitExceeded,
                $"The embedded source (sr) exceeds the maximum length of {FungeStateTokenCodec.MaxSourceLength} characters.");

        var fingerprintNames = ReadFingerprintNames(envelope);
        foreach (var name in fingerprintNames)
            instances.Add(FingerprintFactory.Create(name)!);
        ReadGates(envelope);
        var steps = OptionalLong(envelope, "st", 0,
            FungeStateTokenCodec.MaxSteps, "envelope");
        var inputConsumed = OptionalLong(envelope, "ic", 0,
            FungeStateTokenCodec.MaxInputConsumed, "envelope");
        var inputClosed = OptionalBool(envelope, "cl", "envelope");
        if (!envelope.TryGetValue("x", out var stateElement))
            throw Reject(FungeStateJsonWarningCode.MissingKey,
                "The envelope is missing the required key 'x'.");

        var (state, hasFingerprintState) = ReadState(
            stateElement, source, steps, instances, forceFingerprintState);
        var data = new FungeStateTokenData(
            source, null, fingerprintNames, steps, inputConsumed,
            inputClosed, FungeStateTokenGates.None, state);
        return (data, hasFingerprintState);
    }

    static string[] ReadFingerprintNames(Dictionary<string, JsonElement> envelope)
    {
        if (!envelope.TryGetValue("fp", out var element))
            return [];
        var items = ArrayItems(element, "fp",
            FungeStateTokenCodec.MaxFingerprintNames);
        var names = new string[items.Count];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].ValueKind != JsonValueKind.String)
                throw InvalidValue($"fp[{i}] must be a string.");
            var name = items[i].GetString()!;
            if (!FingerprintFactory.SandboxSafeNames.Contains(name))
                throw Reject(FungeStateJsonWarningCode.FingerprintNotAllowed,
                    FingerprintFactory.BlockedNames.Contains(name)
                        ? $"Fingerprint '{name}' performs filesystem, environment, or network I/O and cannot be issued from state JSON."
                        : "A fingerprint name in fp is not a sandbox-safe built-in fingerprint.");
            if (!seen.Add(name))
                throw InvalidValue($"fp names fingerprint '{name}' more than once.");
            names[i] = name;
        }
        return names;
    }

    static void ReadGates(Dictionary<string, JsonElement> envelope)
    {
        if (!envelope.TryGetValue("gt", out var element))
            return;
        var gates = Props(element, ["se", "fi", "fo"], "gt");
        foreach (var key in new[] { "se", "fi", "fo" })
        {
            if (OptionalBool(gates, key, "gt"))
                throw Reject(FungeStateJsonWarningCode.GatesNotAllowed,
                    $"Host-access gate gt.{key} is enabled: gates are " +
                    "refused when issuing a token from state JSON.");
        }
    }

    static (FungeExecutionState State, bool HasFingerprintState) ReadState(
        JsonElement element, string source, long steps,
        List<IFingerprint> instances, bool forceFingerprintState)
    {
        var x = Props(element,
            ["ni", "qt", "ec", "rs", "rd", "hb", "mn", "mx", "sc", "sct", "ip", "fs"],
            "x");
        if (x.TryGetValue("sct", out var sct))
        {
            _ = IntValue(sct, "x.sct");
            throw Reject(FungeStateJsonWarningCode.SpaceChangesTruncated,
                "x.sct is present: the changed-cell list (x.sc) was " +
                "truncated when the JSON was written, so the state is " +
                "incomplete and cannot be turned back into a token.");
        }
        var nextId = OptionalInt(x, "ni", 0, int.MaxValue, "x");
        if (nextId < 0)
            throw InvalidValue("x.ni must not be negative.");
        var quit = OptionalBool(x, "qt", "x");
        var exitCode = OptionalInt(x, "ec", 0, int.MaxValue, "x");
        var randomSeed = OptionalUInt(x, "rs", "x");
        var randomDraws = OptionalLong(x, "rd", 0,
            FungeStateTokenCodec.MaxRandomDraws, "x");
        var hasBounds = OptionalBool(x, "hb", "x");
        var spaceMin = OptionalVector(x, "mn", "x");
        var spaceMax = OptionalVector(x, "mx", "x");
        var spaceChanges = ReadSpaceChanges(x);
        var instructionPointers = ReadInstructionPointers(x, instances);
        var fingerprintStates = ReadFingerprintStates(x, instances);

        if (quit || instructionPointers.Length == 0)
            throw Reject(FungeStateJsonWarningCode.CompletedState,
                "The state is completed (the program quit or no " +
                "instruction pointers are live): a completed state " +
                "cannot be issued as a resumable token.");

        var ids = new HashSet<int>();
        foreach (var ip in instructionPointers)
        {
            if (ip.Id < 0 || ip.Id >= nextId || !ids.Add(ip.Id))
                throw InvalidValue(
                    "Instruction pointer IDs (x.ip[].id) must be unique, " +
                    "non-negative, and below x.ni.");
        }
        ValidateBounds(source, hasBounds, spaceMin, spaceMax, spaceChanges);

        var hasFingerprintState = HasFingerprintState(fingerprintStates);
        IReadOnlyList<FungeFingerprintState> appliedStates = [];
        if (hasFingerprintState && forceFingerprintState)
        {
            ValidateFingerprintStateShapes(fingerprintStates, instances);
            appliedStates = fingerprintStates;
        }
        else if (!hasFingerprintState)
        {
            // Entries are all empty: keeping the shells is lossless
            // and needs no force.
            appliedStates = fingerprintStates;
        }

        var state = new FungeExecutionState(
            steps, nextId, quit, exitCode, randomSeed, randomDraws,
            instructionPointers, spaceChanges, hasBounds,
            spaceMin, spaceMax, appliedStates);
        return (state, hasFingerprintState);
    }

    // Mirror the restoring processor's space validation against the
    // embedded source, so an issued token is not rejected on resume
    // for its bounds or changed cells.
    static void ValidateBounds(
        string source, bool hasBounds, FungeVector spaceMin,
        FungeVector spaceMax, FungeSpaceChange[] spaceChanges)
    {
        var space = FungeParser.Parse(source);
        if (!hasBounds)
        {
            if (space.HasBounds || spaceChanges.Length > 0)
                throw InvalidValue(
                    "x.hb is absent but the source establishes a bounding " +
                    "box or x.sc is non-empty; the state does not describe " +
                    "a restorable space.");
            return;
        }
        if (spaceMin.X > spaceMax.X || spaceMin.Y > spaceMax.Y
            || spaceMin.Z > spaceMax.Z)
            throw InvalidValue("x.mn must not exceed x.mx on any axis.");
        if (space.HasBounds
            && (spaceMin.X > space.MinX || spaceMin.Y > space.MinY
                || spaceMin.Z > space.MinZ || spaceMax.X < space.MaxX
                || spaceMax.Y < space.MaxY || spaceMax.Z < space.MaxZ))
            throw InvalidValue(
                "The bounding box (x.mn/x.mx) does not cover the source space.");
        var initial = space.SnapshotCells();
        var positions = new HashSet<FungeVector>();
        foreach (var change in spaceChanges)
        {
            if (!positions.Add(change.Position))
                throw InvalidValue("x.sc changes the same cell more than once.");
            if (change.Position.X < spaceMin.X || change.Position.Y < spaceMin.Y
                || change.Position.Z < spaceMin.Z
                || change.Position.X > spaceMax.X
                || change.Position.Y > spaceMax.Y
                || change.Position.Z > spaceMax.Z)
                throw InvalidValue("An x.sc cell lies outside the bounding box (x.mn/x.mx).");
            var initialCell = initial.TryGetValue(change.Position, out var cell)
                ? cell
                : ' ';
            if (change.Cell == initialCell)
                throw InvalidValue(
                    "An x.sc cell equals the source cell at that position; " +
                    "x.sc lists only cells differing from the starting space.");
        }
    }

    static FungeSpaceChange[] ReadSpaceChanges(
        Dictionary<string, JsonElement> x)
    {
        if (!x.TryGetValue("sc", out var element))
            return [];
        var items = ArrayItems(element, "x.sc",
            FungeStateTokenCodec.MaxSpaceChanges);
        var changes = new FungeSpaceChange[items.Count];
        for (var i = 0; i < items.Count; i++)
        {
            var change = Props(items[i], ["p", "c"], $"x.sc[{i}]");
            var position = RequiredVector(change, "p", $"x.sc[{i}]");
            var cell = OptionalInt(change, "c", 0, int.MaxValue,
                $"x.sc[{i}]");
            changes[i] = new FungeSpaceChange(position, cell);
        }
        return changes;
    }

    static FungeInstructionPointerState[] ReadInstructionPointers(
        Dictionary<string, JsonElement> x, List<IFingerprint> instances)
    {
        if (!x.TryGetValue("ip", out var element))
            return [];
        var items = ArrayItems(element, "x.ip",
            FungeStateTokenCodec.MaxInstructionPointers);
        var pointers = new FungeInstructionPointerState[items.Count];
        long cells = 0;
        long containers = 0;
        for (var i = 0; i < items.Count; i++)
        {
            var path = $"x.ip[{i}]";
            var ip = Props(items[i],
                ["id", "p", "d", "o", "md", "ss", "sy"], path);
            var id = OptionalInt(ip, "id", 0, int.MaxValue, path);
            var position = RequiredVector(ip, "p", path);
            var delta = RequiredVector(ip, "d", path);
            var offset = RequiredVector(ip, "o", path);
            var modes = OptionalInt(ip, "md", 0, 0b11111, path);
            if (modes < 0)
                throw InvalidValue($"{path}.md must not be negative.");
            if (!ip.TryGetValue("ss", out var stackStackElement))
                throw Reject(FungeStateJsonWarningCode.MissingKey,
                    $"{path} is missing the required key 'ss'.");
            var stackItems = ArrayItems(stackStackElement, $"{path}.ss",
                FungeStateTokenCodec.MaxStackCells);
            if (stackItems.Count == 0)
                throw InvalidValue($"{path}.ss must contain at least one stack.");
            containers += stackItems.Count;
            CheckStackBudget(cells, containers);
            var stackStack = new IReadOnlyList<int>[stackItems.Count];
            for (var s = 0; s < stackItems.Count; s++)
            {
                var cellItems = ArrayItems(stackItems[s], $"{path}.ss[{s}]",
                    FungeStateTokenCodec.MaxStackCells);
                cells += cellItems.Count;
                CheckStackBudget(cells, containers);
                var stack = new int[cellItems.Count];
                for (var c = 0; c < cellItems.Count; c++)
                    stack[c] = IntValue(cellItems[c], $"{path}.ss[{s}][{c}]");
                stackStack[s] = stack;
            }
            var semantics = ReadSemantics(ip, path, instances,
                ref cells, ref containers);
            pointers[i] = new FungeInstructionPointerState(
                id, position, delta, offset,
                StringMode: (modes & 1) != 0,
                HoverMode: (modes & 2) != 0,
                InvertMode: (modes & 4) != 0,
                QueueMode: (modes & 8) != 0,
                SwitchMode: (modes & 16) != 0,
                stackStack, semantics);
        }
        return pointers;
    }

    static void CheckStackBudget(long cells, long containers)
    {
        if (cells > FungeStateTokenCodec.MaxStackCells
            || containers > FungeStateTokenCodec.MaxStackCells)
            throw Reject(FungeStateJsonWarningCode.LimitExceeded,
                "The stack stacks and semantics exceed the state token cell limit.");
    }

    static FungeSemanticsStack[] ReadSemantics(
        Dictionary<string, JsonElement> ip, string path,
        List<IFingerprint> instances, ref long cells, ref long containers)
    {
        if (!ip.TryGetValue("sy", out var element))
            return [];
        var items = ArrayItems(element, $"{path}.sy", 26);
        containers += items.Count;
        CheckStackBudget(cells, containers);
        var stacks = new FungeSemanticsStack[items.Count];
        var letters = new HashSet<char>();
        for (var i = 0; i < items.Count; i++)
        {
            var stackPath = $"{path}.sy[{i}]";
            var stack = Props(items[i], ["l", "i"], stackPath);
            var letter = RequiredLetter(stack, "l", stackPath);
            if (!letters.Add(letter))
                throw InvalidValue($"{path}.sy overrides letter '{letter}' more than once.");
            if (!stack.TryGetValue("i", out var instructionsElement))
                throw InvalidValue(
                    $"{stackPath}.i is absent: a semantics stack with no " +
                    "loaded instructions cannot be restored.");
            var instructionItems = ArrayItems(instructionsElement,
                $"{stackPath}.i", FungeStateTokenCodec.MaxStackCells);
            if (instructionItems.Count == 0)
                throw InvalidValue(
                    $"{stackPath}.i is empty: a semantics stack with no " +
                    "loaded instructions cannot be restored.");
            cells += instructionItems.Count;
            CheckStackBudget(cells, containers);
            var instructions = new FungeSemanticsInstruction[instructionItems.Count];
            for (var j = 0; j < instructionItems.Count; j++)
            {
                var instructionPath = $"{stackPath}.i[{j}]";
                var instruction = Props(instructionItems[j], ["h", "l"], instructionPath);
                if (!instruction.TryGetValue("h", out var handprintElement))
                    throw Reject(FungeStateJsonWarningCode.MissingKey,
                        $"{instructionPath} is missing the required key 'h'.");
                var handprint = IntValue(handprintElement, $"{instructionPath}.h");
                var instructionLetter = RequiredLetter(instruction, "l", instructionPath);
                if (handprint != 0)
                {
                    if (instances.FirstOrDefault(
                            candidate => candidate.Handprint == handprint)
                        is not { } fingerprint)
                        throw Reject(FungeStateJsonWarningCode.FingerprintNotAllowed,
                            $"{instructionPath}.h does not name an enabled " +
                            "sandbox-safe fingerprint (enable it in fp first).");
                    if (!fingerprint.Instructions.ContainsKey(instructionLetter))
                        throw InvalidValue(
                            $"{instructionPath} names an instruction letter " +
                            "the fingerprint does not provide.");
                }
                instructions[j] = new FungeSemanticsInstruction(
                    handprint, instructionLetter);
            }
            stacks[i] = new FungeSemanticsStack(letter, instructions);
        }
        return stacks;
    }

    static FungeFingerprintState[] ReadFingerprintStates(
        Dictionary<string, JsonElement> x, List<IFingerprint> instances)
    {
        if (!x.TryGetValue("fs", out var element))
            return [];
        var items = ArrayItems(element, "x.fs",
            FungeStateTokenCodec.MaxFingerprintNames);
        var states = new FungeFingerprintState[items.Count];
        var handprints = new HashSet<int>();
        long entries = 0;
        long values = 0;
        for (var i = 0; i < items.Count; i++)
        {
            var path = $"x.fs[{i}]";
            var state = Props(items[i], ["h", "e"], path);
            if (!state.TryGetValue("h", out var handprintElement))
                throw Reject(FungeStateJsonWarningCode.MissingKey,
                    $"{path} is missing the required key 'h'.");
            var handprint = IntValue(handprintElement, $"{path}.h");
            if (!instances.Any(candidate => candidate.Handprint == handprint))
                throw Reject(FungeStateJsonWarningCode.FingerprintNotAllowed,
                    $"{path}.h does not name an enabled sandbox-safe " +
                    "fingerprint (enable it in fp first).");
            if (!handprints.Add(handprint))
                throw InvalidValue("x.fs carries the same fingerprint more than once.");
            var entryItems = state.TryGetValue("e", out var entriesElement)
                ? ArrayItems(entriesElement, $"{path}.e",
                    FungeStateTokenCodec.MaxFingerprintStateEntries)
                : [];
            entries += entryItems.Count;
            if (entries > FungeStateTokenCodec.MaxFingerprintStateEntries)
                throw Reject(FungeStateJsonWarningCode.LimitExceeded,
                    "The fingerprint state exceeds the state token entry limit.");
            var stateEntries = new FingerprintStateEntry[entryItems.Count];
            var keys = new HashSet<long>();
            for (var e = 0; e < entryItems.Count; e++)
            {
                var entryPath = $"{path}.e[{e}]";
                var entry = Props(entryItems[e], ["k", "v"], entryPath);
                var key = OptionalLong(entry, "k", long.MinValue,
                    long.MaxValue, entryPath);
                if (!keys.Add(key))
                    throw InvalidValue($"{path}.e repeats an entry key.");
                var valueItems = entry.TryGetValue("v", out var valuesElement)
                    ? ArrayItems(valuesElement, $"{entryPath}.v",
                        FungeStateTokenCodec.MaxFingerprintStateValues)
                    : [];
                values += valueItems.Count + 1;
                if (values > FungeStateTokenCodec.MaxFingerprintStateValues)
                    throw Reject(FungeStateJsonWarningCode.LimitExceeded,
                        "The fingerprint state exceeds the state token value limit.");
                var entryValues = new long[valueItems.Count];
                for (var v = 0; v < valueItems.Count; v++)
                    entryValues[v] = LongValue(valueItems[v], $"{entryPath}.v[{v}]");
                stateEntries[e] = new FingerprintStateEntry(key, entryValues);
            }
            states[i] = new FungeFingerprintState(handprint, stateEntries);
        }
        return states;
    }

    // Under --force the fingerprint state must at least be a shape
    // each fingerprint accepts: dry-run RestoreState on the fresh
    // instances created for validation (they are disposed after).
    static void ValidateFingerprintStateShapes(
        FungeFingerprintState[] fingerprintStates, List<IFingerprint> instances)
    {
        foreach (var fingerprintState in fingerprintStates)
        {
            var fingerprint = instances.First(
                candidate => candidate.Handprint == fingerprintState.Handprint);
            if (fingerprint is not IFingerprintStateCapture capture)
            {
                if (fingerprintState.Entries.Count > 0)
                    throw InvalidValue(
                        "x.fs carries state for a fingerprint that cannot restore it.");
                continue;
            }
            try
            {
                capture.RestoreState(fingerprintState.Entries);
            }
            catch (Exception ex) when (ex is ArgumentException
                or InvalidOperationException or FormatException
                or OverflowException)
            {
                throw InvalidValue(
                    $"x.fs state for the fingerprint was rejected: {ex.Message}");
            }
        }
    }

    // ── Deep equality for the round-trip check ───────────────────────

    static bool DataEquals(FungeStateTokenData a, FungeStateTokenData b)
        => a.Source == b.Source
            && a.Fingerprints.SequenceEqual(b.Fingerprints)
            && a.Steps == b.Steps
            && a.InputConsumed == b.InputConsumed
            && a.InputClosed == b.InputClosed
            && a.Gates == b.Gates
            && StateEquals(a.ExecutionState, b.ExecutionState);

    static bool StateEquals(FungeExecutionState a, FungeExecutionState b)
        => a.Steps == b.Steps
            && a.NextInstructionPointerId == b.NextInstructionPointerId
            && a.Quit == b.Quit
            && a.ExitCode == b.ExitCode
            && a.RandomSeed == b.RandomSeed
            && a.RandomDraws == b.RandomDraws
            && a.HasSpaceBounds == b.HasSpaceBounds
            && a.SpaceMin.Equals(b.SpaceMin)
            && a.SpaceMax.Equals(b.SpaceMax)
            && a.SpaceChanges.SequenceEqual(b.SpaceChanges)
            && a.InstructionPointers.Count == b.InstructionPointers.Count
            && a.InstructionPointers.Zip(b.InstructionPointers)
                .All(static pair => PointerEquals(pair.First, pair.Second))
            && a.FingerprintStates.Count == b.FingerprintStates.Count
            && a.FingerprintStates.Zip(b.FingerprintStates)
                .All(static pair => pair.First.Handprint == pair.Second.Handprint
                    && pair.First.Entries.Count == pair.Second.Entries.Count
                    && pair.First.Entries.Zip(pair.Second.Entries)
                        .All(static entry => entry.First.Key == entry.Second.Key
                            && entry.First.Values.SequenceEqual(entry.Second.Values)));

    static bool PointerEquals(
        FungeInstructionPointerState a, FungeInstructionPointerState b)
        => a.Id == b.Id
            && a.Position.Equals(b.Position)
            && a.Delta.Equals(b.Delta)
            && a.Offset.Equals(b.Offset)
            && a.StringMode == b.StringMode
            && a.HoverMode == b.HoverMode
            && a.InvertMode == b.InvertMode
            && a.QueueMode == b.QueueMode
            && a.SwitchMode == b.SwitchMode
            && a.StackStack.Count == b.StackStack.Count
            && a.StackStack.Zip(b.StackStack)
                .All(static pair => pair.First.SequenceEqual(pair.Second))
            && a.Semantics.Count == b.Semantics.Count
            && a.Semantics.Zip(b.Semantics)
                .All(static pair => pair.First.Letter == pair.Second.Letter
                    && pair.First.Instructions.SequenceEqual(
                        pair.Second.Instructions));

    // ── JSON field helpers ───────────────────────────────────────────

    sealed class RejectException(
        FungeStateJsonWarningCode code, string message) : Exception(message)
    {
        internal FungeStateJsonWarningCode Code { get; } = code;
    }

    static RejectException Reject(FungeStateJsonWarningCode code, string message)
        => new(code, message);

    static RejectException InvalidValue(string message)
        => new(FungeStateJsonWarningCode.InvalidValue, message);

    static Dictionary<string, JsonElement> Props(
        JsonElement element, string[] allowedKeys, string path)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw InvalidValue($"{path} must be an object.");
        var props = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!allowedKeys.Contains(property.Name))
                throw Reject(FungeStateJsonWarningCode.UnknownKey,
                    $"{path} carries an unknown key{KeySuffix(property.Name)}.");
            if (!props.TryAdd(property.Name, property.Value))
                throw Reject(FungeStateJsonWarningCode.DuplicateKey,
                    $"{path} carries the key '{property.Name}' more than once.");
        }
        return props;
    }

    // Name an offending key only when it is short printable ASCII,
    // so a hostile key cannot smuggle control or bidi characters
    // into stderr or an MCP result.
    static string KeySuffix(string key)
        => key.Length is > 0 and <= 16
            && key.All(static c => c is >= '!' and <= '~' and not '\'')
            ? $" '{key}'"
            : string.Empty;

    static IReadOnlyList<JsonElement> ArrayItems(
        JsonElement element, string path, int maxCount)
    {
        if (element.ValueKind != JsonValueKind.Array)
            throw InvalidValue($"{path} must be an array.");
        if (element.GetArrayLength() > maxCount)
            throw Reject(FungeStateJsonWarningCode.LimitExceeded,
                $"{path} exceeds the maximum of {maxCount} entries.");
        return [.. element.EnumerateArray()];
    }

    static int IntValue(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Number
            || !element.TryGetInt32(out var value))
            throw InvalidValue($"{path} must be a 32-bit integer.");
        return value;
    }

    static long LongValue(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Number
            || !element.TryGetInt64(out var value))
            throw InvalidValue($"{path} must be a 64-bit integer.");
        return value;
    }

    static int RequiredInt(
        Dictionary<string, JsonElement> props, string key, string path)
        => props.TryGetValue(key, out var element)
            ? IntValue(element, $"{path}.{key}")
            : throw Reject(FungeStateJsonWarningCode.MissingKey,
                $"{path} is missing the required key '{key}'.");

    static string RequiredString(
        Dictionary<string, JsonElement> props, string key, string path)
    {
        if (!props.TryGetValue(key, out var element))
            throw Reject(FungeStateJsonWarningCode.MissingKey,
                $"{path} is missing the required key '{key}'.");
        if (element.ValueKind != JsonValueKind.String)
            throw InvalidValue($"{path}.{key} must be a string.");
        return element.GetString()!;
    }

    static char RequiredLetter(
        Dictionary<string, JsonElement> props, string key, string path)
    {
        var value = RequiredString(props, key, path);
        if (value.Length != 1 || value[0] is < 'A' or > 'Z')
            throw InvalidValue($"{path}.{key} must be a single letter A-Z.");
        return value[0];
    }

    static bool OptionalBool(
        Dictionary<string, JsonElement> props, string key, string path)
    {
        if (!props.TryGetValue(key, out var element))
            return false;
        if (element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw InvalidValue($"{path}.{key} must be a boolean.");
        return element.GetBoolean();
    }

    static int OptionalInt(
        Dictionary<string, JsonElement> props, string key, int defaultValue,
        int maxValue, string path)
    {
        if (!props.TryGetValue(key, out var element))
            return defaultValue;
        var value = IntValue(element, $"{path}.{key}");
        if (value > maxValue)
            throw Reject(FungeStateJsonWarningCode.LimitExceeded,
                $"{path}.{key} exceeds the maximum of {maxValue}.");
        return value;
    }

    static uint OptionalUInt(
        Dictionary<string, JsonElement> props, string key, string path)
    {
        if (!props.TryGetValue(key, out var element))
            return 0;
        if (element.ValueKind != JsonValueKind.Number
            || !element.TryGetUInt32(out var value))
            throw InvalidValue($"{path}.{key} must be an unsigned 32-bit integer.");
        return value;
    }

    static long OptionalLong(
        Dictionary<string, JsonElement> props, string key, long minValue,
        long maxValue, string path)
    {
        if (!props.TryGetValue(key, out var element))
            return 0;
        var value = LongValue(element, $"{path}.{key}");
        if (value < minValue)
            throw InvalidValue($"{path}.{key} must not be below {minValue}.");
        if (value > maxValue)
            throw Reject(FungeStateJsonWarningCode.LimitExceeded,
                $"{path}.{key} exceeds the maximum of {maxValue}.");
        return value;
    }

    static FungeVector RequiredVector(
        Dictionary<string, JsonElement> props, string key, string path)
        => props.TryGetValue(key, out var element)
            ? VectorValue(element, $"{path}.{key}")
            : throw Reject(FungeStateJsonWarningCode.MissingKey,
                $"{path} is missing the required key '{key}'.");

    static FungeVector OptionalVector(
        Dictionary<string, JsonElement> props, string key, string path)
        => props.TryGetValue(key, out var element)
            ? VectorValue(element, $"{path}.{key}")
            : new FungeVector(0, 0, 0);

    static FungeVector VectorValue(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Array
            || element.GetArrayLength() != 3)
            throw InvalidValue($"{path} must be a [x, y, z] vector.");
        var items = ArrayItems(element, path, 3);
        return new FungeVector(
            IntValue(items[0], $"{path}[0]"),
            IntValue(items[1], $"{path}[1]"),
            IntValue(items[2], $"{path}[2]"));
    }
}
