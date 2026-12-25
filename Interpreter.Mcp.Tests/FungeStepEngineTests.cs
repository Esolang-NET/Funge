using Esolang.Funge.Interpreter.Step;
using Esolang.Funge.Processor;

namespace Esolang.Funge.Interpreter.Mcp.Tests;

public class FungeStepEngineTests
{
    static FungeHostPolicy Policy(
        int maxStateEntries = 64,
        int maxStateValueChars = 1_000_000,
        int maxStateTotalChars = 1_000_000,
        int maxGenericEntries = 100_000,
        int maxGenericValues = 1_000_000)
        => new(
            RejectEnabledGates: false,
            AllowedFingerprintNames: null,
            FingerprintNotAllowedError: static name => $"not allowed {name}",
            MaxStackCells: null,
            MaxSpaceCells: null,
            MaxInstructionPointers: null,
            MaxCellsPerInstruction: null,
            MaxFingerprintStateEntries: maxStateEntries,
            MaxFingerprintStateValueLength: maxStateValueChars,
            MaxFingerprintStateTotalLength: maxStateTotalChars,
            MaxFingerprintStateEntryCount: maxGenericEntries,
            MaxFingerprintStateValueCount: maxGenericValues);

    sealed class FakeFingerprint(
        string name,
        IReadOnlyList<FingerprintStateEntry>? entries = null,
        bool capture = true,
        bool throwOnCapture = false) : IFingerprint, IFingerprintStateCapture, IAsyncDisposable
    {
        public bool Disposed { get; private set; }
        public IReadOnlyList<FingerprintStateEntry>? Restored { get; private set; }
        public int Handprint => FingerprintHandprint.Compute(name);
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions =>
            new Dictionary<char, FingerprintInstructionDefinition>();
        public bool TryCaptureState(out IReadOnlyList<FingerprintStateEntry> captured)
        {
            if (throwOnCapture)
                throw new InvalidOperationException("capture boom");
            captured = entries ?? [];
            return capture;
        }
        public void RestoreState(IReadOnlyList<FingerprintStateEntry> restored)
            => Restored = restored;
        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    sealed class TextFakeFingerprint(
        string? text = "custom",
        bool capture = true) : IFingerprint, IFingerprintStateText
    {
        public string? Restored { get; private set; }
        public int Handprint => FingerprintHandprint.Compute("TEXT");
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions =>
            new Dictionary<char, FingerprintInstructionDefinition>();
        public bool TryCaptureState(out IReadOnlyList<FingerprintStateEntry> entries)
        {
            entries = [new FingerprintStateEntry(0, [1])];
            return true;
        }
        public void RestoreState(IReadOnlyList<FingerprintStateEntry> entries)
            => Restored = "entries";
        public bool TryCaptureStateText(out string? captured)
        {
            captured = text;
            return capture;
        }
        public void RestoreStateText(string restored)
        {
            if (restored == "bad")
                throw new ArgumentException("bad text state");
            Restored = restored;
        }
    }

    [Test]
    public async Task GateWarnings_UnknownInstruction_Throws()
        => await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            async () => await Task.FromResult(
                FungeGateWarnings.Create(new FungeDisabledInstruction('x', "Nope"))));

    [Test]
    public async Task Factory_CreatesEveryBuiltInAndRejectsUnknown()
    {
        await Assert.That(FingerprintFactory.AllNames.Length).IsEqualTo(37);
        foreach (var name in FingerprintFactory.AllNames)
        {
            var fingerprint = FingerprintFactory.Create(name);
            await Assert.That(fingerprint).IsNotNull();
            await FingerprintFactory.DisposeAsync([fingerprint!]);
        }
        await Assert.That(FingerprintFactory.Create("NOPE")).IsNull();
    }

