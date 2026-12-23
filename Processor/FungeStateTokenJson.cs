using Esolang.Funge.Parser;
using System.ComponentModel;
using System.Text;
using System.Text.Json;
using System.Text.Encodings.Web;
using System.Text.Json.Serialization;

namespace Esolang.Funge.Processor;

// State-token-to-JSON view, shared by the CLI `state` subcommand
// and the MCP `funge_state` tool. The JSON shape is the
// cross-language state envelope duplicated on the language side
// (the shared Abstractions envelope type cannot be used until the
// next Abstractions release reaches the language CI): short 1-2
// character keys declared with JsonPropertyName, null/false/0
// omitted (a missing key reads as the default), vectors as
// [x, y, z] arrays. The JSON-to-token direction lives in the
// Step layer (the CLI `state --from-json` surface), because it
// needs the fingerprint instances and allowlist; this file only
// renders the envelope.

/// <summary>
/// Host-access gates in the state JSON envelope (<c>gt</c>), audit
/// information showing which host access the token's execution had
/// enabled. Only enabled gates are present; a missing key means the
/// gate was disabled.
/// </summary>
/// <param name="SystemExecution">Whether <c>=</c> system execution was enabled (<c>se</c>).</param>
/// <param name="FileInput">Whether <c>i</c> file input was enabled (<c>fi</c>).</param>
/// <param name="FileOutput">Whether <c>o</c> file output was enabled (<c>fo</c>).</param>
public sealed record FungeStateJsonGates(
    [property: JsonPropertyName("se")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("se: whether = system execution was enabled; omitted when disabled.")]
    bool? SystemExecution,
    [property: JsonPropertyName("fi")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("fi: whether i file input was enabled; omitted when disabled.")]
    bool? FileInput,
    [property: JsonPropertyName("fo")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("fo: whether o file output was enabled; omitted when disabled.")]
    bool? FileOutput);

/// <summary>
/// One changed funge-space cell in the state JSON (<c>sc</c> entries):
/// the cell position and its current value.
/// </summary>
/// <param name="Position">Cell position as <c>[x, y, z]</c> (<c>p</c>).</param>
/// <param name="Cell">Current cell value (<c>c</c>); omitted when 0.</param>
public sealed record FungeStateJsonSpaceChange(
    [property: JsonPropertyName("p")]
    [property: Description("p: cell position as [x, y, z].")]
    int[] Position,
    [property: JsonPropertyName("c")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("c: current cell value; omitted when 0.")]
    int? Cell);

/// <summary>
/// One loaded fingerprint instruction in the state JSON semantics
/// stacks: the handprint it came from and its letter there.
/// </summary>
/// <param name="Handprint">Handprint of the fingerprint the instruction came from (<c>h</c>).</param>
/// <param name="Letter">Letter the instruction is registered under in that fingerprint (<c>l</c>).</param>
public sealed record FungeStateJsonSemanticsInstruction(
    [property: JsonPropertyName("h")]
    [property: Description("h: handprint of the fingerprint the instruction came from.")]
    int Handprint,
    [property: JsonPropertyName("l")]
    [property: Description("l: letter the instruction is registered under in that fingerprint.")]
    string Letter);

/// <summary>
/// The semantics stack for one letter of one instruction pointer in
/// the state JSON (<c>sy</c> entries), bottom entry first.
/// </summary>
/// <param name="Letter">The letter whose semantics are overridden (<c>l</c>).</param>
/// <param name="Instructions">Loaded instructions, bottom first (<c>i</c>); omitted when empty.</param>
public sealed record FungeStateJsonSemanticsStack(
    [property: JsonPropertyName("l")]
    [property: Description("l: the letter whose semantics are overridden.")]
    string Letter,
    [property: JsonPropertyName("i")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("i: loaded instructions, bottom first (last is active); omitted when empty.")]
    FungeStateJsonSemanticsInstruction[]? Instructions);

