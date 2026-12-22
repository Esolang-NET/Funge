using Esolang.Funge.Parser;
using System.Text;

namespace Esolang.Funge.Processor.Tests;

/// <summary>
/// Tests for the read-only state-token-to-JSON view
/// (<see cref="FungeStateTokenJson"/>): the short-key envelope shared
/// by the CLI <c>state</c> subcommand and the MCP
/// <c>funge_state</c> tool. Keys are 1-2 characters, null/false/0
/// values are omitted (a missing key reads as the default), and the
/// fingerprint list (<c>fp</c>) and gates (<c>gt</c>) are always
/// present as audit information.
/// </summary>
public class FungeStateTokenJsonTests
{
    static FungeExecutionState State(
        long steps = 0,
        int nextId = 0,
        bool quit = false,
        int exitCode = 0,
        uint randomSeed = 0,
        long randomDraws = 0,
        IReadOnlyList<FungeInstructionPointerState>? ips = null,
        IReadOnlyList<FungeSpaceChange>? spaceChanges = null,
        bool hasBounds = false,
        FungeVector? spaceMin = null,
        FungeVector? spaceMax = null,
        IReadOnlyList<FungeFingerprintState>? fingerprintStates = null)
        => new(
            Steps: steps,
            NextInstructionPointerId: nextId,
            Quit: quit,
            ExitCode: exitCode,
            RandomSeed: randomSeed,
            RandomDraws: randomDraws,
            InstructionPointers: ips ?? [],
            SpaceChanges: spaceChanges ?? [],
            HasSpaceBounds: hasBounds,
            SpaceMin: spaceMin ?? new FungeVector(0, 0, 0),
            SpaceMax: spaceMax ?? new FungeVector(0, 0, 0),
            FingerprintStates: fingerprintStates ?? []);

    static FungeStateTokenData Data(
        string? source = "@",
        byte[]? sourceHash = null,
        IReadOnlyList<string>? fingerprints = null,
        long steps = 0,
        long inputConsumed = 0,
        bool inputClosed = false,
        FungeStateTokenGates? gates = null,
        FungeExecutionState? state = null)
        => new(
            source,
            sourceHash,
            fingerprints ?? [],
            steps,
            inputConsumed,
            inputClosed,
            gates ?? FungeStateTokenGates.None,
            state ?? State(steps: steps));

    [Test]
    public async Task Minimal_OmitsDefaultsButKeepsAuditFields()
    {
        var json = FungeStateTokenJson.Serialize(
            FungeStateTokenJson.FromData(Data()));

        // v/lg always, sr embedded, fp/gt present even when empty,
        // st/ic/cl and every x default omitted.
        await Assert.That(json).IsEqualTo(
            """{"v":1,"lg":3,"sr":"@","fp":[],"gt":{},"x":{}}""");
    }

    [Test]
    public async Task HashOnly_ShowsSourceHashHexInsteadOfSource()
    {
        var hash = new byte[16];
        for (var i = 0; i < hash.Length; i++)
            hash[i] = (byte)(0xA0 + i);
        var json = FungeStateTokenJson.Serialize(FungeStateTokenJson.FromData(
            Data(source: null, sourceHash: hash)));

        await Assert.That(json).IsEqualTo(
            """{"v":1,"lg":3,"sh":"a0a1a2a3a4a5a6a7a8a9aaabacadaeaf","fp":[],"gt":{},"x":{}}""");
    }

    [Test]
    public async Task FullState_EveryFieldWithShortKeys()
    {
        var ip = new FungeInstructionPointerState(
            Id: 2,
            Position: new FungeVector(3, 4, 5),
            Delta: new FungeVector(0, 1, 0),
            Offset: new FungeVector(-1, 0, 2),
            StringMode: true,
            HoverMode: true,
            InvertMode: true,
            QueueMode: true,
            SwitchMode: true,
            StackStack: [[1, 2], []],
            Semantics:
            [
                new FungeSemanticsStack('A',
                    [new FungeSemanticsInstruction(0x424F4F4C, 'N')]),
                new FungeSemanticsStack('B', []),
            ]);
        var data = Data(
            source: "12+@",
            fingerprints: ["BOOL", "FILE"],
            steps: 906,
            inputConsumed: 7,
            inputClosed: true,
            gates: new FungeStateTokenGates(true, false, true),
            state: State(
                steps: 906,
                nextId: 3,
                quit: true,
                exitCode: 7,
                randomSeed: 42,
                randomDraws: 5,
                ips: [ip],
                spaceChanges:
                [
                    new FungeSpaceChange(new FungeVector(1, 2, 0), 64),
                    new FungeSpaceChange(new FungeVector(9, 9, 9), 0),
                ],
                hasBounds: true,
                spaceMin: new FungeVector(0, 0, 0),
                spaceMax: new FungeVector(3, 0, 0),
                fingerprintStates:
                [
                    new FungeFingerprintState(0x424F4F4C,
                        [new FingerprintStateEntry(2, [10, -20]),
                         new FingerprintStateEntry(0, [])]),
                    new FungeFingerprintState(0x4E554C4C, []),
                ]));

        var json = FungeStateTokenJson.Serialize(
            FungeStateTokenJson.FromData(data));

        await Assert.That(json).IsEqualTo(
            """{"v":1,"lg":3,"sr":"12+@","fp":["BOOL","FILE"],"gt":{"se":true,"fo":true},"st":906,"ic":7,"cl":true,"x":{"ni":3,"qt":true,"ec":7,"rs":42,"rd":5,"hb":true,"mn":[0,0,0],"mx":[3,0,0],"sc":[{"p":[1,2,0],"c":64},{"p":[9,9,9]}],"ip":[{"id":2,"p":[3,4,5],"d":[0,1,0],"o":[-1,0,2],"md":31,"ss":[[1,2],[]],"sy":[{"l":"A","i":[{"h":1112493900,"l":"N"}]},{"l":"B"}]}],"fs":[{"h":1112493900,"e":[{"k":2,"v":[10,-20]},{}]},{"h":1314212940}]}}""");
    }

