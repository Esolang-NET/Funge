using Esolang.Funge.Parser;
using System.Security.Cryptography;
using System.Text;
using StateTokenBase58 = Esolang.Processor.StateTokenBase58;
using StateTokenError = Esolang.Processor.StateTokenError;
using StateTokenFormat = Esolang.Processor.StateTokenFormat;
using StateTokenLanguage = Esolang.Processor.StateTokenLanguage;
using StateTokenPayloadReader = Esolang.Processor.StateTokenPayloadReader;
using StateTokenPayloadWriter = Esolang.Processor.StateTokenPayloadWriter;

namespace Esolang.Funge.Processor;

// State token format, shared with the Brainfuck and Piet processors:
// the envelope (magic 'ES', version 1, language tag, flags, smallest
// of uncompressed/raw Deflate/Brotli compression, CRC32, base58) and
// the payload primitives (LEB128 varints, zigzag signed values,
// length-prefixed UTF-8 strings) come from the common base in
// Esolang.Processor.Abstractions (StateTokenFormat /
// StateTokenBase58 / StateTokenPayloadWriter /
// StateTokenPayloadReader); only the Funge payload layout below lives
// in this project, so hosts such as the MCP server and the CLI resume
// from the same token. The CRC32 detects corruption and copy/paste
// truncation; it is not a signature, so a restored state is fully
// validated before execution.

/// <summary>Why a state token was rejected.</summary>
public enum FungeStateTokenErrorKind
{
    /// <summary>The token is not a well-formed state token.</summary>
    Malformed,
    /// <summary>The token uses an unsupported format version.</summary>
    VersionMismatch,
    /// <summary>The token was issued for a different language.</summary>
    LanguageMismatch,
    /// <summary>The token or its decoded state exceeds a size limit.</summary>
    LimitExceeded,
}

/// <summary>
/// A rejected state token. The message never contains token content,
/// so it is safe to surface to the client that supplied the token.
/// </summary>
public sealed class FungeStateTokenException : Exception
{
    /// <summary>Initializes a rejected-token exception.</summary>
    /// <param name="kind">Why the token was rejected.</param>
    /// <param name="message">Client-safe explanation, without token content.</param>
    public FungeStateTokenException(FungeStateTokenErrorKind kind, string message)
        : base(message) => Kind = kind;

    /// <summary>Gets why the token was rejected.</summary>
    public FungeStateTokenErrorKind Kind { get; }
}

/// <summary>
/// The contents of a Funge state token: everything a host needs to
/// resume a suspended execution besides the execution state itself.
/// Exactly one of <paramref name="Source"/> and
/// <paramref name="SourceHash"/> is set, depending on whether the
/// token embeds the source.
/// </summary>
/// <param name="Source">Embedded source code, or <see langword="null"/> for a hash-only token.</param>
/// <param name="SourceHash">SHA-256 of the source truncated to 16 bytes for a hash-only token, or <see langword="null"/> when the source is embedded.</param>
/// <param name="Fingerprints">Names of the fingerprints enabled for the execution; the restoring host re-validates them against its own allowlist.</param>
/// <param name="Steps">Cumulative completed steps; matches <see cref="FungeExecutionState.Steps"/>.</param>
/// <param name="InputConsumed">Cumulative input characters consumed; resumed input starts at this offset in the logical input stream.</param>
/// <param name="InputClosed">Whether the input stream was declared closed; a closed token accepts no appended input on resume.</param>
/// <param name="Gates">Host-access gates in effect for the execution; environment variables and command-line arguments are never stored.</param>
/// <param name="ExecutionState">The resumable execution state.</param>
public sealed record FungeStateTokenData(
    string? Source,
    byte[]? SourceHash,
    IReadOnlyList<string> Fingerprints,
    long Steps,
    long InputConsumed,
    bool InputClosed,
    FungeStateTokenGates Gates,
    FungeExecutionState ExecutionState);

