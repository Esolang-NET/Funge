using Esolang.Funge.Parser;
using System.Buffers.Binary;
using System.IO.Compression;
using StateTokenBase58 = Esolang.Processor.StateTokenBase58;
using StateTokenFormat = Esolang.Processor.StateTokenFormat;
using StateTokenPayloadWriter = Esolang.Processor.StateTokenPayloadWriter;

namespace Esolang.Funge.Processor.Tests;

/// <summary>
/// Tests for the state token codec
/// (<see cref="FungeStateTokenCodec"/>), which lives in the Processor
/// project so the MCP server and the CLI resume from the same token.
/// </summary>
public class FungeStateTokenCodecTests
{
    static FungeExecutionState InitialExecutionState()
        => new(
            Steps: 0,
            NextInstructionPointerId: 1,
            Quit: false,
            ExitCode: 0,
            RandomSeed: 1,
            RandomDraws: 0,
            InstructionPointers:
            [
                new FungeInstructionPointerState(
                    0, new FungeVector(0, 0, 0), FungeVector.East,
                    new FungeVector(0, 0, 0),
                    false, false, false, false, false, [[]], []),
            ],
            SpaceChanges: [],
            HasSpaceBounds: true,
            SpaceMin: new FungeVector(0, 0, 0),
            SpaceMax: new FungeVector(0, 0, 0),
            FingerprintStates: []);


