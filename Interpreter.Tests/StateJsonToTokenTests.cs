using Esolang.Funge.Interpreter.Step;
using Esolang.Funge.Parser;
using Esolang.Funge.Processor;
using System.Buffers.Binary;
using System.Text;
using StateTokenBase58 = Esolang.Processor.StateTokenBase58;
using StateTokenFormat = Esolang.Processor.StateTokenFormat;

namespace Esolang.Funge.Interpreter.Tests;

/// <summary>
/// The JSON-to-token direction (<see cref="FungeStateJsonConversion"/>):
/// synchronous TryGetState/TrySetState with a warning list as the
/// second out parameter. Embedded source only (hash-only refused),
/// <c>sct</c>/gates/non-allowlist fingerprints/completed states
/// refused at encode time, fingerprint-internal state (<c>fs</c>)
/// shown with a warning and dropped unless forced, structural
/// validation plus a decode round-trip before a token is handed
/// out.
/// </summary>
public class StateJsonToTokenTests
{
    const string Ip =
        """{"p":[0,0,0],"d":[1,0,0],"o":[0,0,0],"ss":[[]]}""";
    const string X =
        $$"""{"ni":1,"hb":true,"mn":[0,0,0],"mx":[4,0,0],"ip":[{{Ip}}]}""";
    const string Valid =
        $$"""{"v":1,"lg":3,"sr":"12+.@","fp":[],"gt":{},"x":{{X}}}""";

    static bool TrySet(
        string json, out string? token,
        out IReadOnlyList<FungeStateJsonWarning> warnings,
        bool force = false)
        => FungeStateJsonConversion.TrySetState(
            json, force, out token, out warnings);

    static async Task AssertRejected(
        string json, FungeStateJsonWarningCode code, bool force = false)
    {
        var ok = TrySet(json, out var token, out var warnings, force);
        await Assert.That(ok).IsFalse();
        await Assert.That(token).IsNull();
        await Assert.That(warnings.Count).IsEqualTo(1);
        await Assert.That(warnings[0].Code).IsEqualTo(code);
        await Assert.That(warnings[0].Message).IsNotEmpty();
    }

    static string WithX(string x)
        => $$"""{"v":1,"lg":3,"sr":"12+.@","fp":[],"gt":{},"x":{{x}}}""";

    [Test]
    public async Task Valid_Minimal_IssuesTokenWithoutWarnings()
    {
        var ok = TrySet(Valid, out var token, out var warnings);

        await Assert.That(ok).IsTrue();
        await Assert.That(warnings).IsEmpty();
        var decoded = FungeStateTokenCodec.Decode(token!, default).Data;
        await Assert.That(decoded.Source).IsEqualTo("12+.@");
        await Assert.That(decoded.Gates.AnyEnabled).IsFalse();
        await Assert.That(decoded.ExecutionState.InstructionPointers.Count)
            .IsEqualTo(1);
    }

    [Test]
    public async Task Valid_Full_RoundTripsThroughJson()
    {
        // Everything at once: counters, input closed, space change,
        // modes, stack stack, semantics against an enabled
        // fingerprint, and a second instruction pointer.
        const string json =
            """{"v":1,"lg":3,"sr":"12+.@","fp":["BOOL"],"gt":{},"st":906,"ic":7,"cl":true,"x":{"ni":3,"ec":-2,"rs":42,"rd":5,"hb":true,"mn":[0,0,0],"mx":[4,0,0],"sc":[{"p":[1,0,0],"c":64}],"ip":[{"id":2,"p":[3,0,0],"d":[0,1,0],"o":[-1,0,2],"md":31,"ss":[[1,2],[]],"sy":[{"l":"A","i":[{"h":1112493900,"l":"N"},{"h":0,"l":"B"}]}]},{"p":[0,0,0],"d":[1,0,0],"o":[0,0,0],"ss":[[3]]}]}}""";

        var ok = TrySet(json, out var token, out var warnings);

        await Assert.That(ok).IsTrue();
        await Assert.That(warnings).IsEmpty();
        var getOk = FungeStateJsonConversion.TryGetState(
            token!, out var envelope, out var getWarnings);
        await Assert.That(getOk).IsTrue();
        await Assert.That(getWarnings).IsEmpty();
        await Assert.That(FungeStateTokenJson.Serialize(envelope!))
            .IsEqualTo(json);
    }

