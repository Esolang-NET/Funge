using Esolang.Funge.Parser;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Esolang.Funge.Processor;

// State token format, shared in shape with the Brainfuck and Piet
// processors (the common parts are duplicated per repository; the
// format specification is kept identical). The codec lives in the
// Processor project so hosts such as the MCP server and the CLI can
// resume from the same token:
//
//   [magic 'E' 'S'][version 1][lang tag: Brainfuck 1, Piet 2, Funge 3]
//   [flags][payload][CRC32 4 bytes little-endian]
//
// flags bit 0-1: compression (0 none, 1 raw Deflate, 2 Brotli);
// bit 2: source embedded in the payload. Other bits are rejected.
// The CRC32 (IEEE) covers header + compressed payload and detects
// corruption and copy/paste truncation; it is not a signature, so a
// restored state is fully validated before execution. The byte string
// is encoded as base58 (Bitcoin alphabet, leading zero bytes as '1').
// Payload integers are LEB128 varints (signed values zigzag-encoded),
// strings are a length varint plus UTF-8, arrays are a count varint
// plus elements. Compression tries none/Deflate/Brotli and keeps the
// smallest, so small states use Deflate, large ones Brotli, and
// incompressible ones stay uncompressed.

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
/// the execution later without keeping server-side state. The format
/// is shared in shape with the Brainfuck and Piet processors: magic
/// <c>ES</c>, format version, language tag (Funge is 3), flags
/// (compression method and source-embedded), a payload compressed with
/// the smallest of uncompressed/raw Deflate/Brotli, and a CRC32,
/// encoded as base58. The CRC detects corruption; it is not a
/// signature, so decoded states are fully validated here and again by
/// <see cref="FungeProcessor.RestoreExecutionState"/>.
/// </summary>
public static class FungeStateTokenCodec
{
    /// <summary>Maximum accepted state token length in characters.</summary>
    public const int MaxTokenLength = 1_000_000;

    /// <summary>Maximum decompressed payload size in bytes.</summary>
    public const int MaxPayloadLength = 16 * 1024 * 1024;

    /// <summary>Maximum embedded source length in characters.</summary>
    public const int MaxSourceLength = 1_000_000;

    const byte FormatVersion = 1;
    const byte LanguageTag = 3; // Brainfuck 1, Piet 2, Funge 3.
    const int HeaderLength = 5;
    const int CrcLength = 4;
    const string Base58Alphabet =
        "123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz";

    // Resource-shaped caps applied while decoding, aligned with the
    // funge_step execution limits so a crafted token cannot allocate
    // past them before the processor validates the restored state.
    const int MaxSpaceChanges = 2_000_000;
    const int MaxInstructionPointers = 10_000;
    const int MaxStackCells = 1_000_000;
    const int MaxFingerprintNames = 64;
    const long MaxSteps = 1_000_000_000_000;
    const long MaxInputConsumed = 1_000_000_000_000;
    const long MaxRandomDraws = 1_000_000_000;
    const int MaxFingerprintStateValues = 4_000_000;
    const int MaxFingerprintStateEntries = 1_000_000;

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
        return EncodeRawPayload(payload, includeSource, cancellationToken);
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