    [Test]
    public async Task Capture_GenericEncodingShapes()
    {
        var policy = Policy();
        var multi = new FakeFingerprint("FAKE",
            [new FingerprintStateEntry(-1, [1, -2]), new FingerprintStateEntry(3, [])]);
        var empty = new FakeFingerprint("EMPT", []);
        var declining = new FakeFingerprint("FILE", capture: false);
        var throwing = new FakeFingerprint("BOOM", throwOnCapture: true);
        var stateless = new TextFakeFingerprint(text: "");

        var (state, unavailable) = FingerprintStateText.Capture(
            [multi, empty, declining, throwing, stateless], policy);

        await Assert.That(state["FAKE"]).IsEqualTo("v1:-1=1,-2;3=");
        await Assert.That(state.ContainsKey("EMPT")).IsFalse();
        await Assert.That(state.ContainsKey("TEXT")).IsFalse();
        await Assert.That(unavailable.Length).IsEqualTo(2);
        await Assert.That(unavailable[0].Handprint).IsEqualTo("FILE");
        await Assert.That(unavailable[0].Reason).Contains("declined");
        await Assert.That(unavailable[1].Reason).Contains("capture boom");
    }

    [Test]
    public async Task Capture_CapsReportUnavailable()
    {
        var manyEntries = new FakeFingerprint("FAKE",
            [new FingerprintStateEntry(0, [1]), new FingerprintStateEntry(1, [2])]);
        var (state, unavailable) = FingerprintStateText.Capture(
            [manyEntries], Policy(maxGenericEntries: 1));
        await Assert.That(state).IsEmpty();
        await Assert.That(unavailable[0].Reason).Contains("too many entries or values");

        var manyValues = new FakeFingerprint("FAKE",
            [new FingerprintStateEntry(0, [1, 2])]);
        var (valuesState, valuesUnavailable) = FingerprintStateText.Capture(
            [manyValues], Policy(maxGenericValues: 1));
        await Assert.That(valuesUnavailable[0].Reason).Contains("too many entries or values");

        var longText = new TextFakeFingerprint(text: new string('x', 10));
        var (textState, textUnavailable) = FingerprintStateText.Capture(
            [longText], Policy(maxStateValueChars: 5));
        await Assert.That(textUnavailable[0].Reason).Contains("too large to capture");

        var decliningText = new TextFakeFingerprint(capture: false);
        var (declinedState, declinedUnavailable) = FingerprintStateText.Capture([decliningText], Policy());
        await Assert.That(declinedUnavailable[0].Reason).Contains("declined");
    }

    [Test]
    public async Task Capture_NonPrintableHandprintUsesHexKey()
    {
        var fingerprint = new FakeFingerprint("\u0001\u0002\u0003\u0004",
            [new FingerprintStateEntry(0, [7])]);

        var (state, _) = FingerprintStateText.Capture([fingerprint], Policy());

        await Assert.That(state.Keys.Single()).StartsWith("0X");
    }

    [Test]
    public async Task Restore_GenericDecodingAndErrors()
    {
        var policy = Policy();
        var fake = new FakeFingerprint("FAKE");
        var ok = FingerprintStateText.Restore(
            new Dictionary<string, string> { ["FAKE"] = "v1:-1=1,-2;3=" },
            [fake], policy);
        await Assert.That(ok).IsNull();
        await Assert.That(fake.Restored!.Count).IsEqualTo(2);
        await Assert.That(fake.Restored[0].Values).IsEquivalentTo(new long[] { 1, -2 });
        await Assert.That(fake.Restored[1].Values).IsEmpty();

        var empty = FingerprintStateText.Restore(
            new Dictionary<string, string> { ["FAKE"] = "v1:" }, [fake], policy);
        await Assert.That(empty).IsNull();
        await Assert.That(fake.Restored).IsEmpty();

        await Assert.That(FingerprintStateText.Restore(null, [fake], policy)).IsNull();
        await Assert.That(FingerprintStateText.Restore(
            new Dictionary<string, string>(), [fake], policy)).IsNull();

        var malformed = new[]
        {
            "v2:0=1", "v1:0", "v1:x=1", "v1:0=1;", "v1:0=1,,2", "v1:0= 1", "v1:0=99999999999999999999999",
        };
        foreach (var text in malformed)
        {
            var error = FingerprintStateText.Restore(
                new Dictionary<string, string> { ["FAKE"] = text }, [fake], policy);
            await Assert.That(error).Contains("fingerprintState");
        }

        var longMalformed = FingerprintStateText.Restore(
            new Dictionary<string, string> { ["FAKE"] = "v1:" + new string('x', 200) },
            [fake], policy);
        await Assert.That(longMalformed).Contains("...");

        var entryCap = FingerprintStateText.Restore(
            new Dictionary<string, string> { ["FAKE"] = "v1:0=1;1=2" },
            [fake], Policy(maxGenericEntries: 1));
        await Assert.That(entryCap).Contains("more than 1 state entries");

        var valueCap = FingerprintStateText.Restore(
            new Dictionary<string, string> { ["FAKE"] = "v1:0=1,2" },
            [fake], Policy(maxGenericValues: 1));
        await Assert.That(valueCap).Contains("more than 1 state values");

        var totalCap = FingerprintStateText.Restore(
            new Dictionary<string, string> { ["FAKE"] = "v1:0=12345" },
            [fake], Policy(maxStateTotalChars: 5));
        await Assert.That(totalCap).Contains("must total at most 5 characters");
    }