    [Test]
    public async Task Valid_OmittedDefaults_ReadAsDefaults()
    {
        // fp/gt/st/ic/cl omitted; mn omitted under hb (origin).
        const string json =
            """{"v":1,"lg":3,"sr":"12+.@","x":{"ni":1,"hb":true,"mx":[4,0,0],"ip":[{"p":[0,0,0],"d":[1,0,0],"o":[0,0,0],"ss":[[]]}]}}""";

        var ok = TrySet(json, out var token, out var warnings);

        await Assert.That(ok).IsTrue();
        await Assert.That(warnings).IsEmpty();
        await Assert.That(token).IsNotNull();
    }

    [Test]
    public async Task Valid_NewlineOnlySourceWithoutBounds()
    {
        // A source with no cells establishes no bounding box, so
        // x.hb/x.mn/x.mx are all absent.
        const string json =
            """{"v":1,"lg":3,"sr":"\n","x":{"ni":1,"ip":[{"p":[0,0,0],"d":[1,0,0],"o":[0,0,0],"ss":[[]]}]}}""";

        var ok = TrySet(json, out var token, out var warnings);

        await Assert.That(ok).IsTrue();
        await Assert.That(warnings).IsEmpty();
        await Assert.That(token).IsNotNull();
    }

    [Test]
    public async Task FingerprintState_DroppedWithWarningByDefault()
    {
        const string json =
            """{"v":1,"lg":3,"sr":"12+.@","fp":["TIME"],"gt":{},"x":{"ni":1,"hb":true,"mn":[0,0,0],"mx":[4,0,0],"ip":[{"p":[0,0,0],"d":[1,0,0],"o":[0,0,0],"ss":[[]]}],"fs":[{"h":1414090053,"e":[{"v":[1]}]}]}}""";

        var ok = TrySet(json, out var token, out var warnings);

        await Assert.That(ok).IsTrue();
        await Assert.That(warnings.Count).IsEqualTo(1);
        await Assert.That(warnings[0].Code).IsEqualTo(
            FungeStateJsonWarningCode.FingerprintStateNotRestorable);
        var decoded = FungeStateTokenCodec.Decode(token!, default).Data;
        await Assert.That(decoded.Fingerprints).IsEquivalentTo(["TIME"]);
        await Assert.That(decoded.ExecutionState.FingerprintStates).IsEmpty();
    }

    [Test]
    public async Task FingerprintState_RestoredWithWarningUnderForce()
    {
        const string json =
            """{"v":1,"lg":3,"sr":"12+.@","fp":["TIME"],"gt":{},"x":{"ni":1,"hb":true,"mn":[0,0,0],"mx":[4,0,0],"ip":[{"p":[0,0,0],"d":[1,0,0],"o":[0,0,0],"ss":[[]]}],"fs":[{"h":1414090053,"e":[{"v":[1]}]}]}}""";

        var ok = TrySet(json, out var token, out var warnings, force: true);

        await Assert.That(ok).IsTrue();
        await Assert.That(warnings.Count).IsEqualTo(1);
        await Assert.That(warnings[0].Code).IsEqualTo(
            FungeStateJsonWarningCode.FingerprintStateRestored);
        var decoded = FungeStateTokenCodec.Decode(token!, default).Data;
        await Assert.That(decoded.ExecutionState.FingerprintStates.Count)
            .IsEqualTo(1);
        await Assert.That(
            decoded.ExecutionState.FingerprintStates[0].Entries[0].Values)
            .IsEquivalentTo([1L]);
    }

    [Test]
    public async Task FingerprintState_EmptyShells_NeedNoForceNoWarning()
    {
        const string json =
            """{"v":1,"lg":3,"sr":"12+.@","fp":["TIME"],"gt":{},"x":{"ni":1,"hb":true,"mn":[0,0,0],"mx":[4,0,0],"ip":[{"p":[0,0,0],"d":[1,0,0],"o":[0,0,0],"ss":[[]]}],"fs":[{"h":1414090053}]}}""";

        var ok = TrySet(json, out var token, out var warnings);

        await Assert.That(ok).IsTrue();
        await Assert.That(warnings).IsEmpty();
        var decoded = FungeStateTokenCodec.Decode(token!, default).Data;
        await Assert.That(decoded.ExecutionState.FingerprintStates.Count)
            .IsEqualTo(1);
    }