/// <summary>
/// One instruction pointer in the state JSON (<c>ip</c> entries),
/// positioned at the next cell it will execute.
/// </summary>
/// <param name="Id">Instruction pointer ID (<c>id</c>); omitted when 0.</param>
/// <param name="Position">Position of the next cell to execute, as <c>[x, y, z]</c> (<c>p</c>).</param>
/// <param name="Delta">Movement delta as <c>[x, y, z]</c> (<c>d</c>).</param>
/// <param name="Offset">Storage offset as <c>[x, y, z]</c> (<c>o</c>).</param>
/// <param name="Modes">Mode bitmask (<c>md</c>): string 1, hover 2, invert 4, queue 8, switch 16; omitted when 0.</param>
/// <param name="StackStack">Stack stack, bottom stack first, each stack bottom element first (<c>ss</c>).</param>
/// <param name="Semantics">Loaded fingerprint semantics per letter (<c>sy</c>); omitted when none.</param>
public sealed record FungeStateJsonInstructionPointer(
    [property: JsonPropertyName("id")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("id: instruction pointer ID; omitted when 0.")]
    int? Id,
    [property: JsonPropertyName("p")]
    [property: Description("p: position of the next cell to execute, as [x, y, z].")]
    int[] Position,
    [property: JsonPropertyName("d")]
    [property: Description("d: movement delta as [x, y, z].")]
    int[] Delta,
    [property: JsonPropertyName("o")]
    [property: Description("o: storage offset as [x, y, z].")]
    int[] Offset,
    [property: JsonPropertyName("md")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("md: mode bitmask (string 1, hover 2, invert 4, queue 8, switch 16); omitted when 0.")]
    int? Modes,
    [property: JsonPropertyName("ss")]
    [property: Description("ss: stack stack, bottom stack first, each stack bottom element first.")]
    int[][] StackStack,
    [property: JsonPropertyName("sy")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("sy: loaded fingerprint semantics per letter; omitted when none.")]
    FungeStateJsonSemanticsStack[]? Semantics);

/// <summary>
/// One captured fingerprint-state entry in the state JSON: a key and
/// its flat integer values, whose shape is fingerprint-defined.
/// </summary>
/// <param name="Key">Entry key, typically an instruction pointer ID (<c>k</c>); omitted when 0.</param>
/// <param name="Values">Flat integer values (<c>v</c>); omitted when empty.</param>
public sealed record FungeStateJsonFingerprintStateEntry(
    [property: JsonPropertyName("k")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("k: entry key, typically an instruction pointer ID; omitted when 0.")]
    long? Key,
    [property: JsonPropertyName("v")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("v: flat integer values, fingerprint-defined shape; omitted when empty.")]
    long[]? Values);

/// <summary>
/// Captured internal state of one fingerprint in the state JSON
/// (<c>fs</c> entries).
/// </summary>
/// <param name="Handprint">Handprint of the fingerprint (<c>h</c>).</param>
/// <param name="Entries">Captured entries (<c>e</c>); omitted when empty.</param>
public sealed record FungeStateJsonFingerprintState(
    [property: JsonPropertyName("h")]
    [property: Description("h: handprint of the fingerprint.")]
    int Handprint,
    [property: JsonPropertyName("e")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("e: captured entries; omitted when empty.")]
    FungeStateJsonFingerprintStateEntry[]? Entries);