/// <summary>
/// Host-access gates stored in a state token, mirroring
/// <see cref="FungeProcessorOptions.EnableSystemExecution"/>,
/// <see cref="FungeProcessorOptions.EnableFileInput"/>, and
/// <see cref="FungeProcessorOptions.EnableFileOutput"/>. A restoring
/// host re-applies its own policy: the MCP server rejects tokens with
/// any gate enabled, so a token cannot smuggle host access in.
/// </summary>
/// <param name="SystemExecution">Whether <c>=</c> system execution was enabled.</param>
/// <param name="FileInput">Whether <c>i</c> file input was enabled.</param>
/// <param name="FileOutput">Whether <c>o</c> file output was enabled.</param>
public sealed record FungeStateTokenGates(
    bool SystemExecution,
    bool FileInput,
    bool FileOutput)
{
    /// <summary>Gets gates with every host access disabled.</summary>
    public static FungeStateTokenGates None { get; } = new(false, false, false);

    /// <summary>Gets whether any host-access gate is enabled.</summary>
    public bool AnyEnabled => SystemExecution || FileInput || FileOutput;
}

/// <summary>A successfully decoded state token.</summary>
/// <param name="Data">The token contents.</param>
/// <param name="IncludesSource">Whether the token embeds the source (<see langword="true"/>) or only its hash (<see langword="false"/>).</param>
public sealed record FungeStateTokenDecodeResult(
    FungeStateTokenData Data,
    bool IncludesSource);

/// <summary>
/// Serializes a suspended Funge execution to an opaque, copyable state
/// token and back, so a host (the MCP server, the CLI, …) can resume
/// the execution later without keeping server-side state. The
/// envelope and payload primitives are the shared state token base
/// from <c>Esolang.Processor.Abstractions</c> (magic <c>ES</c>,
/// format version, language tag, flags, smallest of
/// uncompressed/raw Deflate/Brotli, CRC32, base58; see
/// <c>StateTokenFormat</c>), so tokens stay interchangeable with the
/// Brainfuck/Piet shape and are rejected distinctly when issued for
/// another language; only the Funge payload layout is defined here.
/// The CRC detects corruption; it is not a signature, so decoded
/// states are fully validated here and again by
/// <see cref="FungeProcessor.RestoreExecutionState"/>.
/// </summary>
public static class FungeStateTokenCodec
{
    /// <summary>Maximum accepted state token length in characters.</summary>
    public const int MaxTokenLength = StateTokenFormat.MaxTokenLength;

    /// <summary>Maximum decompressed payload size in bytes.</summary>
    public const int MaxPayloadLength = StateTokenFormat.MaxPayloadLength;

    /// <summary>Maximum embedded source length in characters.</summary>
    public const int MaxSourceLength = 1_000_000;

    // Resource-shaped caps applied while decoding, aligned with the
    // funge_step execution limits so a crafted token cannot allocate
    // past them before the processor validates the restored state.
    internal const int MaxSpaceChanges = 2_000_000;
    internal const int MaxInstructionPointers = 10_000;
    internal const int MaxStackCells = 1_000_000;
    internal const int MaxFingerprintNames = 64;
    internal const long MaxSteps = 1_000_000_000_000;
    internal const long MaxInputConsumed = 1_000_000_000_000;
    internal const long MaxRandomDraws = 1_000_000_000;
    internal const int MaxFingerprintStateValues = 4_000_000;
    internal const int MaxFingerprintStateEntries = 1_000_000;

    /// <summary>
    /// Computes the source hash embedded in hash-only tokens: SHA-256
    /// of the UTF-8 source, truncated to 16 bytes.
    /// </summary>
    /// <param name="source">Source code to hash.</param>
    /// <returns>The 16-byte truncated hash.</returns>
    public static byte[] SourceHash(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return SHA256.HashData(Encoding.UTF8.GetBytes(source))[..16];
    }