    [Test]
    public async Task FingerprintState_ForceValidatesShape()
    {
        // TIME entries are one 0/1 value; 2 is rejected by its
        // RestoreState under --force, and silently dropped (with
        // the warning) without it.
        const string json =
            """{"v":1,"lg":3,"sr":"12+.@","fp":["TIME"],"gt":{},"x":{"ni":1,"hb":true,"mn":[0,0,0],"mx":[4,0,0],"ip":[{"p":[0,0,0],"d":[1,0,0],"o":[0,0,0],"ss":[[]]}],"fs":[{"h":1414090053,"e":[{"v":[2]}]}]}}""";
        await AssertRejected(
            json, FungeStateJsonWarningCode.InvalidValue, force: true);
        var ok = TrySet(json, out _, out var warnings);
        await Assert.That(ok).IsTrue();
        await Assert.That(warnings[0].Code).IsEqualTo(
            FungeStateJsonWarningCode.FingerprintStateNotRestorable);

        // BOOL cannot restore state at all.
        const string boolJson =
            """{"v":1,"lg":3,"sr":"12+.@","fp":["BOOL"],"gt":{},"x":{"ni":1,"hb":true,"mn":[0,0,0],"mx":[4,0,0],"ip":[{"p":[0,0,0],"d":[1,0,0],"o":[0,0,0],"ss":[[]]}],"fs":[{"h":1112493900,"e":[{"v":[1]}]}]}}""";
        await AssertRejected(
            boolJson, FungeStateJsonWarningCode.InvalidValue, force: true);

        // An empty shell for a non-capturing fingerprint restores
        // fine under force (and still warns that force was used
        // only when entries exist, so here it is silent).
        const string shellJson =
            """{"v":1,"lg":3,"sr":"12+.@","fp":["BOOL","TIME"],"gt":{},"x":{"ni":1,"hb":true,"mn":[0,0,0],"mx":[4,0,0],"ip":[{"p":[0,0,0],"d":[1,0,0],"o":[0,0,0],"ss":[[]]}],"fs":[{"h":1112493900},{"h":1414090053,"e":[{"v":[1]}]}]}}""";
        var shellOk = TrySet(shellJson, out _, out var shellWarnings, force: true);
        await Assert.That(shellOk).IsTrue();
        await Assert.That(shellWarnings[0].Code).IsEqualTo(
            FungeStateJsonWarningCode.FingerprintStateRestored);
    }

    [Test]
    public async Task TryGetState_FingerprintState_Warns()
    {
        var state = new FungeExecutionState(
            0, 1, false, 0, 0, 0,
            [new FungeInstructionPointerState(
                0, new FungeVector(0, 0, 0), FungeVector.East,
                new FungeVector(0, 0, 0),
                false, false, false, false, false, [[]], [])],
            [], true, new FungeVector(0, 0, 0), new FungeVector(4, 0, 0),
            [new FungeFingerprintState(1414090053,
                [new FingerprintStateEntry(0, [1])])]);
        var token = FungeStateTokenCodec.Encode(
            new FungeStateTokenData(
                "12+.@", null, ["TIME"], 0, 0, false,
                FungeStateTokenGates.None, state),
            includeSource: true, default)!;

        var ok = FungeStateJsonConversion.TryGetState(
            token, out var envelope, out var warnings);

        await Assert.That(ok).IsTrue();
        await Assert.That(envelope!.State.FingerprintStates).IsNotNull();
        await Assert.That(warnings.Count).IsEqualTo(1);
        await Assert.That(warnings[0].Code).IsEqualTo(
            FungeStateJsonWarningCode.FingerprintStateNotRestorable);
    }

    [Test]
    public async Task TryGetState_Rejections_MapToCodes()
    {
        var ok = FungeStateJsonConversion.TryGetState(
            "not-a-token", out var envelope, out var warnings);
        await Assert.That(ok).IsFalse();
        await Assert.That(envelope).IsNull();
        await Assert.That(warnings[0].Code)
            .IsEqualTo(FungeStateJsonWarningCode.InvalidToken);

        ok = FungeStateJsonConversion.TryGetState(
            CraftToken(languageTag: 1), out _, out warnings);
        await Assert.That(ok).IsFalse();
        await Assert.That(warnings[0].Code)
            .IsEqualTo(FungeStateJsonWarningCode.LanguageMismatch);

        ok = FungeStateJsonConversion.TryGetState(
            CraftToken(version: 2), out _, out warnings);
        await Assert.That(ok).IsFalse();
        await Assert.That(warnings[0].Code)
            .IsEqualTo(FungeStateJsonWarningCode.UnsupportedVersion);

        ok = FungeStateJsonConversion.TryGetState(
            new string('1', FungeStateTokenCodec.MaxTokenLength + 1),
            out _, out warnings);
        await Assert.That(ok).IsFalse();
        await Assert.That(warnings[0].Code)
            .IsEqualTo(FungeStateJsonWarningCode.LimitExceeded);

        await Assert.That(() => FungeStateJsonConversion.TryGetState(
                null!, out _, out _))
            .Throws<ArgumentNullException>();
    }