/// <summary>
/// The Funge-specific state object of the state JSON envelope
/// (<c>x</c>): everything in the token's execution state except the
/// step count, which the envelope carries as <c>st</c>.
/// </summary>
/// <param name="NextInstructionPointerId">ID the next split child will receive (<c>ni</c>); omitted when 0.</param>
/// <param name="Quit">Whether the program already quit with <c>q</c> (<c>qt</c>); omitted when false.</param>
/// <param name="ExitCode">Exit code when quit (<c>ec</c>); omitted when 0.</param>
/// <param name="RandomSeed">Seed of the current random sequence (<c>rs</c>); omitted when 0.</param>
/// <param name="RandomDraws">Raw random draws consumed from that sequence (<c>rd</c>); omitted when 0.</param>
/// <param name="HasSpaceBounds">Whether the funge-space bounding box has been established (<c>hb</c>); omitted when false.</param>
/// <param name="SpaceMin">Least point of the bounding box as <c>[x, y, z]</c> (<c>mn</c>); omitted when no bounds and the point is the origin.</param>
/// <param name="SpaceMax">Greatest point of the bounding box as <c>[x, y, z]</c> (<c>mx</c>); omitted when no bounds and the point is the origin.</param>
/// <param name="SpaceChanges">Cells differing from the starting space (<c>sc</c>), at most <see cref="FungeStateTokenJson.MaxSpaceChangesInJson"/> entries; omitted when none.</param>
/// <param name="SpaceChangesTotal">Total changed-cell count (<c>sct</c>), present only when <c>sc</c> was truncated to the cap.</param>
/// <param name="InstructionPointers">Live instruction pointers in execution order (<c>ip</c>); omitted when none.</param>
/// <param name="FingerprintStates">Internal state of the stateful fingerprints (<c>fs</c>); omitted when none.</param>
public sealed record FungeStateJsonState(
    [property: JsonPropertyName("ni")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("ni: ID the next split (t) child will receive; omitted when 0.")]
    int? NextInstructionPointerId,
    [property: JsonPropertyName("qt")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("qt: whether the program already quit with q; omitted when false.")]
    bool? Quit,
    [property: JsonPropertyName("ec")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("ec: exit code recorded with the state (meaningful when qt is true); omitted when 0.")]
    int? ExitCode,
    [property: JsonPropertyName("rs")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("rs: seed of the current random sequence; omitted when 0.")]
    uint? RandomSeed,
    [property: JsonPropertyName("rd")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("rd: raw random draws consumed from that sequence; omitted when 0.")]
    long? RandomDraws,
    [property: JsonPropertyName("hb")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("hb: whether the funge-space bounding box (LSAB) has been established; omitted when false.")]
    bool? HasSpaceBounds,
    [property: JsonPropertyName("mn")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("mn: least point of the bounding box as [x, y, z]; omitted when hb is absent and the point is the origin.")]
    int[]? SpaceMin,
    [property: JsonPropertyName("mx")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("mx: greatest point of the bounding box as [x, y, z]; omitted when hb is absent and the point is the origin.")]
    int[]? SpaceMax,
    [property: JsonPropertyName("sc")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("sc: cells differing from the starting space, at most 100000 entries (see sct); omitted when none.")]
    FungeStateJsonSpaceChange[]? SpaceChanges,
    [property: JsonPropertyName("sct")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("sct: total changed-cell count, present only when sc was truncated to 100000 entries.")]
    int? SpaceChangesTotal,
    [property: JsonPropertyName("ip")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("ip: live instruction pointers in execution order, next to execute first; omitted when none.")]
    FungeStateJsonInstructionPointer[]? InstructionPointers,
    [property: JsonPropertyName("fs")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("fs: internal state of the stateful fingerprints; omitted when none.")]
    FungeStateJsonFingerprintState[]? FingerprintStates);

/// <summary>
/// The common state JSON envelope for a Funge state token, as printed
/// by the CLI <c>state</c> subcommand and returned by the MCP
/// <c>funge_state</c> tool. Keys are 1-2 characters; optional
/// null/false/0 values are omitted, so a missing key reads as the
/// default. The fingerprint list (<c>fp</c>) and gates (<c>gt</c>)
/// are always present as audit information, even when empty, as
/// are the structural keys (<c>v</c>, <c>lg</c>, <c>x</c>, and
/// inside it positions, handprints, and stack stacks).
/// </summary>
/// <param name="FormatVersion">State JSON format version (<c>v</c>), currently 1.</param>
/// <param name="Language">Language tag (<c>lg</c>): 3 for Funge (the 1-based state-token language enum).</param>
/// <param name="Source">Embedded source (<c>sr</c>), when the token embeds it.</param>
/// <param name="SourceHash">Source hash as lowercase hex (<c>sh</c>), for a hash-only token.</param>
/// <param name="Fingerprints">Names of the fingerprints enabled for the execution (<c>fp</c>), always present.</param>
/// <param name="Gates">Host-access gates in effect (<c>gt</c>), always present; only enabled gates appear inside.</param>
/// <param name="Steps">Cumulative completed steps (<c>st</c>); omitted when 0.</param>
/// <param name="InputConsumed">Cumulative input characters consumed (<c>ic</c>); omitted when 0.</param>
/// <param name="InputClosed">Whether the input stream was declared closed (<c>cl</c>); omitted when false.</param>
/// <param name="State">The Funge-specific execution state (<c>x</c>).</param>
public sealed record FungeStateJsonEnvelope(
    [property: JsonPropertyName("v")]
    [property: Description("v: state JSON format version, currently 1.")]
    int FormatVersion,
    [property: JsonPropertyName("lg")]
    [property: Description("lg: language tag, 3 for Funge (1-based state-token language enum).")]
    int Language,
    [property: JsonPropertyName("sr")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("sr: embedded source, present only when the token embeds it.")]
    string? Source,
    [property: JsonPropertyName("sh")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("sh: source hash as lowercase hex, present only for a hash-only token.")]
    string? SourceHash,
    [property: JsonPropertyName("fp")]
    [property: Description("fp: names of the fingerprints enabled for the execution, always present (audit information).")]
    string[] Fingerprints,
    [property: JsonPropertyName("gt")]
    [property: Description("gt: host-access gates in effect, always present (audit information); only enabled gates appear inside.")]
    FungeStateJsonGates Gates,
    [property: JsonPropertyName("st")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("st: cumulative completed steps; omitted when 0.")]
    long? Steps,
    [property: JsonPropertyName("ic")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("ic: cumulative input characters consumed; omitted when 0.")]
    long? InputConsumed,
    [property: JsonPropertyName("cl")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("cl: whether the input stream was declared closed; omitted when false.")]
    bool? InputClosed,
    [property: JsonPropertyName("x")]
    [property: Description("x: the Funge-specific execution state.")]
    FungeStateJsonState State);