    /// <summary>
    /// Encodes token contents as a state token, or returns
    /// <see langword="null"/> when the state is too large to encode as
    /// a token this codec would accept back (over
    /// <see cref="MaxTokenLength"/> characters or past a decode cap),
    /// so the host can report the state as not resumable instead of
    /// issuing an unusable token.
    /// </summary>
    /// <param name="data">Token contents; <see cref="FungeStateTokenData.Source"/> must be set when <paramref name="includeSource"/> is true, and <see cref="FungeStateTokenData.SourceHash"/> (16 bytes) when it is false.</param>
    /// <param name="includeSource">Embed the source (<see langword="true"/>) or only its hash (<see langword="false"/>).</param>
    /// <param name="cancellationToken">Checked during base58 conversion of large tokens.</param>
    /// <returns>The state token, or <see langword="null"/> when too large.</returns>
    public static string? Encode(
        FungeStateTokenData data, bool includeSource, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(data.Fingerprints);
        ArgumentNullException.ThrowIfNull(data.Gates);
        ArgumentNullException.ThrowIfNull(data.ExecutionState);
        if (includeSource)
            ArgumentNullException.ThrowIfNull(data.Source);
        else if (data.SourceHash is not { Length: 16 })
            throw new ArgumentException(
                "A hash-only state token requires a 16-byte source hash.", nameof(data));
        if (!IsEncodable(data, includeSource))
            return null;
        var payload = WritePayload(data, includeSource);
        if (payload.Length > MaxPayloadLength)
            return null;
        var envelope = StateTokenFormat.EncodeEnvelope(
            StateTokenLanguage.Funge, includeSource, payload, cancellationToken);
        // Base58 expands bytes by log(256)/log(58) ≈ 1.366; skip the
        // conversion when the token cannot be accepted back anyway
        // (0.74 * MaxTokenLength envelope bytes always expand past
        // MaxTokenLength characters).
        if (envelope.Length > MaxTokenLength * 37 / 50)
            return null;
        var token = StateTokenBase58.Encode(envelope, cancellationToken);
        return token.Length <= MaxTokenLength ? token : null;
    }

    // Whether the contents stay within every cap Decode enforces, so
    // an issued token is always accepted back.
    static bool IsEncodable(FungeStateTokenData data, bool includeSource)
    {
        var state = data.ExecutionState;
        if (data.Steps is < 0 or > MaxSteps
            || data.InputConsumed is < 0 or > MaxInputConsumed
            || state.RandomDraws is < 0 or > MaxRandomDraws
            || includeSource && data.Source!.Length > MaxSourceLength
            || data.Fingerprints.Count > MaxFingerprintNames
            || data.Fingerprints.Any(static name => name is null || name.Length > 64)
            || state.SpaceChanges.Count > MaxSpaceChanges
            || state.InstructionPointers.Count > MaxInstructionPointers
            || state.FingerprintStates.Count > MaxFingerprintNames)
            return false;
        long stackCells = 0;
        long containers = 0;
        foreach (var ip in state.InstructionPointers)
        {
            if (ip.Semantics.Count > 26)
                return false;
            // Cells and containers are capped separately: the
            // runtime quota charges cells only, so a state at the
            // cell cap must encode, while empty stacks/semantics
            // containers are bounded against amplification.
            containers += ip.StackStack.Count + ip.Semantics.Count;
            stackCells += ip.StackStack.Sum(static stack => (long)stack.Count);
            stackCells += ip.Semantics.Sum(
                static semantics => (long)semantics.Instructions.Count);
            if (stackCells > MaxStackCells || containers > MaxStackCells)
                return false;
        }
        long stateValues = 0;
        long stateEntries = 0;
        foreach (var fingerprintState in state.FingerprintStates)
        {
            foreach (var entry in fingerprintState.Entries)
            {
                stateEntries++;
                stateValues += entry.Values.Count + 1;
                if (stateEntries > MaxFingerprintStateEntries
                    || stateValues > MaxFingerprintStateValues)
                    return false;
            }
        }
        return true;
    }

    /// <summary>Decodes and validates a state token.</summary>
    /// <param name="token">The state token, exactly as issued.</param>
    /// <param name="cancellationToken">Checked during base58 conversion, so a host timeout bounds decoding a huge crafted token.</param>
    /// <returns>The decoded contents and whether the source is embedded.</returns>
    /// <exception cref="FungeStateTokenException">The token is malformed, from another language or format version, or past a size limit.</exception>
    public static FungeStateTokenDecodeResult Decode(
        string token, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (token.Length > MaxTokenLength)
            throw new FungeStateTokenException(FungeStateTokenErrorKind.LimitExceeded,
                $"state token exceeds the maximum length of {MaxTokenLength} characters.");
        // The shared envelope check verifies the CRC before the
        // version/language header, so a corrupted token is malformed
        // rather than a version or language mismatch, while a genuine
        // foreign or future token (valid CRC) still reports distinctly.
        if (!StateTokenFormat.TryDecode(
                token, StateTokenLanguage.Funge,
                out var payload, out var includeSource, out _, out var error,
                cancellationToken))
        {
            throw error switch
            {
                StateTokenError.VersionMismatch => new FungeStateTokenException(
                    FungeStateTokenErrorKind.VersionMismatch,
                    "state token format version is not supported by this server."),
                StateTokenError.LanguageMismatch => new FungeStateTokenException(
                    FungeStateTokenErrorKind.LanguageMismatch,
                    "state token was issued for a different language; " +
                    "pass a Funge state token unchanged."),
                StateTokenError.LimitExceeded => Limit("decompressed size"),
                _ => Malformed(),
            };
        }
        return new FungeStateTokenDecodeResult(
            ReadPayload(payload, includeSource), includeSource);
    }