    static string CraftToken(byte version = 1, byte languageTag = 3)
    {
        var bytes = new byte[5 + 1 + 4];
        bytes[0] = (byte)'E';
        bytes[1] = (byte)'S';
        bytes[2] = version;
        bytes[3] = languageTag;
        bytes[4] = 0b100;
        BinaryPrimitives.WriteUInt32LittleEndian(
            bytes.AsSpan(6), StateTokenFormat.Crc32(bytes.AsSpan(0, 6)));
        return StateTokenBase58.Encode(bytes);
    }

    [Test]
    public async Task EnvelopeRejections()
    {
        (string Json, FungeStateJsonWarningCode Code)[] cases =
        [
            ("not json", FungeStateJsonWarningCode.InvalidJson),
            ("[1]", FungeStateJsonWarningCode.InvalidValue),
            (Valid.Replace("\"v\":1", "\"v\":1,\"v\":1"),
                FungeStateJsonWarningCode.DuplicateKey),
            (Valid.Replace("\"gt\":{}", "\"gt\":{},\"zz\":1"),
                FungeStateJsonWarningCode.UnknownKey),
            (Valid.Replace("\"gt\":{}", "\"gt\":{},\"a b c d e f g h i j\":1"),
                FungeStateJsonWarningCode.UnknownKey),
            (Valid.Replace("\"v\":1,", ""),
                FungeStateJsonWarningCode.MissingKey),
            (Valid.Replace("\"lg\":3,", ""),
                FungeStateJsonWarningCode.MissingKey),
            (Valid.Replace("\"v\":1", "\"v\":2"),
                FungeStateJsonWarningCode.UnsupportedVersion),
            (Valid.Replace("\"v\":1", "\"v\":\"1\""),
                FungeStateJsonWarningCode.InvalidValue),
            (Valid.Replace("\"lg\":3", "\"lg\":1"),
                FungeStateJsonWarningCode.LanguageMismatch),
            (Valid.Replace("\"sr\":\"12+.@\"", "\"sh\":\"00\""),
                FungeStateJsonWarningCode.HashOnlySource),
            (Valid.Replace("\"sr\":\"12+.@\"", "\"sr\":\"12+.@\",\"sh\":\"00\""),
                FungeStateJsonWarningCode.ConflictingSource),
            (Valid.Replace("\"sr\":\"12+.@\",", ""),
                FungeStateJsonWarningCode.MissingKey),
            (Valid.Replace("\"sr\":\"12+.@\"", "\"sr\":\"\""),
                FungeStateJsonWarningCode.InvalidSource),
            (Valid.Replace("\"sr\":\"12+.@\"", "\"sr\":5"),
                FungeStateJsonWarningCode.InvalidValue),
            (Valid.Replace(",\"x\":", ",\"y\":"),
                FungeStateJsonWarningCode.UnknownKey),
            ($$"""{"v":1,"lg":3,"sr":"12+.@"}""",
                FungeStateJsonWarningCode.MissingKey),
            (Valid.Replace("\"fp\":[]", "\"fp\":\"BOOL\""),
                FungeStateJsonWarningCode.InvalidValue),
            (Valid.Replace("\"fp\":[]", "\"fp\":[5]"),
                FungeStateJsonWarningCode.InvalidValue),
            (Valid.Replace("\"fp\":[]", "\"fp\":[\"FILE\"]"),
                FungeStateJsonWarningCode.FingerprintNotAllowed),
            (Valid.Replace("\"fp\":[]", "\"fp\":[\"NOPE\"]"),
                FungeStateJsonWarningCode.FingerprintNotAllowed),
            (Valid.Replace("\"fp\":[]", "\"fp\":[\"BOOL\",\"BOOL\"]"),
                FungeStateJsonWarningCode.InvalidValue),
            (Valid.Replace("\"gt\":{}", "\"gt\":{\"se\":true}"),
                FungeStateJsonWarningCode.GatesNotAllowed),
            (Valid.Replace("\"gt\":{}", "\"gt\":{\"fi\":true}"),
                FungeStateJsonWarningCode.GatesNotAllowed),
            (Valid.Replace("\"gt\":{}", "\"gt\":{\"zz\":true}"),
                FungeStateJsonWarningCode.UnknownKey),
            (Valid.Replace("\"gt\":{}", "\"gt\":{\"se\":1}"),
                FungeStateJsonWarningCode.InvalidValue),
            (Valid.Replace("\"gt\":{}", "\"gt\":[]"),
                FungeStateJsonWarningCode.InvalidValue),
            (Valid.Replace("\"gt\":{}", "\"gt\":{},\"st\":-1"),
                FungeStateJsonWarningCode.InvalidValue),
            (Valid.Replace("\"gt\":{}", "\"gt\":{},\"st\":1000000000001"),
                FungeStateJsonWarningCode.LimitExceeded),
            (Valid.Replace("\"gt\":{}", "\"gt\":{},\"ic\":1.5"),
                FungeStateJsonWarningCode.InvalidValue),
            (Valid.Replace("\"gt\":{}", "\"gt\":{},\"cl\":1"),
                FungeStateJsonWarningCode.InvalidValue),
        ];
        foreach (var (json, code) in cases)
            await AssertRejected(json, code);

        // Force does not widen past gates / allowlist / hash-only.
        await AssertRejected(
            Valid.Replace("\"gt\":{}", "\"gt\":{\"fo\":true}"),
            FungeStateJsonWarningCode.GatesNotAllowed, force: true);
        await AssertRejected(
            Valid.Replace("\"fp\":[]", "\"fp\":[\"SOCK\"]"),
            FungeStateJsonWarningCode.FingerprintNotAllowed, force: true);
        await AssertRejected(
            Valid.Replace("\"sr\":\"12+.@\"", "\"sh\":\"00\""),
            FungeStateJsonWarningCode.HashOnlySource, force: true);
    }