    [Test]
    public async Task BoundsWithoutFlag_ShowOnlyNonOriginPoints()
    {
        // No established bounding box: a non-origin point is still
        // state worth showing, the origin point is the default.
        var json = FungeStateTokenJson.Serialize(FungeStateTokenJson.FromData(
            Data(state: State(
                hasBounds: false,
                spaceMin: new FungeVector(-2, 0, 0),
                spaceMax: new FungeVector(0, 0, 0)))));

        await Assert.That(json).IsEqualTo(
            """{"v":1,"lg":3,"sr":"@","fp":[],"gt":{},"x":{"mn":[-2,0,0]}}""");
    }

    [Test]
    public async Task SpaceChanges_TruncatedAtCapWithTotal()
    {
        var changes = new List<FungeSpaceChange>(
            FungeStateTokenJson.MaxSpaceChangesInJson + 1);
        for (var i = 0; i <= FungeStateTokenJson.MaxSpaceChangesInJson; i++)
            changes.Add(new FungeSpaceChange(new FungeVector(i, 0, 0), 1));
        var envelope = FungeStateTokenJson.FromData(
            Data(state: State(spaceChanges: changes)));

        await Assert.That(envelope.State.SpaceChanges!.Length)
            .IsEqualTo(FungeStateTokenJson.MaxSpaceChangesInJson);
        await Assert.That(envelope.State.SpaceChangesTotal)
            .IsEqualTo(FungeStateTokenJson.MaxSpaceChangesInJson + 1);
        var json = FungeStateTokenJson.Serialize(envelope);
        await Assert.That(json).Contains(
            $"\"sct\":{FungeStateTokenJson.MaxSpaceChangesInJson + 1}");
        // The cap is the documented output-size bound: 100,000
        // entries of this shape stay well under 4 MB of JSON.
        await Assert.That(Encoding.UTF8.GetByteCount(json))
            .IsLessThan(4_000_000);
    }

    [Test]
    public async Task FromToken_DecodesIssuedToken()
    {
        var data = Data(
            source: "12+.@",
            fingerprints: ["BOOL"],
            steps: 4,
            state: State(
                steps: 4,
                nextId: 1,
                randomSeed: 1,
                ips:
                [
                    new FungeInstructionPointerState(
                        0, new FungeVector(4, 0, 0), FungeVector.East,
                        new FungeVector(0, 0, 0),
                        false, false, false, false, false, [[3]], []),
                ],
                hasBounds: true,
                spaceMax: new FungeVector(4, 0, 0)));
        var token = FungeStateTokenCodec.Encode(data, includeSource: true, default);
        await Assert.That(token).IsNotNull();

        var json = FungeStateTokenJson.Serialize(
            FungeStateTokenJson.FromToken(token!));

        await Assert.That(json).IsEqualTo(
            """{"v":1,"lg":3,"sr":"12+.@","fp":["BOOL"],"gt":{},"st":4,"x":{"ni":1,"rs":1,"hb":true,"mn":[0,0,0],"mx":[4,0,0],"ip":[{"p":[4,0,0],"d":[1,0,0],"o":[0,0,0],"ss":[[3]]}]}}""");
    }

    [Test]
    public async Task FromToken_InvalidToken_Throws()
        => await Assert.That(() => FungeStateTokenJson.FromToken("not-a-token"))
            .Throws<FungeStateTokenException>();

    [Test]
    public async Task NullArguments_Throw()
    {
        await Assert.That(() => FungeStateTokenJson.FromData(null!))
            .Throws<ArgumentNullException>();
        await Assert.That(() => FungeStateTokenJson.Serialize(null!))
            .Throws<ArgumentNullException>();
    }
}