    // Encodes an already-built payload; version/language/flags
    // overrides exist so tests can craft tokens the decoder must
    // reject distinctly.
    internal static string? EncodeRawPayload(
        byte[] payload,
        bool includeSource,
        CancellationToken cancellationToken,
        byte version = FormatVersion,
        byte languageTag = LanguageTag,
        byte? flagsOverride = null)
    {
        var (method, compressed) = Compress(payload);
        var flags = flagsOverride ?? (byte)(method | (includeSource ? 0b100 : 0));
        var bytes = new byte[HeaderLength + compressed.Length + CrcLength];
        bytes[0] = (byte)'E';
        bytes[1] = (byte)'S';
        bytes[2] = version;
        bytes[3] = languageTag;
        bytes[4] = flags;
        compressed.CopyTo(bytes, HeaderLength);
        var crc = Crc32(bytes.AsSpan(0, HeaderLength + compressed.Length));
        BinaryPrimitives.WriteUInt32LittleEndian(
            bytes.AsSpan(HeaderLength + compressed.Length), crc);

        // Base58 expands bytes by log(256)/log(58) ≈ 1.366; skip the
        // quadratic-time conversion when the token cannot be accepted
        // back anyway.
        if (bytes.Length > 740_000)
            return null;
        var token = Base58Encode(bytes, cancellationToken);
        return token.Length <= MaxTokenLength ? token : null;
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
        var bytes = Base58Decode(token, cancellationToken);
        if (bytes.Length < HeaderLength + CrcLength
            || bytes[0] != (byte)'E' || bytes[1] != (byte)'S')
            throw Malformed();
        if (bytes[2] != FormatVersion)
            throw new FungeStateTokenException(FungeStateTokenErrorKind.VersionMismatch,
                "state token format version is not supported by this server.");
        // CRC before the language/flags checks: a corrupted Funge
        // token is malformed, not a foreign-language token. The
        // version check stays first because another version may not
        // share this envelope at all.
        var storedCrc = BinaryPrimitives.ReadUInt32LittleEndian(
            bytes.AsSpan(bytes.Length - CrcLength));
        if (storedCrc != Crc32(bytes.AsSpan(0, bytes.Length - CrcLength)))
            throw Malformed();
        if (bytes[3] != LanguageTag)
            throw bytes[3] is 1 or 2
                ? new FungeStateTokenException(FungeStateTokenErrorKind.LanguageMismatch,
                    "state token was issued for a different language; " +
                    "pass a Funge state token unchanged.")
                : Malformed();
        var flags = bytes[4];
        var method = flags & 0b11;
        if ((flags & ~0b111) != 0 || method == 3)
            throw Malformed();

        var compressed = bytes.AsSpan(HeaderLength, bytes.Length - HeaderLength - CrcLength);
        var payload = Decompress(method, compressed, cancellationToken);
        var includeSource = (flags & 0b100) != 0;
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
        var writer = new PayloadWriter();
        if (includeSource)
            writer.WriteString(data.Source!);
        else
            writer.WriteBytes(data.SourceHash!);
        writer.WriteCount(data.Fingerprints.Count);
        foreach (var name in data.Fingerprints)
            writer.WriteString(name);
        writer.WriteSigned(data.Steps);
        writer.WriteSigned(data.InputConsumed);
        writer.WriteBool(data.InputClosed);
        writer.WriteUnsigned(
            (data.Gates.SystemExecution ? 1UL : 0)
            | (data.Gates.FileInput ? 2UL : 0)
            | (data.Gates.FileOutput ? 4UL : 0));

        var state = data.ExecutionState;
        writer.WriteSigned(state.NextInstructionPointerId);
        writer.WriteBool(state.Quit);
        writer.WriteSigned(state.ExitCode);
        writer.WriteUnsigned(state.RandomSeed);
        writer.WriteSigned(state.RandomDraws);
        writer.WriteBool(state.HasSpaceBounds);
        WriteVector(writer, state.SpaceMin);
        WriteVector(writer, state.SpaceMax);

        writer.WriteCount(state.SpaceChanges.Count);
        foreach (var change in state.SpaceChanges)
        {
            WriteVector(writer, change.Position);
            writer.WriteSigned(change.Cell);
        }

        writer.WriteCount(state.InstructionPointers.Count);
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
            writer.WriteCount(ip.StackStack.Count);
            foreach (var stack in ip.StackStack)
            {
                writer.WriteCount(stack.Count);
                foreach (var cell in stack)
                    writer.WriteSigned(cell);
            }
            writer.WriteCount(ip.Semantics.Count);
            foreach (var semantics in ip.Semantics)
            {
                writer.WriteUnsigned(semantics.Letter);
                writer.WriteCount(semantics.Instructions.Count);
                foreach (var instruction in semantics.Instructions)
                {
                    writer.WriteSigned(instruction.Handprint);
                    writer.WriteUnsigned(instruction.Letter);
                }
            }
        }

