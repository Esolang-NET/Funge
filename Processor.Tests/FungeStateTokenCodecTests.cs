using Esolang.Funge.Parser;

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

        // Re-encode the same payload with foreign header fields by
        // round-tripping through a raw payload: use EncodeRawPayload
        // with a minimal payload (the header checks fire first).
        var brainfuck = FungeStateTokenCodec.EncodeRawPayload(
            [0], includeSource: true, default, languageTag: 1);
        var ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(brainfuck!, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.LanguageMismatch);

        var future = FungeStateTokenCodec.EncodeRawPayload(
            [0], includeSource: true, default, version: 2);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(future!, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.VersionMismatch);

        var badFlags = FungeStateTokenCodec.EncodeRawPayload(
            [0], includeSource: true, default, flagsOverride: 0b1000);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(badFlags!, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);

        var badMethod = FungeStateTokenCodec.EncodeRawPayload(
            [0], includeSource: true, default, flagsOverride: 0b011);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(badMethod!, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);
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
        var token = FungeStateTokenCodec.EncodeRawPayload(huge, true, default);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(token!, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.LimitExceeded);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Codec_Base58AndCrc_KnownVectors(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        // CRC32 IEEE check value.
        await Assert.That(FungeStateTokenCodec.Crc32("123456789"u8))
            .IsEqualTo(0xCBF43926u);

        // Leading zero bytes round-trip as leading '1's.
        var bytes = new byte[] { 0, 0, 1, 2, 3, 250 };
        var encoded = FungeStateTokenCodec.Base58Encode(bytes, default);
        await Assert.That(encoded.StartsWith("11")).IsTrue();
        await Assert.That(FungeStateTokenCodec.Base58Decode(encoded, default))
            .IsEquivalentTo(bytes);
        await Assert.That(FungeStateTokenCodec.Base58Encode([0, 0], default))
            .IsEqualTo("11");
        await Assert.That(FungeStateTokenCodec.Base58Decode("111", default))
            .IsEquivalentTo(new byte[] { 0, 0, 0 });

        var ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Base58Decode("0", default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode("111111111", default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Codec_CompressionSelection(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var repetitive = new byte[100_000];
        Array.Fill(repetitive, (byte)'a');
        var (brotliMethod, brotli) = FungeStateTokenCodec.Compress(repetitive);
        await Assert.That(brotliMethod).IsEqualTo(2);
        await Assert.That(FungeStateTokenCodec.Decompress(brotliMethod, brotli, CancellationToken))
            .IsEquivalentTo(repetitive);

        var small = "hello hello hello"u8.ToArray();
        var (deflateMethod, deflated) = FungeStateTokenCodec.Compress(small);
        await Assert.That(deflateMethod).IsEqualTo(1);
        await Assert.That(FungeStateTokenCodec.Decompress(deflateMethod, deflated, CancellationToken))
            .IsEquivalentTo(small);

        var random = new byte[10_000];
        new Random(7).NextBytes(random);
        var (noneMethod, stored) = FungeStateTokenCodec.Compress(random);
        await Assert.That(noneMethod).IsEqualTo(0);
        await Assert.That(FungeStateTokenCodec.Decompress(noneMethod, stored, CancellationToken))
            .IsEquivalentTo(random);

        // Corrupt compressed data is malformed, not a crash.
        var ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decompress(1, [0xFF, 0xFF, 0xFF], CancellationToken));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);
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
        var trailing = FungeStateTokenCodec.EncodeRawPayload(
            [.. payload, 0], includeSource: true, default);
        var ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(trailing!, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);

        // Overlong varint for the source length (1 as 0x81 0x00).
        var overlong = FungeStateTokenCodec.EncodeRawPayload(
            [0x81, 0x00, .. payload[1..]], includeSource: true, default);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(overlong!, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);

        // Fingerprint count over the cap is a limit error.
        var writer = new FungeStateTokenCodec.PayloadWriter();
        writer.WriteString("@");
        writer.WriteCount(100);
        var tooMany = FungeStateTokenCodec.EncodeRawPayload(
            writer.ToArray(), includeSource: true, default);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(tooMany!, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.LimitExceeded);

        // Invalid UTF-8 in the source string.
        var badUtf8 = FungeStateTokenCodec.EncodeRawPayload(
            [1, 0xFF], includeSource: true, default);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(badUtf8!, default));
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
        var truncatedVarint = FungeStateTokenCodec.EncodeRawPayload(
            [0x80], includeSource: true, default);
        var truncatedEx = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(truncatedVarint!, default));
        await Assert.That(truncatedEx.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);

        // Hash-only payload truncated inside the hash.
        var truncatedHash = FungeStateTokenCodec.EncodeRawPayload(
            [1, 2], includeSource: false, default);
        var ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(truncatedHash!, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);

        // Varint overflow past 64 bits.
        var overflow = FungeStateTokenCodec.EncodeRawPayload(
            [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x7F],
            includeSource: true, default);
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(overflow!, default));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.Malformed);

        // Steps past the accepted range is a limit error; negative is
        // malformed.
        foreach (var (steps, kind) in new[]
        {
            (2_000_000_000_000L, FungeStateTokenErrorKind.LimitExceeded),
            (-1L, FungeStateTokenErrorKind.Malformed),
        })
        {
            var writer = new FungeStateTokenCodec.PayloadWriter();
            writer.WriteString("@");
            writer.WriteCount(0);
            writer.WriteSigned(steps);
            var token = FungeStateTokenCodec.EncodeRawPayload(
                writer.ToArray(), includeSource: true, default);
            ex = Assert.Throws<FungeStateTokenException>(
                () => FungeStateTokenCodec.Decode(token!, default));
            await Assert.That(ex.Kind).IsEqualTo(kind);
        }

        // Uncompressed payload past the decompressed cap.
        ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decompress(
                0, new byte[FungeStateTokenCodec.MaxPayloadLength + 1], CancellationToken));
        await Assert.That(ex.Kind).IsEqualTo(FungeStateTokenErrorKind.LimitExceeded);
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

        static string Token(Action<FungeStateTokenCodec.PayloadWriter> write,
            bool includeSource = true)
        {
            var writer = new FungeStateTokenCodec.PayloadWriter();
            write(writer);
            return FungeStateTokenCodec.EncodeRawPayload(
                writer.ToArray(), includeSource, default)!;
        }

        static void WriteHeader(FungeStateTokenCodec.PayloadWriter writer)
        {
            writer.WriteString("@");
            writer.WriteCount(0); // fingerprints
            writer.WriteSigned(0); // steps
            writer.WriteSigned(0); // inputConsumed
            writer.WriteBool(false); // inputClosed
            writer.WriteUnsigned(0); // gates
            writer.WriteSigned(1); // next IP id
            writer.WriteBool(false); // quit
            writer.WriteSigned(0); // exit code
            writer.WriteUnsigned(1); // random seed
            writer.WriteSigned(0); // random draws
            writer.WriteBool(true); // has bounds
            for (var i = 0; i < 6; i++)
                writer.WriteSigned(0); // space min/max
            writer.WriteCount(0); // space changes
        }

        static void WriteIpPrefix(FungeStateTokenCodec.PayloadWriter writer)
        {
            WriteHeader(writer);
            writer.WriteCount(1); // IPs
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
            w.WriteCount(1);
            w.WriteString(new string('A', 65));
        }), FungeStateTokenErrorKind.LimitExceeded);
        // Count past the remaining payload.
        await Expect(Token(w =>
        {
            w.WriteString("@");
            w.WriteCount(10);
        }), FungeStateTokenErrorKind.Malformed);
        // String length past the remaining payload.
        await Expect(Token(w =>
        {
            w.WriteUnsigned(10);
            w.WriteBytes([65]);
        }), FungeStateTokenErrorKind.Malformed);
        // Int32 field out of range (next IP id).
        await Expect(Token(w =>
        {
            w.WriteString("@");
            w.WriteCount(0);
            w.WriteSigned(0);
            w.WriteSigned(0);
            w.WriteBool(false);
            w.WriteUnsigned(0);
            w.WriteSigned(long.MaxValue);
        }), FungeStateTokenErrorKind.Malformed);
        // Bool varint other than 0/1 (quit).
        await Expect(Token(w =>
        {
            w.WriteString("@");
            w.WriteCount(0);
            w.WriteSigned(0);
            w.WriteSigned(0);
            w.WriteBool(false);
            w.WriteUnsigned(0);
            w.WriteSigned(1);
            w.WriteUnsigned(2);
        }), FungeStateTokenErrorKind.Malformed);
        // Random seed past uint.
        await Expect(Token(w =>
        {
            w.WriteString("@");
            w.WriteCount(0);
            w.WriteSigned(0);
            w.WriteSigned(0);
            w.WriteBool(false);
            w.WriteUnsigned(0);
            w.WriteSigned(1);
            w.WriteBool(false);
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
            w.WriteCount(1); // stacks
            w.WriteCount(0); // cells
            w.WriteCount(1); // semantics
            w.WriteUnsigned('a');
        }), FungeStateTokenErrorKind.Malformed);
        // Cumulative stack cells past the cap across two stacks.
        await Expect(Token(w =>
        {
            WriteIpPrefix(w);
            w.WriteUnsigned(0);
            w.WriteCount(2);
            w.WriteCount(600_000);
            w.WriteBytes(new byte[600_000]);
            w.WriteCount(600_000);
            w.WriteBytes(new byte[600_000]);
        }), FungeStateTokenErrorKind.LimitExceeded);
        // Cumulative semantics depth past the cap.
        await Expect(Token(w =>
        {
            WriteIpPrefix(w);
            w.WriteUnsigned(0);
            w.WriteCount(1);
            w.WriteCount(600_000);
            w.WriteBytes(new byte[600_000]);
            w.WriteCount(1);
            w.WriteUnsigned('A');
            w.WriteCount(600_000);
            w.WriteBytes(new byte[600_000]);
        }), FungeStateTokenErrorKind.LimitExceeded);
        // Fingerprint state values past the cap across entries.
        await Expect(Token(w =>
        {
            WriteHeader(w);
            w.WriteCount(0); // IPs
            w.WriteCount(1); // fingerprint states
            w.WriteSigned(1); // handprint
            w.WriteCount(2); // entries
            w.WriteSigned(0);
            w.WriteCount(2_000_000);
            w.WriteBytes(new byte[2_000_000]);
            w.WriteSigned(1);
            w.WriteCount(2_000_000);
            w.WriteBytes(new byte[2_000_000]);
        }), FungeStateTokenErrorKind.LimitExceeded);
        // Semantics containers past the cumulative container cap.
        await Expect(Token(w =>
        {
            WriteIpPrefix(w);
            w.WriteUnsigned(0); // modes
            w.WriteCount(999_999); // stacks
            w.WriteBytes(new byte[999_999]); // empty stacks
            w.WriteCount(2); // semantics: containers pass the cap
            w.WriteBytes(new byte[10]);
        }), FungeStateTokenErrorKind.LimitExceeded);
        // Fingerprint state entries past the cumulative entry cap
        // across two states.
        await Expect(Token(w =>
        {
            WriteHeader(w);
            w.WriteCount(0); // IPs
            w.WriteCount(2); // fingerprint states
            w.WriteSigned(1); // handprint
            w.WriteCount(600_000); // entries
            for (var i = 0; i < 600_000; i++)
            {
                w.WriteSigned(0); // key
                w.WriteCount(0); // values
            }
            w.WriteSigned(2); // handprint
            w.WriteCount(600_000); // entries: cumulative pass the cap
            w.WriteBytes(new byte[600_000]);
        }), FungeStateTokenErrorKind.LimitExceeded);
        // Gates bitfield past the three known gates.
        await Expect(Token(w =>
        {
            w.WriteString("@");
            w.WriteCount(0);
            w.WriteSigned(0);
            w.WriteSigned(0);
            w.WriteBool(false);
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
        var writer = new FungeStateTokenCodec.PayloadWriter();
        writer.WriteString("@");
        writer.WriteCount(0);
        writer.WriteSigned(0);
        writer.WriteSigned(0);
        writer.WriteBool(false); // inputClosed
        writer.WriteUnsigned(0); // gates
        writer.WriteSigned(2);
        writer.WriteBool(false);
        writer.WriteSigned(0);
        writer.WriteUnsigned(1);
        writer.WriteSigned(0);
        writer.WriteBool(true);
        for (var i = 0; i < 6; i++)
            writer.WriteSigned(0);
        writer.WriteCount(0);
        writer.WriteCount(2);
        for (var ip = 0; ip < 2; ip++)
        {
            writer.WriteSigned(ip);
            for (var i = 0; i < 9; i++)
                writer.WriteSigned(0);
            writer.WriteUnsigned(0);
            writer.WriteCount(600_000);
            writer.WriteBytes(new byte[600_000]);
            writer.WriteCount(0); // semantics
        }
        var token = FungeStateTokenCodec.EncodeRawPayload(
            writer.ToArray(), includeSource: true, default);
        var ex = Assert.Throws<FungeStateTokenException>(
            () => FungeStateTokenCodec.Decode(token!, default));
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