    [Test]
    public async Task Restore_TextFingerprint()
    {
        var fake = new TextFakeFingerprint();
        var ok = FingerprintStateText.Restore(
            new Dictionary<string, string> { ["TEXT"] = "hello" }, [fake], Policy());
        await Assert.That(ok).IsNull();
        await Assert.That(fake.Restored).IsEqualTo("hello");

        var bad = FingerprintStateText.Restore(
            new Dictionary<string, string> { ["TEXT"] = "bad" }, [fake], Policy());
        await Assert.That(bad).Contains("bad text state");
    }

    [Test]
    public async Task SaturatingAdd_Clamps()
    {
        await Assert.That(FungeStepEngine.SaturatingAdd(2, 3)).IsEqualTo(5);
        await Assert.That(FungeStepEngine.SaturatingAdd(long.MaxValue - 1, 10))
            .IsEqualTo(long.MaxValue);
    }

    [Test]
    public async Task Capture_TotalAndEntryCapsReportUnavailable()
    {
        var first = new FakeFingerprint("FAKE", [new FingerprintStateEntry(0, [1])]);
        var second = new FakeFingerprint("EMPT", [new FingerprintStateEntry(0, [2])]);
        var (state, unavailable) = FingerprintStateText.Capture(
            [first, second], Policy(maxStateTotalChars: 6));
        await Assert.That(state.Count).IsEqualTo(1);
        await Assert.That(unavailable[0].Reason).Contains("in total");

        var (entriesState, entriesUnavailable) = FingerprintStateText.Capture(
            [first, second], Policy(maxStateEntries: 1));
        await Assert.That(entriesState.Count).IsEqualTo(1);
        await Assert.That(entriesUnavailable[0].Reason).Contains("entries");

        // Encoded-length pre-check: many large values are rejected
        // without building the string.
        var huge = new FakeFingerprint("FAKE",
            [new FingerprintStateEntry(0, [long.MaxValue, long.MinValue])]);
        var (cappedState, cappedUnavailable) = FingerprintStateText.Capture(
            [huge], Policy(maxStateValueChars: 10));
        await Assert.That(cappedState).IsEmpty();
        await Assert.That(cappedUnavailable[0].Reason).Contains("too large");
    }

    [Test]
    public async Task FromCapturedEntries_MatchesTokenState()
    {
        var captured = new[]
        {
            new Processor.FungeFingerprintState(
                FingerprintHandprint.Compute("HRTI"),
                [new FingerprintStateEntry(0, [42])]),
            new Processor.FungeFingerprintState(
                FingerprintHandprint.Compute("BOOL"), []),
        };
        var (state, unavailable) = FingerprintStateText.FromCapturedEntries(
            captured, Policy());
        await Assert.That(state["HRTI"]).IsEqualTo("v1:0=42");
        await Assert.That(state.ContainsKey("BOOL")).IsFalse();
        await Assert.That(unavailable).IsEmpty();

        var (cappedState, cappedUnavailable) = FingerprintStateText.FromCapturedEntries(
            captured, Policy(maxStateValueChars: 3));
        await Assert.That(cappedState).IsEmpty();
        await Assert.That(cappedUnavailable[0].Reason).Contains("too large");
    }