    static FungeStateTokenException Malformed()
        => new(FungeStateTokenErrorKind.Malformed,
            "state token is malformed or corrupted; pass a previously " +
            "issued state token unchanged.");

    static FungeStateTokenException Limit(string what)
        => new(FungeStateTokenErrorKind.LimitExceeded,
            $"state token {what} exceeds the maximum accepted size.");

    // ── Payload ──────────────────────────────────────────────────────

    internal static byte[] WritePayload(FungeStateTokenData data, bool includeSource)
    {
        var writer = new StateTokenPayloadWriter();
        if (includeSource)
            writer.WriteString(data.Source!);
        else
            writer.WriteRawBytes(data.SourceHash!);
        writer.WriteUnsigned((ulong)data.Fingerprints.Count);
        foreach (var name in data.Fingerprints)
            writer.WriteString(name);
        writer.WriteSigned(data.Steps);
        writer.WriteSigned(data.InputConsumed);
        writer.WriteUnsigned(data.InputClosed ? 1UL : 0UL);
        writer.WriteUnsigned(
            (data.Gates.SystemExecution ? 1UL : 0)
            | (data.Gates.FileInput ? 2UL : 0)
            | (data.Gates.FileOutput ? 4UL : 0));

        var state = data.ExecutionState;
        writer.WriteSigned(state.NextInstructionPointerId);
        writer.WriteUnsigned(state.Quit ? 1UL : 0UL);
        writer.WriteSigned(state.ExitCode);
        writer.WriteUnsigned(state.RandomSeed);
        writer.WriteSigned(state.RandomDraws);
        writer.WriteUnsigned(state.HasSpaceBounds ? 1UL : 0UL);
        WriteVector(writer, state.SpaceMin);
        WriteVector(writer, state.SpaceMax);

        writer.WriteUnsigned((ulong)state.SpaceChanges.Count);
        foreach (var change in state.SpaceChanges)
        {
            WriteVector(writer, change.Position);
            writer.WriteSigned(change.Cell);
        }

        writer.WriteUnsigned((ulong)state.InstructionPointers.Count);
        foreach (var ip in state.InstructionPointers)
        {
            writer.WriteSigned(ip.Id);
            WriteVector(writer, ip.Position);
            WriteVector(writer, ip.Delta);
            WriteVector(writer, ip.Offset);
            var modes = (ip.StringMode ? 1 : 0)
                | (ip.HoverMode ? 2 : 0)
                | (ip.InvertMode ? 4 : 0)
                | (ip.QueueMode ? 8 : 0)
                | (ip.SwitchMode ? 16 : 0);
            writer.WriteUnsigned((ulong)modes);
            writer.WriteUnsigned((ulong)ip.StackStack.Count);
            foreach (var stack in ip.StackStack)
            {
                writer.WriteUnsigned((ulong)stack.Count);
                foreach (var cell in stack)
                    writer.WriteSigned(cell);
            }
            writer.WriteUnsigned((ulong)ip.Semantics.Count);
            foreach (var semantics in ip.Semantics)
            {
                writer.WriteUnsigned(semantics.Letter);
                writer.WriteUnsigned((ulong)semantics.Instructions.Count);
                foreach (var instruction in semantics.Instructions)
                {
                    writer.WriteSigned(instruction.Handprint);
                    writer.WriteUnsigned(instruction.Letter);
                }
            }
        }

        writer.WriteUnsigned((ulong)state.FingerprintStates.Count);
        foreach (var fingerprintState in state.FingerprintStates)
        {
            writer.WriteSigned(fingerprintState.Handprint);
            writer.WriteUnsigned((ulong)fingerprintState.Entries.Count);
            foreach (var entry in fingerprintState.Entries)
            {
                writer.WriteSigned(entry.Key);
                writer.WriteUnsigned((ulong)entry.Values.Count);
                foreach (var value in entry.Values)
                    writer.WriteSigned(value);
            }
        }
        return writer.ToArray();
    }