/// <summary>
/// Converts a Funge state token to its JSON view (the
/// <see cref="FungeStateJsonEnvelope"/> shape), for inspection,
/// debugging, and audit (which fingerprints and host-access gates
/// a token carries). The reverse direction (JSON back into a
/// token) is the CLI <c>state --from-json</c> surface; it is not
/// part of this type.
/// </summary>
public static class FungeStateTokenJson
{
    /// <summary>
    /// Maximum changed funge-space cells (<c>sc</c>) written to the
    /// JSON. A token can carry up to 2,000,000 changed cells, which
    /// would expand to tens of megabytes of JSON; past this cap the
    /// first <see cref="MaxSpaceChangesInJson"/> entries are written
    /// and <c>sct</c> reports the total. Every other field is
    /// bounded by the token decode caps.
    /// </summary>
    public const int MaxSpaceChangesInJson = 100_000;

    // Funge in the shared 1-based state-token language enum
    // (Brainfuck 1, Piet 2, Funge 3, Whitespace 4).
    const int LanguageTag = 3;

    /// <summary>
    /// Decodes a state token and renders its JSON envelope.
    /// Decoding validates the token exactly as resuming would, but
    /// nothing is executed and no host policy (fingerprint allowlist,
    /// gate rejection) is applied: the point is to see what the
    /// token carries.
    /// </summary>
    /// <param name="token">The state token, exactly as issued.</param>
    /// <param name="cancellationToken">Checked during token decoding.</param>
    /// <returns>The JSON envelope object.</returns>
    /// <exception cref="FungeStateTokenException">The token is malformed, from another language or format version, or past a size limit.</exception>
    /// <exception cref="OperationCanceledException">The cancellation token was cancelled during decoding.</exception>
    public static FungeStateJsonEnvelope FromToken(
        string token, CancellationToken cancellationToken = default)
        => FromData(FungeStateTokenCodec.Decode(token, cancellationToken).Data);

    /// <summary>
    /// Renders already-decoded token contents as the JSON envelope
    /// object.
    /// </summary>
    /// <param name="data">The decoded token contents.</param>
    /// <returns>The JSON envelope object.</returns>
    public static FungeStateJsonEnvelope FromData(FungeStateTokenData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var state = data.ExecutionState;
        var spaceChanges = state.SpaceChanges;
        var truncated = spaceChanges.Count > MaxSpaceChangesInJson;
        return new FungeStateJsonEnvelope(
            FormatVersion: 1,
            Language: LanguageTag,
            Source: data.Source,
            SourceHash: data.SourceHash is null
                ? null
                : Convert.ToHexString(data.SourceHash).ToLowerInvariant(),
            Fingerprints: [.. data.Fingerprints],
            Gates: new FungeStateJsonGates(
                TrueOrNull(data.Gates.SystemExecution),
                TrueOrNull(data.Gates.FileInput),
                TrueOrNull(data.Gates.FileOutput)),
            Steps: NonZeroOrNull(data.Steps),
            InputConsumed: NonZeroOrNull(data.InputConsumed),
            InputClosed: TrueOrNull(data.InputClosed),
            State: new FungeStateJsonState(
                NextInstructionPointerId: NonZeroOrNull(state.NextInstructionPointerId),
                Quit: TrueOrNull(state.Quit),
                ExitCode: NonZeroOrNull(state.ExitCode),
                RandomSeed: state.RandomSeed == 0 ? null : state.RandomSeed,
                RandomDraws: NonZeroOrNull(state.RandomDraws),
                HasSpaceBounds: TrueOrNull(state.HasSpaceBounds),
                SpaceMin: BoundsOrNull(state.HasSpaceBounds, state.SpaceMin),
                SpaceMax: BoundsOrNull(state.HasSpaceBounds, state.SpaceMax),
                SpaceChanges: spaceChanges.Count == 0
                    ? null
                    : [.. spaceChanges.Take(MaxSpaceChangesInJson).Select(static change =>
                        new FungeStateJsonSpaceChange(
                            Vector(change.Position), NonZeroOrNull(change.Cell)))],
                SpaceChangesTotal: truncated ? spaceChanges.Count : null,
                InstructionPointers: state.InstructionPointers.Count == 0
                    ? null
                    : [.. state.InstructionPointers.Select(InstructionPointer)],
                FingerprintStates: state.FingerprintStates.Count == 0
                    ? null
                    : [.. state.FingerprintStates.Select(static fingerprintState =>
                        new FungeStateJsonFingerprintState(
                            fingerprintState.Handprint,
                            fingerprintState.Entries.Count == 0
                                ? null
                                : [.. fingerprintState.Entries.Select(static entry =>
                                    new FungeStateJsonFingerprintStateEntry(
                                        NonZeroOrNull(entry.Key),
                                        entry.Values.Count == 0
                                            ? null
                                            : [.. entry.Values]))]))]));
    }