    [Test]
    public async Task StateRejections()
    {
        (string X, FungeStateJsonWarningCode Code)[] cases =
        [
            // sct: truncated changed cells, also under force (below).
            (X.Replace("\"ip\":", "\"sct\":100001,\"ip\":"),
                FungeStateJsonWarningCode.SpaceChangesTruncated),
            (X.Replace("\"ip\":", "\"sct\":\"x\",\"ip\":"),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace("\"ni\":1", "\"ni\":-1"),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace("\"ni\":1", "\"ni\":\"1\""),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace("\"hb\":true", "\"hb\":true,\"qt\":true"),
                FungeStateJsonWarningCode.CompletedState),
            (X.Replace($"\"ip\":[{Ip}]", "\"ip\":[]"),
                FungeStateJsonWarningCode.CompletedState),
            (X.Replace($",\"ip\":[{Ip}]", ""),
                FungeStateJsonWarningCode.CompletedState),
            (X.Replace("\"hb\":true", "\"hb\":true,\"rd\":1000000001"),
                FungeStateJsonWarningCode.LimitExceeded),
            (X.Replace("\"hb\":true", "\"hb\":true,\"rs\":-1"),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace("\"hb\":true", "\"hb\":true,\"rs\":4294967296"),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace("\"mn\":[0,0,0]", "\"mn\":[0,0]"),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace("\"mn\":[0,0,0]", "\"mn\":[0,0,0,0]"),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace("\"mn\":[0,0,0]", "\"mn\":\"x\""),
                FungeStateJsonWarningCode.InvalidValue),
            // Bounds consistency with the embedded source.
            (X.Replace("\"hb\":true,", ""),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace("\"mn\":[0,0,0]", "\"mn\":[1,0,0]"),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace("\"mx\":[4,0,0]", "\"mx\":[3,0,0]"),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace("\"mn\":[0,0,0],\"mx\":[4,0,0]",
                    "\"mn\":[5,0,0],\"mx\":[4,0,0]"),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace("\"ip\":",
                    "\"sc\":[{\"p\":[9,0,0],\"c\":64}],\"ip\":"),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace("\"ip\":",
                    "\"sc\":[{\"p\":[1,0,0],\"c\":50}],\"ip\":"),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace("\"ip\":",
                    "\"sc\":[{\"p\":[1,0,0],\"c\":64},{\"p\":[1,0,0],\"c\":65}],\"ip\":"),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace("\"ip\":", "\"sc\":[{\"c\":64}],\"ip\":"),
                FungeStateJsonWarningCode.MissingKey),
            (X.Replace("\"ip\":", "\"sc\":[{\"p\":[1,0,0],\"zz\":1}],\"ip\":"),
                FungeStateJsonWarningCode.UnknownKey),
            // Instruction pointers.
            (X.Replace(Ip, Ip.Replace("\"ss\":[[]]", "\"ss\":[]")),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace(Ip, Ip.Replace(",\"ss\":[[]]", "")),
                FungeStateJsonWarningCode.MissingKey),
            (X.Replace(Ip, Ip.Replace("\"p\":[0,0,0],", "")),
                FungeStateJsonWarningCode.MissingKey),
            (X.Replace(Ip, Ip.Replace("\"ss\":[[]]", "\"ss\":[[\"x\"]]")),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace(Ip, Ip.Replace("\"ss\":[[]]", "\"md\":32,\"ss\":[[]]")),
                FungeStateJsonWarningCode.LimitExceeded),
            (X.Replace(Ip, Ip.Replace("\"ss\":[[]]", "\"md\":-1,\"ss\":[[]]")),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace(Ip, Ip.Replace("\"ss\":[[]]", "\"id\":1,\"ss\":[[]]")),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace(Ip, Ip.Replace("\"ss\":[[]]", "\"id\":-1,\"ss\":[[]]")),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace($"\"ip\":[{Ip}]", $"\"ip\":[{Ip},{Ip}]"),
                FungeStateJsonWarningCode.InvalidValue),
            // Semantics.
            (X.Replace(Ip, Ip.Replace("\"ss\":[[]]",
                    "\"ss\":[[]],\"sy\":[{\"l\":\"A\"}]")),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace(Ip, Ip.Replace("\"ss\":[[]]",
                    "\"ss\":[[]],\"sy\":[{\"i\":[{\"h\":0,\"l\":\"B\"}]}]")),
                FungeStateJsonWarningCode.MissingKey),
            (X.Replace(Ip, Ip.Replace("\"ss\":[[]]",
                    "\"ss\":[[]],\"sy\":[{\"l\":\"A\",\"i\":[]}]")),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace(Ip, Ip.Replace("\"ss\":[[]]",
                    "\"ss\":[[]],\"sy\":[{\"l\":\"a\",\"i\":[{\"h\":0,\"l\":\"B\"}]}]")),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace(Ip, Ip.Replace("\"ss\":[[]]",
                    "\"ss\":[[]],\"sy\":[{\"l\":\"AB\",\"i\":[{\"h\":0,\"l\":\"B\"}]}]")),
                FungeStateJsonWarningCode.InvalidValue),
            (X.Replace(Ip, Ip.Replace("\"ss\":[[]]",
                    "\"ss\":[[]],\"sy\":[{\"l\":\"A\",\"i\":[{\"l\":\"B\"}]}]")),
                FungeStateJsonWarningCode.MissingKey),
            (X.Replace(Ip, Ip.Replace("\"ss\":[[]]",
                    "\"ss\":[[]],\"sy\":[{\"l\":\"A\",\"i\":[{\"h\":1112493900,\"l\":\"N\"}]}]")),
                FungeStateJsonWarningCode.FingerprintNotAllowed),
            (X.Replace(Ip, Ip.Replace("\"ss\":[[]]",
                    "\"ss\":[[]],\"sy\":[{\"l\":\"A\",\"i\":[{\"h\":0,\"l\":\"B\"}]},{\"l\":\"A\",\"i\":[{\"h\":0,\"l\":\"C\"}]}]")),
                FungeStateJsonWarningCode.InvalidValue),
            // Fingerprint state structure.
            (X.Replace("\"ip\":", "\"fs\":[{\"e\":[]}],\"ip\":"),
                FungeStateJsonWarningCode.MissingKey),
            (X.Replace("\"ip\":", "\"fs\":[{\"h\":1414090053,\"e\":[{\"v\":[1]}]}],\"ip\":"),
                FungeStateJsonWarningCode.FingerprintNotAllowed),
        ];
        foreach (var (x, code) in cases)
            await AssertRejected(WithX(x), code);

        await AssertRejected(
            WithX(X.Replace("\"ip\":", "\"sct\":100001,\"ip\":")),
            FungeStateJsonWarningCode.SpaceChangesTruncated, force: true);
        await AssertRejected(
            WithX(X.Replace("\"hb\":true", "\"hb\":true,\"qt\":true")),
            FungeStateJsonWarningCode.CompletedState, force: true);

        // Semantics letter the enabled fingerprint does not provide.
        await AssertRejected(
            Valid.Replace("\"fp\":[]", "\"fp\":[\"BOOL\"]")
                .Replace(Ip, Ip.Replace("\"ss\":[[]]",
                    "\"ss\":[[]],\"sy\":[{\"l\":\"A\",\"i\":[{\"h\":1112493900,\"l\":\"Q\"}]}]")),
            FungeStateJsonWarningCode.InvalidValue);
        // Duplicate fs handprint / entry key (TIME enabled).
        var time = Valid.Replace("\"fp\":[]", "\"fp\":[\"TIME\"]");
        await AssertRejected(
            time.Replace("\"ip\":",
                "\"fs\":[{\"h\":1414090053},{\"h\":1414090053}],\"ip\":"),
            FungeStateJsonWarningCode.InvalidValue);
        await AssertRejected(
            time.Replace("\"ip\":",
                "\"fs\":[{\"h\":1414090053,\"e\":[{\"v\":[1]},{\"v\":[0]}]}],\"ip\":"),
            FungeStateJsonWarningCode.InvalidValue);
        await AssertRejected(
            time.Replace("\"ip\":",
                "\"fs\":[{\"h\":1414090053,\"e\":[{\"k\":\"x\",\"v\":[1]}]}],\"ip\":"),
            FungeStateJsonWarningCode.InvalidValue);
    }