    // Crafts a token envelope around a raw payload with the shared
    // primitives, so tests can produce headers/payloads the encoder
    // itself would never issue (foreign language, future version,
    // bad flags, oversized or structurally invalid payloads). The
    // CRC is always valid, matching a genuine token of that shape.
    static string CraftToken(
        byte[] payload,
        bool includeSource = true,
        byte version = 1,
        byte languageTag = 3,
        byte? flagsOverride = null,
        bool compress = false,
        bool brotli = false)
    {
        var body = payload;
        var method = 0;
        if (compress)
        {
            using var stream = new MemoryStream();
            using (Stream compressor = brotli
                ? new BrotliStream(stream, CompressionLevel.Optimal, leaveOpen: true)
                : new DeflateStream(stream, CompressionLevel.Optimal, leaveOpen: true))
                compressor.Write(payload);
            body = stream.ToArray();
            method = brotli ? 2 : 1;
        }
        var flags = flagsOverride ?? (byte)(method | (includeSource ? 0b100 : 0));
        var bytes = new byte[5 + body.Length + 4];
        bytes[0] = (byte)'E';
        bytes[1] = (byte)'S';
        bytes[2] = version;
        bytes[3] = languageTag;
        bytes[4] = flags;
        body.CopyTo(bytes, 5);
        BinaryPrimitives.WriteUInt32LittleEndian(
            bytes.AsSpan(5 + body.Length),
            StateTokenFormat.Crc32(bytes.AsSpan(0, 5 + body.Length)));
        return StateTokenBase58.Encode(bytes);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Codec_OtherLanguageAndVersion_RejectedDistinctly(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var data = new FungeStateTokenData(
            "@", null, [], 0, 0, false, FungeStateTokenGates.None, InitialExecutionState());
        var payloadToken = FungeStateTokenCodec.Encode(data, true, default)!;
        var (decoded, _) = FungeStateTokenCodec.Decode(payloadToken, default);
        await Assert.That(decoded.Source).IsEqualTo("@");

        // Craft tokens with foreign header fields around a minimal
        // payload (the header checks fire first).
        var brainfuck = CraftToken([0], languageTag: 1);
        var ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(brainfuck, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.LanguageMismatch);

        var future = CraftToken([0], version: 2);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(future, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.VersionMismatch);

        var badFlags = CraftToken([0], flagsOverride: 0b1000);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(badFlags, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);

        var badMethod = CraftToken([0], flagsOverride: 0b011);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(badMethod, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);

        // An undefined language tag with a valid CRC is a language
        // mismatch, not malformed (shared envelope semantics).
        var unknown = CraftToken([0], languageTag: 9);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(unknown, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.LanguageMismatch);

        // A corrupted token fails the CRC before the header is read,
        // so it is malformed even though the header bytes changed;
        // the same holds for a future-version token whose CRC does
        // not verify (only a genuine v2 token, valid CRC, reports
        // VersionMismatch above).
        foreach (var original in new[] { payloadToken, future })
        {
            var corrupted = original[..5]
                + (original[5] == '2' ? '3' : '2') + original[6..];
            ex = Assert.Throws<FungeStateTokenException>(
                () => FungeStateTokenCodec.Decode(corrupted, default));
            await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Codec_LimitsEnforced(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var tooLong = new string('1', FungeStateTokenCodec.MaxTokenLength + 1);
        var ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(tooLong, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.LimitExceeded);

        // A payload that decompresses past 16 MB is rejected even
        // though the token itself is small (highly compressible).
        var huge = new byte[FungeStateTokenCodec.MaxPayloadLength + 1];
        var token = CraftToken(huge, compress: true, brotli: true);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(token, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.LimitExceeded);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Codec_EnvelopeStructure(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // The envelope is the shared format: magic 'ES', version 1,
        // Funge language tag 3, flags (compression + source-embedded),
        // then the compressed payload and a little-endian CRC32,
        // base58-encoded.
        var data = new FungeStateTokenData(
            "@", null, [], 0, 0, false, FungeStateTokenGates.None, InitialExecutionState());
        var token = FungeStateTokenCodec.Encode(data, true, default)!;
        await Assert.That(StateTokenBase58.TryDecode(token, out var bytes, CancellationToken)).IsTrue();
        await Assert.That(bytes[0]).IsEqualTo((byte)'E');
        await Assert.That(bytes[1]).IsEqualTo((byte)'S');
        await Assert.That(bytes[2]).IsEqualTo((byte)1);
        await Assert.That(bytes[3]).IsEqualTo((byte)3);
        await Assert.That(bytes[4] & 0b100).IsEqualTo(0b100);
        var storedCrc = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(bytes.Length - 4));
        await Assert.That(storedCrc)
            .IsEqualTo(StateTokenFormat.Crc32(bytes.AsSpan(0, bytes.Length - 4)));

        // Not base58, and base58 that is not an envelope, are malformed.
        var ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode("0", default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode("111111111", default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Codec_PreSharedBaseTokens_StillDecode(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // Golden tokens issued by the per-repository codec before the
        // envelope/payload primitives moved to the shared base in
        // Esolang.Processor.Abstractions 4.0.0-alpha.3. Format
        // version 1 must keep decoding them: a Deflate source-embedded
        // token, a Deflate hash-only token, and a Brotli
        // source-embedded token.
        var (small, smallIncludes) = FungeStateTokenCodec.Decode(
            "iMbLPw8fmY9DtdBZ1C7ofFveatxmiWZcgB3kcM", default);
        await Assert.That(smallIncludes).IsTrue();
        await Assert.That(small.Source).IsEqualTo("@");
        await Assert.That(small.Steps).IsEqualTo(0);

        var (hash, hashIncludes) = FungeStateTokenCodec.Decode(
            "rYQ6LHitmUDCzuzVumhBmSCzqA5xKVWhYcAFrofvTa89pvkG7B41MBbatUCwrYXJqSK8",
            default);
        await Assert.That(hashIncludes).IsFalse();
        await Assert.That(hash.SourceHash)
            .IsEquivalentTo(FungeStateTokenCodec.SourceHash("12+.@"));
        await Assert.That(hash.Fingerprints).IsEquivalentTo(["SUBR"]);
        await Assert.That(hash.Steps).IsEqualTo(42);
        await Assert.That(hash.InputConsumed).IsEqualTo(3);
        await Assert.That(hash.InputClosed).IsTrue();

        var (repetitive, repetitiveIncludes) = FungeStateTokenCodec.Decode(
            "4mfavYAw99zW4c9ifU2arZL1QcDCpVK86xF8FHfNUytbBEDLyLVFizgP176qZU2pfMJgFP",
            default);
        await Assert.That(repetitiveIncludes).IsTrue();
        await Assert.That(repetitive.Source).IsEqualTo(new string('>', 100_000) + "@");
        await Assert.That(repetitive.Steps).IsEqualTo(7);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Codec_CompressionSelection(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // The shared envelope keeps the smallest of uncompressed /
        // Deflate / Brotli; a large repetitive source selects Brotli
        // (method 2), and every shape round-trips.
        int Method(string token)
        {
            StateTokenBase58.TryDecode(token, out var bytes, CancellationToken);
            return bytes[4] & 0b11;
        }

        var repetitive = new FungeStateTokenData(
            new string('>', 100_000) + "@", null, [], 0, 0, false,
            FungeStateTokenGates.None, InitialExecutionState());
        var repetitiveToken = FungeStateTokenCodec.Encode(repetitive, true, CancellationToken)!;
        await Assert.That(Method(repetitiveToken)).IsEqualTo(2);
        await Assert.That(FungeStateTokenCodec.Decode(repetitiveToken, CancellationToken)
            .Data.Source).IsEqualTo(repetitive.Source);

        // A small payload selects Deflate (method 1): Brotli's frame
        // overhead loses at this size.
        var small = new FungeStateTokenData(
            "hello hello hello @", null, [], 0, 0, false,
            FungeStateTokenGates.None, InitialExecutionState());
        var smallToken = FungeStateTokenCodec.Encode(small, true, CancellationToken)!;
        await Assert.That(Method(smallToken)).IsEqualTo(1);
        await Assert.That(FungeStateTokenCodec.Decode(smallToken, CancellationToken)
            .Data.Source).IsEqualTo(small.Source);

        // An uncompressed (method 0) token decodes too; the encoder
        // only picks it when neither compressor shrinks the payload,
        // which the shared base's own tests cover.
        var uncompressed = CraftToken(
            FungeStateTokenCodec.WritePayload(small, includeSource: true),
            flagsOverride: 0b100);
        await Assert.That(Method(uncompressed)).IsEqualTo(0);
        await Assert.That(FungeStateTokenCodec.Decode(uncompressed, CancellationToken)
            .Data.Source).IsEqualTo(small.Source);

        // Corrupt compressed data is malformed, not a crash, for both
        // Deflate (method 1) and Brotli (method 2) flags.
        foreach (var flags in new byte[] { 0b101, 0b110 })
        {
            var corrupt = CraftToken([0xFF, 0xFF, 0xFF], flagsOverride: flags);
            var ex = Assert.Throws<FungeStateTokenException>(
                () => FungeStateTokenCodec.Decode(corrupt, default));
            await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Codec_PayloadValidation(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var data = new FungeStateTokenData(
            "@", null, [], 0, 0, false, FungeStateTokenGates.None, InitialExecutionState());
        var payload = FungeStateTokenCodec.WritePayload(data, includeSource: true);

        // Trailing bytes are rejected.
        var trailing = CraftToken([.. payload, 0]);
        var ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(trailing, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);

        // Overlong varint for the source length (1 as 0x81 0x00).
        var overlong = CraftToken([0x81, 0x00, .. payload[1..]]);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(overlong, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);

        // Fingerprint count over the cap is a limit error.
        var writer = new StateTokenPayloadWriter();
        writer.WriteString("@");
        writer.WriteUnsigned((ulong)100);
        var tooMany = CraftToken(writer.ToArray());
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(tooMany, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.LimitExceeded);

        // Invalid UTF-8 in the source string.
        var badUtf8 = CraftToken([1, 0xFF]);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(badUtf8, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Codec_OversizedState_EncodeReturnsNull(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var random = new Random(3);
        var chars = new char[900_000];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = (char)random.Next(33, 127);
        var data = new FungeStateTokenData(
            new string(chars), null, [], 0, 0, false, FungeStateTokenGates.None, InitialExecutionState());
        await Assert.That(FungeStateTokenCodec.Encode(data, true, default)).IsNull();
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Codec_PayloadReaderBranches(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // Varint truncated at the end of the payload.
        var truncatedVarint = CraftToken([0x80]);
        var truncatedEx = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(truncatedVarint, default));
        await Assert.That(truncatedEx.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);

        // Hash-only payload truncated inside the hash.
        var truncatedHash = CraftToken([1, 2], includeSource: false);
        var ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(truncatedHash, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);

        // Varint overflow past 64 bits.
        var overflow = CraftToken([0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x7F]);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(overflow, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);

        // Steps past the accepted range is a limit error; negative is
        // malformed.
        foreach (var (steps, kind) in new[]
        {
            (2_000_000_000_000L, FungeStateTokenErrorKind.LimitExceeded),
            (-1L, FungeStateTokenErrorKind.Malformed),
        })
        {
            var writer = new StateTokenPayloadWriter();
            writer.WriteString("@");
            writer.WriteUnsigned((ulong)0);
            writer.WriteSigned(steps);
            var token = CraftToken(writer.ToArray());
            ex = Assert.Throws<FungeStateTokenException>(
                () => FungeStateTokenCodec.Decode(token, default));
            await Assert.That(ex.Kind).IsEqualTo(kind);
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Codec_PublicApiValidation(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var data = new FungeStateTokenData(
            "@", null, [], 0, 0, false, FungeStateTokenGates.None, InitialExecutionState());
        Assert.Throws<ArgumentNullException>(
            () => FungeStateTokenCodec.Encode(null!, true, default));
        Assert.Throws<ArgumentNullException>(
            () => FungeStateTokenCodec.Encode(data with { Source = null }, true, default));
        Assert.Throws<ArgumentException>(
            () => FungeStateTokenCodec.Encode(data, includeSource: false, default));
        Assert.Throws<ArgumentNullException>(
            () => FungeStateTokenCodec.Decode(null!, default));
        Assert.Throws<ArgumentNullException>(
            () => FungeStateTokenCodec.SourceHash(null!));
        await Assert.That(FungeStateTokenCodec.SourceHash("@").Length).IsEqualTo(16);

        // Contents past a decode cap are not issued as unusable tokens.
        await Assert.That(FungeStateTokenCodec.Encode(
            data with { Steps = -1 }, true, default)).IsNull();
        await Assert.That(FungeStateTokenCodec.Encode(
            data with { Fingerprints = [new string('A', 65)] }, true, default)).IsNull();

        var ip = InitialExecutionState().InstructionPointers[0];
        var hugeStack = data with
        {
            ExecutionState = InitialExecutionState() with
            {
                InstructionPointers =
                    [ip with { StackStack = [[.. Enumerable.Repeat(0, 1_000_001)]] }],
            },
        };
        await Assert.That(FungeStateTokenCodec.Encode(hugeStack, true, default)).IsNull();

        var manySemantics = data with
        {
            ExecutionState = InitialExecutionState() with
            {
                InstructionPointers =
                [
                    ip with
                    {
                        Semantics = [.. Enumerable.Range(0, 27)
                            .Select(i => new FungeSemanticsStack((char)('A' + i % 26), []))],
                    },
                ],
            },
        };
        await Assert.That(FungeStateTokenCodec.Encode(manySemantics, true, default)).IsNull();

        var hugeFingerprintState = data with
        {
            ExecutionState = InitialExecutionState() with
            {
                FingerprintStates =
                [
                    new FungeFingerprintState(1,
                        [new FingerprintStateEntry(0, Enumerable.Repeat(0L, 4_000_000))]),
                ],
            },
        };
        await Assert.That(FungeStateTokenCodec.Encode(
            hugeFingerprintState, true, default)).IsNull();
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Codec_PayloadValidationBranches(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();

        static string Token(Action<StateTokenPayloadWriter> write,
            bool includeSource = true)
        {
            var writer = new StateTokenPayloadWriter();
            write(writer);
            return CraftToken(writer.ToArray(), includeSource, compress: true);
        }

        static void WriteHeader(StateTokenPayloadWriter writer)
        {
            writer.WriteString("@");
            writer.WriteUnsigned((ulong)0); // fingerprints
            writer.WriteSigned(0); // steps
            writer.WriteSigned(0); // inputConsumed
            writer.WriteUnsigned(0); // inputClosed
            writer.WriteUnsigned(0); // gates
            writer.WriteSigned(1); // next IP id
            writer.WriteUnsigned(0); // quit
            writer.WriteSigned(0); // exit code
            writer.WriteUnsigned(1); // random seed
            writer.WriteSigned(0); // random draws
            writer.WriteUnsigned(1); // has bounds
            for (var i = 0; i < 6; i++)
                writer.WriteSigned(0); // space min/max
            writer.WriteUnsigned((ulong)0); // space changes
        }

        static void WriteIpPrefix(StateTokenPayloadWriter writer)
        {
            WriteHeader(writer);
            writer.WriteUnsigned((ulong)1); // IPs
            writer.WriteSigned(0); // id
            for (var i = 0; i < 9; i++)
                writer.WriteSigned(0); // position/delta/offset
        }

        async Task Expect(string token, FungeStateTokenErrorKind kind)
        {
            var ex = Assert.Throws<FungeStateTokenException>(
                () => FungeStateTokenCodec.Decode(token, default));
            await Assert.That(ex.Kind).IsEqualTo(kind);
        }

        // Embedded source past the cap.
        await Expect(Token(w => w.WriteString(new string('>', 1_000_001))),
            FungeStateTokenErrorKind.LimitExceeded);
        // Fingerprint name past the cap.
        await Expect(Token(w =>
        {
            w.WriteString("@");
            w.WriteUnsigned((ulong)1);
            w.WriteString(new string('A', 65));
        }), FungeStateTokenErrorKind.LimitExceeded);
        // Count past the remaining payload.
        await Expect(Token(w =>
        {
            w.WriteString("@");
            w.WriteUnsigned((ulong)10);
        }), FungeStateTokenErrorKind.Malformed);
        // String length past the remaining payload.
        await Expect(Token(w =>
        {
            w.WriteUnsigned(10);
            w.WriteRawBytes([65]);
        }), FungeStateTokenErrorKind.Malformed);
        // Int32 field out of range (next IP id).
        await Expect(Token(w =>
        {
            w.WriteString("@");
            w.WriteUnsigned((ulong)0);
            w.WriteSigned(0);
            w.WriteSigned(0);
            w.WriteUnsigned(0);
            w.WriteUnsigned(0);
            w.WriteSigned(long.MaxValue);
        }), FungeStateTokenErrorKind.Malformed);
        // Bool varint other than 0/1 (quit).
        await Expect(Token(w =>
        {
            w.WriteString("@");
            w.WriteUnsigned((ulong)0);
            w.WriteSigned(0);
            w.WriteSigned(0);
            w.WriteUnsigned(0);
            w.WriteUnsigned(0);
            w.WriteSigned(1);
            w.WriteUnsigned(2);
        }), FungeStateTokenErrorKind.Malformed);
        // Random seed past uint.
        await Expect(Token(w =>
        {
            w.WriteString("@");
            w.WriteUnsigned((ulong)0);
            w.WriteSigned(0);
            w.WriteSigned(0);
            w.WriteUnsigned(0);
            w.WriteUnsigned(0);
            w.WriteSigned(1);
            w.WriteUnsigned(0);
            w.WriteSigned(0);
            w.WriteUnsigned((ulong)uint.MaxValue + 1);
        }), FungeStateTokenErrorKind.Malformed);
        // Mode bitfield past the five known modes.
        await Expect(Token(w =>
        {
            WriteIpPrefix(w);
            w.WriteUnsigned(32);
        }), FungeStateTokenErrorKind.Malformed);
        // Semantics letter outside A-Z.
        await Expect(Token(w =>
        {
            WriteIpPrefix(w);
            w.WriteUnsigned(0); // modes
            w.WriteUnsigned((ulong)1); // stacks
            w.WriteUnsigned((ulong)0); // cells
            w.WriteUnsigned((ulong)1); // semantics
            w.WriteUnsigned('a');
        }), FungeStateTokenErrorKind.Malformed);
        // Cumulative stack cells past the cap across two stacks.
        await Expect(Token(w =>
        {
            WriteIpPrefix(w);
            w.WriteUnsigned(0);
            w.WriteUnsigned((ulong)2);
            w.WriteUnsigned((ulong)600_000);
            w.WriteRawBytes(new byte[600_000]);
            w.WriteUnsigned((ulong)600_000);
            w.WriteRawBytes(new byte[600_000]);
        }), FungeStateTokenErrorKind.LimitExceeded);
        // Cumulative semantics depth past the cap.
        await Expect(Token(w =>
        {
            WriteIpPrefix(w);
            w.WriteUnsigned(0);
            w.WriteUnsigned((ulong)1);
            w.WriteUnsigned((ulong)600_000);
            w.WriteRawBytes(new byte[600_000]);
            w.WriteUnsigned((ulong)1);
            w.WriteUnsigned('A');
            w.WriteUnsigned((ulong)600_000);
            w.WriteRawBytes(new byte[600_000]);
        }), FungeStateTokenErrorKind.LimitExceeded);
        // Fingerprint state values past the cap across entries.
        await Expect(Token(w =>
        {
            WriteHeader(w);
            w.WriteUnsigned((ulong)0); // IPs
            w.WriteUnsigned((ulong)1); // fingerprint states
            w.WriteSigned(1); // handprint
            w.WriteUnsigned((ulong)2); // entries
            w.WriteSigned(0);
            w.WriteUnsigned((ulong)2_000_000);
            w.WriteRawBytes(new byte[2_000_000]);
            w.WriteSigned(1);
            w.WriteUnsigned((ulong)2_000_000);
            w.WriteRawBytes(new byte[2_000_000]);
        }), FungeStateTokenErrorKind.LimitExceeded);
        // Semantics containers past the cumulative container cap.
        await Expect(Token(w =>
        {
            WriteIpPrefix(w);
            w.WriteUnsigned(0); // modes
            w.WriteUnsigned((ulong)999_999); // stacks
            w.WriteRawBytes(new byte[999_999]); // empty stacks
            w.WriteUnsigned((ulong)2); // semantics: containers pass the cap
            w.WriteRawBytes(new byte[10]);
        }), FungeStateTokenErrorKind.LimitExceeded);
        // Fingerprint state entries past the cumulative entry cap
        // across two states.
        await Expect(Token(w =>
        {
            WriteHeader(w);
            w.WriteUnsigned((ulong)0); // IPs
            w.WriteUnsigned((ulong)2); // fingerprint states
            w.WriteSigned(1); // handprint
            w.WriteUnsigned((ulong)600_000); // entries
            for (var i = 0; i < 600_000; i++)
            {
                w.WriteSigned(0); // key
                w.WriteUnsigned((ulong)0); // values
            }
            w.WriteSigned(2); // handprint
            w.WriteUnsigned((ulong)600_000); // entries: cumulative pass the cap
            w.WriteRawBytes(new byte[600_000]);
        }), FungeStateTokenErrorKind.LimitExceeded);
        // Gates bitfield past the three known gates.
        await Expect(Token(w =>
        {
            w.WriteString("@");
            w.WriteUnsigned((ulong)0);
            w.WriteSigned(0);
            w.WriteSigned(0);
            w.WriteUnsigned(0);
            w.WriteUnsigned(8);
        }), FungeStateTokenErrorKind.Malformed);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Codec_EmptyStacksAndOversizedPayload_Rejected(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // Empty stacks cost one cell each against the cumulative cap,
        // so a compressible payload cannot amplify into millions of
        // empty stack objects.
        var writer = new StateTokenPayloadWriter();
        writer.WriteString("@");
        writer.WriteUnsigned((ulong)0);
        writer.WriteSigned(0);
        writer.WriteSigned(0);
        writer.WriteUnsigned(0); // inputClosed
        writer.WriteUnsigned(0); // gates
        writer.WriteSigned(2);
        writer.WriteUnsigned(0);
        writer.WriteSigned(0);
        writer.WriteUnsigned(1);
        writer.WriteSigned(0);
        writer.WriteUnsigned(1);
        for (var i = 0; i < 6; i++)
            writer.WriteSigned(0);
        writer.WriteUnsigned((ulong)0);
        writer.WriteUnsigned((ulong)2);
        for (var ip = 0; ip < 2; ip++)
        {
            writer.WriteSigned(ip);
            for (var i = 0; i < 9; i++)
                writer.WriteSigned(0);
            writer.WriteUnsigned(0);
            writer.WriteUnsigned((ulong)600_000);
            writer.WriteRawBytes(new byte[600_000]);
            writer.WriteUnsigned((ulong)0); // semantics
        }
        var token = CraftToken(writer.ToArray(), compress: true);
        var ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(token, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.LimitExceeded);

        // A payload past the decompressed cap is never issued, even
        // when it would compress below the token length cap.
        var changes = Enumerable.Range(0, 2_000_000)
            .Select(i => new FungeSpaceChange(new FungeVector(i * 1000, i, 0), int.MaxValue))
            .ToArray();
        var data = new FungeStateTokenData(
            "@", null, [], 0, 0, false, FungeStateTokenGates.None,
            InitialExecutionState() with { SpaceChanges = changes });
        await Assert.That(FungeStateTokenCodec.Encode(data, true, default)).IsNull();
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Codec_FingerprintStateRoundTrips(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var state = InitialExecutionState() with
        {
            FingerprintStates =
            [
                new FungeFingerprintState(0x53554252,
                    [new FingerprintStateEntry(0, [1]), new FingerprintStateEntry(3, [])]),
            ],
        };
        var data = new FungeStateTokenData(
            "@", null, ["SUBR"], 0, 0, InputClosed: true,
            new FungeStateTokenGates(true, false, true), state);
        var token = FungeStateTokenCodec.Encode(data, true, CancellationToken);
        var decoded = FungeStateTokenCodec.Decode(token!, CancellationToken);
        await Assert.That(decoded.IncludesSource).IsTrue();
        var entries = decoded.Data.ExecutionState.FingerprintStates[0].Entries;
        await Assert.That(entries.Count).IsEqualTo(2);
        await Assert.That(entries[0].Values[0]).IsEqualTo(1);
        await Assert.That(entries[1].Key).IsEqualTo(3);
        await Assert.That(decoded.Data.InputClosed).IsTrue();
        await Assert.That(decoded.Data.Gates.SystemExecution).IsTrue();
        await Assert.That(decoded.Data.Gates.FileInput).IsFalse();
        await Assert.That(decoded.Data.Gates.FileOutput).IsTrue();
    }
}