    [Test]
    public async Task Capture_DuplicateHandprintReplacesAndFromCapturedTotalCap()
    {
        var first = new FakeFingerprint("FAKE", [new FingerprintStateEntry(0, [1])]);
        var second = new FakeFingerprint("FAKE", [new FingerprintStateEntry(0, [22])]);
        var (state, _) = FingerprintStateText.Capture([first, second], Policy());
        await Assert.That(state["FAKE"]).IsEqualTo("v1:0=22");

        var captured = new[]
        {
            new Processor.FungeFingerprintState(
                FingerprintHandprint.Compute("HRTI"),
                [new FingerprintStateEntry(0, [42])]),
            new Processor.FungeFingerprintState(
                FingerprintHandprint.Compute("REFC"),
                [new FingerprintStateEntry(0, [43])]),
        };
        var (cappedState, cappedUnavailable) =
            FingerprintStateText.FromCapturedEntries(
                captured, Policy(maxStateTotalChars: 7));
        await Assert.That(cappedState.Count).IsEqualTo(1);
        await Assert.That(cappedUnavailable[0].Reason).Contains("in total");
    }

    // A fingerprint whose only instruction exhausts the timeout
    // budget from inside the handler and then emits output.
    sealed class CancellingFingerprint(CancellationTokenSource timeout)
        : IFingerprint
    {
        public int Handprint => FingerprintHandprint.Compute("CNCL");
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition>
            Instructions { get; } =
            new Dictionary<char, FingerprintInstructionDefinition>
            {
                ['A'] = new(async ctx =>
                {
                    await timeout.CancelAsync();
                    if (ctx is IFungeOutputContext output)
                        await output.WriteCharAsync('x');
                }),
            };
    }

    [Test]
    public async Task Run_TimeoutWithOutput_ReportsTimeout()
    {
        // The budget is exhausted inside the handler, before its
        // output event is acted on, so the timeout outcome does not
        // race a short timer against an output-producing loop (and
        // its output limit).
        using var timeout = new CancellationTokenSource();
        var result = await FungeMcpTools.RunCore(
            "\"LCNC\"4($$1.A@", string.Empty,
            [new CancellingFingerprint(timeout)],
            timeoutMs: 1234, maxOutputBytes: 1024, maxSteps: 1000,
            cancellationToken: CancellationToken.None,
            timeoutToken: timeout.Token);
        await Assert.That(result.Status).IsEqualTo("timeout");
        // Output produced before the budget ran out is reported.
        await Assert.That(result.OutputText).StartsWith("1 ");
    }

    [Test]
    public async Task ResolveStateToken_CancelledDuringDecode_ReportsTimeout()
    {
        // The budget expires while a maximum-length token is still
        // decoding (base58 conversion of that length runs far past
        // the delay), so the decoder's cancellation check reports
        // the timeout. The pre-cancelled tests cover the
        // exhausted-before-decode path; this covers expiry
        // mid-decode, which production timers produce.
        using var timeout = new CancellationTokenSource(
            TimeSpan.FromMilliseconds(100));
        var resolved = FungeStepEngine.ResolveStateToken(
            new string('z', FungeStateTokenCodec.MaxTokenLength),
            source: null, input: "",
            suppliedFingerprintNames: null, inputClosed: null,
            Policy(), validateSource: null,
            timeout.Token, CancellationToken.None, timeoutMs: 1234);
        await Assert.That(resolved.TimedOut).IsTrue();
    }

    [Test]
    public async Task ResolveStateToken_DecodeOverBudget_ReportsTimeout()
    {
        // A zero budget: even a fast invalid-token decode overran
        // it, so the elapsed-time check reports timeout without
        // depending on timer resolution.
        var resolved = FungeStepEngine.ResolveStateToken(
            "not-a-token", source: null, input: "",
            suppliedFingerprintNames: null, inputClosed: null,
            Policy(), validateSource: null,
            CancellationToken.None, CancellationToken.None, timeoutMs: 0);
        await Assert.That(resolved.TimedOut).IsTrue();
    }
}