    static void WriteVector(StateTokenPayloadWriter writer, FungeVector vector)
    {
        writer.WriteSigned(vector.X);
        writer.WriteSigned(vector.Y);
        writer.WriteSigned(vector.Z);
    }

    internal static FungeStateTokenData ReadPayload(byte[] payload, bool includeSource)
    {
        var reader = new PayloadReader(new StateTokenPayloadReader(payload));
        string? source = null;
        byte[]? sourceHash = null;
        if (includeSource)
        {
            source = reader.ReadString();
            if (source.Length > MaxSourceLength)
                throw Limit("source");
        }
        else
        {
            sourceHash = reader.ReadBytes(16);
        }

        var fingerprintCount = reader.ReadCount(MaxFingerprintNames, "fingerprint count");
        var fingerprints = new string[fingerprintCount];
        for (var i = 0; i < fingerprintCount; i++)
        {
            fingerprints[i] = reader.ReadString();
            if (fingerprints[i].Length > 64)
                throw Limit("fingerprint name");
        }

        var steps = reader.ReadSignedRange(0, MaxSteps, "step count");
        var inputConsumed = reader.ReadSignedRange(0, MaxInputConsumed, "input consumption");
        var inputClosed = reader.ReadBool();
        var gateBits = reader.ReadUnsigned();
        if (gateBits > 0b111)
            throw Malformed();
        var gates = new FungeStateTokenGates(
            (gateBits & 1) != 0, (gateBits & 2) != 0, (gateBits & 4) != 0);
        var nextIpId = reader.ReadInt32();
        var quit = reader.ReadBool();
        var exitCode = reader.ReadInt32();
        var randomSeed = reader.ReadUnsigned();
        if (randomSeed > uint.MaxValue)
            throw Malformed();
        var randomDraws = reader.ReadSignedRange(0, MaxRandomDraws, "random draw count");
        var hasSpaceBounds = reader.ReadBool();
        var spaceMin = ReadVector(reader);
        var spaceMax = ReadVector(reader);

        var spaceChangeCount = reader.ReadCount(MaxSpaceChanges, "space change count");
        var spaceChanges = new FungeSpaceChange[spaceChangeCount];
        for (var i = 0; i < spaceChangeCount; i++)
            spaceChanges[i] = new FungeSpaceChange(ReadVector(reader), reader.ReadInt32());

        var ipCount = reader.ReadCount(MaxInstructionPointers, "instruction pointer count");
        var instructionPointers = new FungeInstructionPointerState[ipCount];
        long stackCells = 0;
        long containers = 0;
        for (var i = 0; i < ipCount; i++)
        {
            var id = reader.ReadInt32();
            var position = ReadVector(reader);
            var delta = ReadVector(reader);
            var offset = ReadVector(reader);
            var modes = reader.ReadUnsigned();
            if (modes > 0b11111)
                throw Malformed();
            var stackCount = reader.ReadCount(MaxStackCells, "stack count");
            containers += stackCount;
            if (containers > MaxStackCells)
                throw Limit("stack count");
            var stackStack = new IReadOnlyList<int>[stackCount];
            for (var s = 0; s < stackCount; s++)
            {
                var cellCount = reader.ReadCount(MaxStackCells, "stack depth");
                stackCells += cellCount;
                if (stackCells > MaxStackCells)
                    throw Limit("stack cell count");
                var stack = new int[cellCount];
                for (var c = 0; c < cellCount; c++)
                    stack[c] = reader.ReadInt32();
                stackStack[s] = stack;
            }
            var semanticsCount = reader.ReadCount(26, "semantics count");
            containers += semanticsCount;
            if (containers > MaxStackCells)
                throw Limit("stack count");
            var semantics = new FungeSemanticsStack[semanticsCount];
            for (var s = 0; s < semanticsCount; s++)
            {
                var letter = ReadLetter(reader);
                var instructionCount = reader.ReadCount(MaxStackCells, "semantics depth");
                stackCells += instructionCount;
                if (stackCells > MaxStackCells)
                    throw Limit("stack cell count");
                var instructions = new FungeSemanticsInstruction[instructionCount];
                for (var c = 0; c < instructionCount; c++)
                    instructions[c] = new FungeSemanticsInstruction(
                        reader.ReadInt32(), ReadLetter(reader));
                semantics[s] = new FungeSemanticsStack(letter, instructions);
            }
            instructionPointers[i] = new FungeInstructionPointerState(
                id, position, delta, offset,
                StringMode: (modes & 1) != 0,
                HoverMode: (modes & 2) != 0,
                InvertMode: (modes & 4) != 0,
                QueueMode: (modes & 8) != 0,
                SwitchMode: (modes & 16) != 0,
                stackStack, semantics);
        }

        var fingerprintStateCount =
            reader.ReadCount(MaxFingerprintNames, "fingerprint state count");
        var fingerprintStates = new FungeFingerprintState[fingerprintStateCount];
        long stateValues = 0;
        long stateEntries = 0;
        for (var i = 0; i < fingerprintStateCount; i++)
        {
            var handprint = reader.ReadInt32();
            var entryCount = reader.ReadCount(MaxFingerprintStateEntries, "fingerprint state entry count");
            if (stateEntries + entryCount > MaxFingerprintStateEntries)
                throw Limit("fingerprint state size");
            var entries = new FingerprintStateEntry[entryCount];
            for (var e = 0; e < entryCount; e++)
            {
                var key = reader.ReadSigned();
                var valueCount = reader.ReadCount(MaxFingerprintStateValues, "fingerprint state value count");
                stateEntries++;
                stateValues += valueCount + 1;
                if (stateEntries > MaxFingerprintStateEntries
                    || stateValues > MaxFingerprintStateValues)
                    throw Limit("fingerprint state size");
                var values = new long[valueCount];
                for (var v = 0; v < valueCount; v++)
                    values[v] = reader.ReadSigned();
                entries[e] = new FingerprintStateEntry(key, values);
            }
            fingerprintStates[i] = new FungeFingerprintState(handprint, entries);
        }

        reader.EnsureFullyConsumed();
        var executionState = new FungeExecutionState(
            steps, nextIpId, quit, exitCode, (uint)randomSeed, randomDraws,
            instructionPointers, spaceChanges, hasSpaceBounds,
            spaceMin, spaceMax, fingerprintStates);
        return new FungeStateTokenData(
            source, sourceHash, fingerprints, steps, inputConsumed,
            inputClosed, gates, executionState);
    }