    [Test]
    public async Task Limits()
    {
        // Whole-document length, before parsing.
        await AssertRejected(
            new string(' ', FungeStateJsonConversion.MaxJsonLength + 1),
            FungeStateJsonWarningCode.LimitExceeded);
        // Unpaired surrogates in the UTF-16 text, both shapes.
        await AssertRejected(
            Valid.Replace("12+.@", "12+.\uD800@"),
            FungeStateJsonWarningCode.InvalidJson);
        await AssertRejected(
            Valid.Replace("12+.@", "12+.\uDC00@"),
            FungeStateJsonWarningCode.InvalidJson);
        // \u-escaped unpaired surrogates are pure ASCII in the raw
        // text; System.Text.Json throws when unescaping them, which
        // must surface as InvalidJson, not crash (agy review).
        await AssertRejected(
            Valid.Replace("12+.@", "\\uD800@"),
            FungeStateJsonWarningCode.InvalidJson);
        await AssertRejected(
            Valid.Replace("\"fp\":[]", "\"fp\":[\"\\uDC00\"]"),
            FungeStateJsonWarningCode.InvalidJson);
        await AssertRejected(
            Valid.Replace("\"gt\":{}", "\"\\uD800\":1,\"gt\":{}"),
            FungeStateJsonWarningCode.InvalidJson);
        // Version/language are reported before unknown keys, so a
        // future-version or foreign document with keys this schema
        // does not define still maps to the right code.
        await AssertRejected(
            Valid.Replace("\"v\":1", "\"v\":2").Replace(
                "\"gt\":{}", "\"gt\":{},\"zz\":1"),
            FungeStateJsonWarningCode.UnsupportedVersion);
        await AssertRejected(
            Valid.Replace("\"lg\":3", "\"lg\":1").Replace(
                "\"gt\":{}", "\"gt\":{},\"zz\":1"),
            FungeStateJsonWarningCode.LanguageMismatch);
        // A paired surrogate is fine.
        var paired = TrySet(
            Valid.Replace("12+.@", "\U0001F600@")
                .Replace("\"mx\":[4,0,0]", "\"mx\":[2,0,0]"),
            out var pairedToken, out var pairedWarnings);
        await Assert.That(paired).IsTrue();
        await Assert.That(pairedWarnings).IsEmpty();
        await Assert.That(pairedToken).IsNotNull();
        // Source past the token source cap.
        await AssertRejected(
            Valid.Replace("12+.@", new string('@', 1_000_001)),
            FungeStateJsonWarningCode.LimitExceeded);
        // fp past the name cap (checked before allowlist).
        var manyNames = string.Join(",", Enumerable.Repeat("\"BOOL\"", 65));
        await AssertRejected(
            Valid.Replace("\"fp\":[]", $"\"fp\":[{manyNames}]"),
            FungeStateJsonWarningCode.LimitExceeded);
        // ip past the pointer cap.
        var manyIps = string.Join(",", Enumerable.Repeat(Ip, 10_001));
        await AssertRejected(
            WithX(X.Replace($"\"ip\":[{Ip}]", $"\"ip\":[{manyIps}]")),
            FungeStateJsonWarningCode.LimitExceeded);
        // Stack cells past the budget, across stacks.
        var bigStack = string.Join(",", Enumerable.Repeat("1", 600_000));
        await AssertRejected(
            WithX(X.Replace(Ip, Ip.Replace(
                "\"ss\":[[]]", $"\"ss\":[[{bigStack}],[{bigStack}]]"))),
            FungeStateJsonWarningCode.LimitExceeded);
        // Stack containers past the budget (empty stacks).
        var manyStacks = string.Join(",", Enumerable.Repeat("[]", 1_000_001));
        await AssertRejected(
            WithX(X.Replace(Ip, Ip.Replace(
                "\"ss\":[[]]", $"\"ss\":[{manyStacks}]"))),
            FungeStateJsonWarningCode.LimitExceeded);
        // Semantics instructions past the cell budget.
        var manyInstructions = string.Join(",",
            Enumerable.Repeat("{\"h\":0,\"l\":\"B\"}", 1_000_001));
        await AssertRejected(
            WithX(X.Replace(Ip, Ip.Replace("\"ss\":[[]]",
                $"\"ss\":[[]],\"sy\":[{{\"l\":\"A\",\"i\":[{manyInstructions}]}}]"))),
            FungeStateJsonWarningCode.LimitExceeded);
        // sc past the changed-cell cap.
        var manyChanges = string.Join(",",
            Enumerable.Repeat("{\"p\":[0,0,0]}", 2_000_001));
        await AssertRejected(
            WithX(X.Replace("\"ip\":", $"\"sc\":[{manyChanges}],\"ip\":")),
            FungeStateJsonWarningCode.LimitExceeded);
        // fs entries / values past their caps.
        var time = Valid.Replace("\"fp\":[]", "\"fp\":[\"TIME\"]");
        var manyEntries = string.Join(",",
            Enumerable.Range(0, 1_000_001)
                .Select(static i => $"{{\"k\":{i},\"v\":[1]}}"));
        await AssertRejected(
            time.Replace("\"ip\":",
                $"\"fs\":[{{\"h\":1414090053,\"e\":[{manyEntries}]}}],\"ip\":"),
            FungeStateJsonWarningCode.LimitExceeded);
        // Cumulative fs entries across two fingerprints.
        var halfEntries = string.Join(",",
            Enumerable.Range(0, 600_000)
                .Select(static i => $"{{\"k\":{i},\"v\":[1]}}"));
        await AssertRejected(
            Valid.Replace("\"fp\":[]", "\"fp\":[\"TIME\",\"REFC\"]")
                .Replace("\"ip\":",
                    $"\"fs\":[{{\"h\":1414090053,\"e\":[{halfEntries}]}},{{\"h\":1380271683,\"e\":[{halfEntries}]}}],\"ip\":"),
            FungeStateJsonWarningCode.LimitExceeded);
        // An entry with no v still counts one against the value
        // budget: filling it exactly, then one more entry, refuses.
        var fillValues = string.Join(",", Enumerable.Repeat("1", 3_999_999));
        await AssertRejected(
            time.Replace("\"ip\":",
                $"\"fs\":[{{\"h\":1414090053,\"e\":[{{\"v\":[{fillValues}]}},{{\"k\":1}}]}}],\"ip\":"),
            FungeStateJsonWarningCode.LimitExceeded);
        var manyValues = string.Join(",", Enumerable.Repeat("1", 4_000_000));
        await AssertRejected(
            time.Replace("\"ip\":",
                $"\"fs\":[{{\"h\":1414090053,\"e\":[{{\"v\":[{manyValues}]}}]}}],\"ip\":"),
            FungeStateJsonWarningCode.LimitExceeded);
    }