    /// <summary>
    /// Serializes an envelope to compact JSON text, the exact shape
    /// the CLI <c>state</c> subcommand prints. Escaping is relaxed
    /// (only the JSON-required escapes), so the text is not safe to
    /// embed unescaped in HTML or a script element.
    /// </summary>
    /// <param name="envelope">The envelope to serialize.</param>
    /// <returns>Compact JSON text.</returns>
    public static string Serialize(FungeStateJsonEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        // Relaxed escaping: the JSON is printed to stdout or
        // returned as structured content, never embedded in HTML,
        // and the default encoder would inflate Funge source (for
        // example "12+.@" with the plus sign escaped) against the
        // size goal of the short-key shape.
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }))
        {
            JsonSerializer.Serialize(
                writer, envelope,
                FungeStateJsonContext.Default.FungeStateJsonEnvelope);
        }
        return Encoding.UTF8.GetString(
            stream.TryGetBuffer(out var buffer)
                ? buffer.AsSpan()
                : stream.ToArray());
    }

    static FungeStateJsonInstructionPointer InstructionPointer(
        FungeInstructionPointerState ip)
    {
        var modes = (ip.StringMode ? 1 : 0)
            | (ip.HoverMode ? 2 : 0)
            | (ip.InvertMode ? 4 : 0)
            | (ip.QueueMode ? 8 : 0)
            | (ip.SwitchMode ? 16 : 0);
        return new FungeStateJsonInstructionPointer(
            Id: NonZeroOrNull(ip.Id),
            Position: Vector(ip.Position),
            Delta: Vector(ip.Delta),
            Offset: Vector(ip.Offset),
            Modes: NonZeroOrNull(modes),
            StackStack: [.. ip.StackStack.Select(static stack => stack.ToArray())],
            Semantics: ip.Semantics.Count == 0
                ? null
                : [.. ip.Semantics.Select(static semantics =>
                    new FungeStateJsonSemanticsStack(
                        semantics.Letter.ToString(),
                        semantics.Instructions.Count == 0
                            ? null
                            : [.. semantics.Instructions.Select(static instruction =>
                                new FungeStateJsonSemanticsInstruction(
                                    instruction.Handprint,
                                    instruction.Letter.ToString()))]))]);
    }

    static int[] Vector(FungeVector vector) => [vector.X, vector.Y, vector.Z];

    static int[]? BoundsOrNull(bool hasBounds, FungeVector vector)
        => hasBounds || vector.X != 0 || vector.Y != 0 || vector.Z != 0
            ? Vector(vector)
            : null;

    static bool? TrueOrNull(bool value) => value ? true : null;

    static int? NonZeroOrNull(int value) => value == 0 ? null : value;

    static long? NonZeroOrNull(long value) => value == 0 ? null : value;
}

[JsonSourceGenerationOptions(
    GenerationMode = JsonSourceGenerationMode.Serialization)]
[JsonSerializable(typeof(FungeStateJsonEnvelope))]
sealed partial class FungeStateJsonContext : JsonSerializerContext;