    static FungeVector ReadVector(PayloadReader reader)
        => new(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());

    static char ReadLetter(PayloadReader reader)
    {
        var letter = reader.ReadUnsigned();
        if (letter is < 'A' or > 'Z')
            throw Malformed();
        return (char)letter;
    }

    // Throwing adapter over the shared payload reader: the Funge
    // payload validation below reports every structural problem as a
    // FungeStateTokenException (malformed, or a named limit), while
    // the shared reader reports plain success/failure.
    sealed class PayloadReader(StateTokenPayloadReader reader)
    {
        public ulong ReadUnsigned()
            => reader.TryReadUnsigned(out var value) ? value : throw Malformed();

        public long ReadSigned()
            => reader.TryReadSigned(out var value) ? value : throw Malformed();

        public int ReadInt32()
        {
            var value = ReadSigned();
            if (value is < int.MinValue or > int.MaxValue)
                throw Malformed();
            return (int)value;
        }

        public long ReadSignedRange(long min, long max, string what)
        {
            var value = ReadSigned();
            if (value < min)
                throw Malformed();
            if (value > max)
                throw Limit(what);
            return value;
        }

        public bool ReadBool()
        {
            var value = ReadUnsigned();
            if (value > 1)
                throw Malformed();
            return value == 1;
        }

        public int ReadCount(int max, string what)
        {
            var count = ReadUnsigned();
            if (count > (ulong)max)
                throw Limit(what);
            // Every element takes at least one payload byte, so a count
            // past the remaining bytes is malformed, not just large.
            if (count > (ulong)reader.Remaining)
                throw Malformed();
            return (int)count;
        }

        public string ReadString()
            => reader.TryReadString(out var value) ? value : throw Malformed();

        public byte[] ReadBytes(int count)
            => reader.TryReadRawBytes(count, out var value) ? value : throw Malformed();

        public void EnsureFullyConsumed()
        {
            if (!reader.AtEnd)
                throw Malformed();
        }
    }
}