    [Test]
    public async Task TokenTooLarge_IncompressibleStack()
    {
        var random = new Random(42);
        var builder = new StringBuilder();
        for (var i = 0; i < 1_000_000; i++)
        {
            if (i > 0)
                builder.Append(',');
            builder.Append(random.Next(int.MinValue, int.MaxValue));
        }
        var json = WithX(X.Replace(Ip, Ip.Replace(
            "\"ss\":[[]]", $"\"ss\":[[{builder}]]")));

        await AssertRejected(json, FungeStateJsonWarningCode.TokenTooLarge);
    }

    [Test]
    public async Task RoundTripMismatch_InjectedVerification()
    {
        var ok = FungeStateJsonConversion.TrySetStateCore(
            Valid, false,
            static (_, _, _) => new FungeStateJsonWarning(
                FungeStateJsonWarningCode.RoundTripMismatch, "injected"),
            out var token, out var warnings);

        await Assert.That(ok).IsFalse();
        await Assert.That(token).IsNull();
        await Assert.That(warnings[0].Code)
            .IsEqualTo(FungeStateJsonWarningCode.RoundTripMismatch);
    }

    [Test]
    public async Task VerifyIssuedToken_MismatchShapes()
    {
        var ok = TrySet(Valid, out var token, out _);
        await Assert.That(ok).IsTrue();
        var data = FungeStateTokenCodec.Decode(token!, default).Data;

        await Assert.That(FungeStateJsonConversion.VerifyIssuedToken(
                data, token!, default))
            .IsNull();
        await Assert.That(FungeStateJsonConversion.VerifyIssuedToken(
                data, "not-a-token", default)!.Code)
            .IsEqualTo(FungeStateJsonWarningCode.RoundTripMismatch);
        var other = data with { Steps = data.Steps + 1 };
        await Assert.That(FungeStateJsonConversion.VerifyIssuedToken(
                other, token!, default)!.Code)
            .IsEqualTo(FungeStateJsonWarningCode.RoundTripMismatch);
    }

    [Test]
    public async Task NullAndCancelled()
    {
        await Assert.That(() => TrySet(null!, out _, out _))
            .Throws<ArgumentNullException>();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.That(() => FungeStateJsonConversion.TrySetState(
                Valid, false, out _, out _, cancellation.Token))
            .Throws<OperationCanceledException>();
    }
}