        writer.WriteCount(state.FingerprintStates.Count);
        foreach (var fingerprintState in state.FingerprintStates)
        {
            writer.WriteSigned(fingerprintState.Handprint);
            writer.WriteCount(fingerprintState.Entries.Count);
            foreach (var entry in fingerprintState.Entries)
            {
                writer.WriteSigned(entry.Key);
                writer.WriteCount(entry.Values.Count);
                foreach (var value in entry.Values)
                    writer.WriteSigned(value);
            }
        }
        return writer.ToArray();
    }

    static void WriteVector(PayloadWriter writer, FungeVector vector)
    {
        writer.WriteSigned(vector.X);
        writer.WriteSigned(vector.Y);
        writer.WriteSigned(vector.Z);
    }

    internal static FungeStateTokenData ReadPayload(byte[] payload, bool includeSource)
    {
        var reader = new PayloadReader(payload);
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

    internal sealed class PayloadWriter
    {
        readonly MemoryStream _stream = new();

        public void WriteUnsigned(ulong value)
        {
            while (value >= 0x80)
            {
                _stream.WriteByte((byte)(value | 0x80));
                value >>= 7;
            }
            _stream.WriteByte((byte)value);
        }

        public void WriteSigned(long value)
            => WriteUnsigned((ulong)((value << 1) ^ (value >> 63)));

        public void WriteBool(bool value) => WriteUnsigned(value ? 1UL : 0UL);

        public void WriteCount(int count) => WriteUnsigned((ulong)count);

        public void WriteString(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            WriteUnsigned((ulong)bytes.Length);
            _stream.Write(bytes);
        }

        public void WriteBytes(byte[] bytes) => _stream.Write(bytes);

        public byte[] ToArray() => _stream.ToArray();
    }

    internal sealed class PayloadReader(byte[] payload)
    {
        int _position;

        public ulong ReadUnsigned()
        {
            ulong result = 0;
            for (var i = 0; ; i++)
            {
                if (_position >= payload.Length)
                    throw Malformed();
                var b = payload[_position++];
                if (i == 9 && b > 1)
                    throw Malformed(); // Overflow past 64 bits.
                result |= (ulong)(b & 0x7F) << (7 * i);
                if ((b & 0x80) == 0)
                {
                    // Reject overlong (non-minimal) encodings.
                    var minimal = 1;
                    for (var v = result; v >= 0x80; v >>= 7)
                        minimal++;
                    if (minimal != i + 1)
                        throw Malformed();
                    return result;
                }
            }
        }

        public long ReadSigned()
        {
            var encoded = ReadUnsigned();
            return (long)(encoded >> 1) ^ -(long)(encoded & 1);
        }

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
            if (count > (ulong)(payload.Length - _position))
                throw Malformed();
            return (int)count;
        }

        public string ReadString()
        {
            var length = ReadUnsigned();
            if (length > (ulong)(payload.Length - _position))
                throw Malformed();
            var bytes = payload.AsSpan(_position, (int)length);
            _position += (int)length;
            try
            {
                return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                throw Malformed();
            }
        }

        public byte[] ReadBytes(int count)
        {
            if (count > payload.Length - _position)
                throw Malformed();
            var bytes = payload[_position..(_position + count)];
            _position += count;
            return bytes;
        }

        public void EnsureFullyConsumed()
        {
            if (_position != payload.Length)
                throw Malformed();
        }
    }

    // ── Compression ──────────────────────────────────────────────────

    internal static (int Method, byte[] Compressed) Compress(byte[] payload)
    {
        var best = (Method: 0, Compressed: payload);
        using (var stream = new MemoryStream())
        {
            using (var deflate = new DeflateStream(stream, CompressionLevel.Optimal, leaveOpen: true))
                deflate.Write(payload);
            if (stream.Length < best.Compressed.Length)
                best = (1, stream.ToArray());
        }
        var brotli = new byte[BrotliEncoder.GetMaxCompressedLength(payload.Length)];
        if (BrotliEncoder.TryCompress(payload, brotli, out var brotliLength, quality: 5, window: 22)
            && brotliLength < best.Compressed.Length)
            best = (2, brotli[..brotliLength]);
        return best;
    }

    internal static byte[] Decompress(
        int method, ReadOnlySpan<byte> compressed,
        CancellationToken cancellationToken = default)
    {
        if (method == 0)
        {
            if (compressed.Length > MaxPayloadLength)
                throw Limit("decompressed size");
            return compressed.ToArray();
        }
        try
        {
            using var input = new MemoryStream(compressed.ToArray());
            using Stream decoder = method == 1
                ? new DeflateStream(input, CompressionMode.Decompress)
                : new BrotliStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            var buffer = new byte[65_536];
            int read;
            while ((read = decoder.Read(buffer)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (output.Length + read > MaxPayloadLength)
                    throw Limit("decompressed size");
                output.Write(buffer, 0, read);
            }
            return output.ToArray();
        }
        catch (InvalidDataException)
        {
            throw Malformed();
        }
    }

    // ── CRC32 (IEEE) ─────────────────────────────────────────────────

    static readonly uint[] CrcTable = BuildCrcTable();

    static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            var crc = i;
            for (var bit = 0; bit < 8; bit++)
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            table[i] = crc;
        }
        return table;
    }

    internal static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFFu;
    }

    // ── Base58 ───────────────────────────────────────────────────────
    // Conversion works on 32-bit limbs in chunks of five digits
    // (58^5 < 2^31), which keeps the quadratic conversion practical
    // for the token sizes funge_step issues; the cancellation token is
    // checked periodically so a host timeout bounds decoding a huge
    // crafted token.

    const uint Base58Chunk = 58u * 58 * 58 * 58 * 58;

    internal static string Base58Encode(byte[] bytes, CancellationToken cancellationToken)
    {
        var leadingZeros = 0;
        while (leadingZeros < bytes.Length && bytes[leadingZeros] == 0)
            leadingZeros++;
        if (leadingZeros == bytes.Length)
            return new string('1', bytes.Length);

        // Little-endian 32-bit limbs of the remaining bytes.
        var limbs = new List<uint>();
        for (var i = bytes.Length - 1; i >= leadingZeros; i -= 4)
        {
            uint limb = 0;
            for (var j = Math.Max(leadingZeros, i - 3); j <= i; j++)
                limb = (limb << 8) | bytes[j];
            limbs.Add(limb);
        }

        var digits = new List<char>();
        var passes = 0;
        while (limbs.Count > 0)
        {
            if ((++passes & 0x3FF) == 0)
                cancellationToken.ThrowIfCancellationRequested();
            ulong remainder = 0;
            for (var i = limbs.Count - 1; i >= 0; i--)
            {
                var current = (remainder << 32) | limbs[i];
                limbs[i] = (uint)(current / Base58Chunk);
                remainder = current % Base58Chunk;
            }
            while (limbs.Count > 0 && limbs[^1] == 0)
                limbs.RemoveAt(limbs.Count - 1);
            for (var i = 0; i < 5; i++)
            {
                digits.Add(Base58Alphabet[(int)(remainder % 58)]);
                remainder /= 58;
            }
        }
        // The final chunk may have produced leading '1' digits.
        while (digits.Count > 1 && digits[^1] == '1')
            digits.RemoveAt(digits.Count - 1);
        digits.Reverse();
        return new string('1', leadingZeros) + new string([.. digits]);
    }

    internal static byte[] Base58Decode(string token, CancellationToken cancellationToken)
    {
        if (token.Length == 0)
            throw Malformed();
        var leadingZeros = 0;
        while (leadingZeros < token.Length && token[leadingZeros] == '1')
            leadingZeros++;

        var limbs = new List<uint>();
        var index = leadingZeros;
        var chunks = 0;
        while (index < token.Length)
        {
            if ((++chunks & 0x3FF) == 0)
                cancellationToken.ThrowIfCancellationRequested();
            var chunkLength = Math.Min(5, token.Length - index);
            uint chunkValue = 0;
            uint multiplier = 1;
            for (var i = 0; i < chunkLength; i++)
            {
                var digit = Base58Alphabet.IndexOf(token[index + i]);
                if (digit < 0)
                    throw Malformed();
                chunkValue = chunkValue * 58 + (uint)digit;
                multiplier *= 58;
            }
            index += chunkLength;

            ulong carry = chunkValue;
            for (var i = 0; i < limbs.Count; i++)
            {
                var current = (ulong)limbs[i] * multiplier + carry;
                limbs[i] = (uint)current;
                carry = current >> 32;
            }
            while (carry > 0)
            {
                limbs.Add((uint)carry);
                carry >>= 32;
            }
        }

        var bytes = new List<byte>(leadingZeros + limbs.Count * 4);
        for (var i = 0; i < leadingZeros; i++)
            bytes.Add(0);
        for (var i = limbs.Count - 1; i >= 0; i--)
        {
            var limb = limbs[i];
            var start = i == limbs.Count - 1 ? HighestByte(limb) : 3;
            for (var shift = start; shift >= 0; shift--)
                bytes.Add((byte)(limb >> (8 * shift)));
        }
        return [.. bytes];

        static int HighestByte(uint limb)
            => limb > 0xFFFFFF ? 3 : limb > 0xFFFF ? 2 : limb > 0xFF ? 1 : 0;
    }
}
