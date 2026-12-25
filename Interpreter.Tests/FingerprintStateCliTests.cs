using Esolang.Funge.Fingerprints.Hrti;
using System.Text.Json;

namespace Esolang.Funge.Interpreter.Tests;

public class FingerprintStateCliTests
{
    static CliExecution Step(
        string source = "@",
        long? steps = 1,
        string? fingerprintStatePath = null,
        string? dumpFingerprintStatePath = null,
        IFingerprint[]? fingerprints = null,
        string[]? fingerprintNames = null,
        bool json = false)
        => new(StepMode: true, Path: null, source, State: null, steps, AdvanceSteps: null,
            MaxSteps: null, Input: null, InputClosed: false, json, TimeoutMs: null,
            MaxOutputBytes: null, fingerprintStatePath, dumpFingerprintStatePath,
            fingerprints, fingerprintNames, Processor.FungeStateTokenGates.None);

    static async Task<(int ExitCode, string Stdout, string Stderr)> Execute(
        CliExecution execution, string stdin = "")
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exitCode = await FungeInterpreterExtensions.ExecuteAsync(
            execution, new StringReader(stdin), stdout, stderr);
        return (exitCode, stdout.ToString(), stderr.ToString());
    }

    static async Task<string> TempFile(string content)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, content);
        return path;
    }

    sealed class TextFingerprint : IFingerprint, IFingerprintStateText
    {
        public string? Restored { get; private set; }
        public int Handprint => FingerprintHandprint.Compute("FAKE");
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions =>
            new Dictionary<char, FingerprintInstructionDefinition>();
        public bool TryCaptureState(out IReadOnlyList<FingerprintStateEntry> entries)
        {
            entries = [new FingerprintStateEntry(0, [42])];
            return true;
        }
        public void RestoreState(IReadOnlyList<FingerprintStateEntry> entries)
            => Restored = $"entries:{entries.Count}";
        public bool TryCaptureStateText(out string? text)
        {
            text = Restored is null ? "custom:42" : $"custom:{Restored}";
            return true;
        }
        public void RestoreStateText(string text)
        {
            if (!text.StartsWith("custom:", StringComparison.Ordinal))
                throw new ArgumentException("expected custom: prefix");
            Restored = text["custom:".Length..];
        }
    }

    sealed class DecliningFingerprint : IFingerprint, IFingerprintStateCapture
    {
        public int Handprint => FingerprintHandprint.Compute("FILE");
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions =>
            new Dictionary<char, FingerprintInstructionDefinition>();
        public bool TryCaptureState(out IReadOnlyList<FingerprintStateEntry> entries)
        {
            entries = [];
            return false;
        }
        public void RestoreState(IReadOnlyList<FingerprintStateEntry> entries)
        {
        }
    }

    [Test]
    public async Task DumpAndLoad_HrtiStateRoundTrips()
    {
        var dumpPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        try
        {
            // Load HRTI, mark (M), pause before @.
            var (markedExitCode, markedStdout, markedStderr) = await Execute(Step(
                source: "\"ITRH\"4(M@",
                steps: 9,
                dumpFingerprintStatePath: dumpPath,
                fingerprints: [new HighResTimerFingerprint()],
                fingerprintNames: ["HRTI"]));
            await Assert.That(markedExitCode).IsEqualTo(0);
            await Assert.That(markedStderr).Contains("fingerprint state: HRTI");
            var dumped = await File.ReadAllTextAsync(dumpPath);
            using (var document = JsonDocument.Parse(dumped))
            {
                await Assert.That(document.RootElement.GetProperty("HRTI").GetString())
                    .StartsWith("v1:0=");
            }

            // Inject a fixed mark age and read it back with T.
            var statePath = await TempFile("{\"HRTI\":\"v1:0=123456\"}");
            try
            {
                var (readExitCode, readStdout, readStderr) = await Execute(Step(
                    source: "\"ITRH\"4(T.@",
                    steps: 100,
                    fingerprintStatePath: statePath,
                    fingerprints: [new HighResTimerFingerprint()],
                    fingerprintNames: ["HRTI"]));
                await Assert.That(readExitCode).IsEqualTo(0);
                var elapsed = long.Parse(readStdout.Trim());
                await Assert.That(elapsed).IsGreaterThanOrEqualTo(123456);
            }
            finally
            {
                File.Delete(statePath);
            }
        }
        finally
        {
            if (File.Exists(dumpPath))
                File.Delete(dumpPath);
        }
    }

    [Test]
    public async Task FingerprintState_FromStdin()
    {
        var (exitCode, stdout, _) = await Execute(
            Step(
                source: "\"ITRH\"4(T.@",
                steps: 100,
                fingerprintStatePath: "-",
                fingerprints: [new HighResTimerFingerprint()],
                fingerprintNames: ["HRTI"]),
            stdin: "{\"HRTI\":\"v1:0=999\"}");

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(long.Parse(stdout.Trim())).IsGreaterThanOrEqualTo(999);
    }

    [Test]
    public async Task TextFingerprint_CustomStringForm()
    {
        var fake = new TextFingerprint();
        var statePath = await TempFile("{\"FAKE\":\"custom:hello\"}");
        try
        {
            var (exitCode, stdout, _) = await Execute(Step(
                fingerprintStatePath: statePath,
                dumpFingerprintStatePath: "-",
                fingerprints: [fake],
                fingerprintNames: ["FAKE"]));
            await Assert.That(exitCode).IsEqualTo(0);
            await Assert.That(fake.Restored).IsEqualTo("hello");
            await Assert.That(stdout).Contains("{\"FAKE\":\"custom:hello\"}");
        }
        finally
        {
            File.Delete(statePath);
        }
    }

    [Test]
    public async Task DecliningFingerprint_ReportedUnavailableNotEmpty()
    {
        var (exitCode, stdout, stderr) = await Execute(Step(
            dumpFingerprintStatePath: "-",
            fingerprints: [new DecliningFingerprint()],
            fingerprintNames: ["FILE"]));

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout.Trim()).IsEqualTo("{}");
        await Assert.That(stderr).Contains("fingerprint state unavailable: FILE:");
        await Assert.That(stderr).Contains("declined to capture");
    }

    [Test]
    public async Task DumpToMissingDirectory_Exit1()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}", "state.json");
        var (exitCode, _, stderr) = await Execute(Step(dumpFingerprintStatePath: path));

        await Assert.That(exitCode).IsEqualTo(1);
        await Assert.That(stderr).Contains("cannot write fingerprint state file");
    }

    [Test]
    public async Task InvalidFingerprintStateFiles_Exit1()
    {
        var cases = new[]
        {
            "not json",
            "[1,2]",
            "{\"HRTI\":123}",
            "{\"HRTI\":\"v1:0=1\",\"HRTI\":\"v1:0=2\"}",
        };
        foreach (var content in cases)
        {
            var path = await TempFile(content);
            try
            {
                var (exitCode, _, stderr) = await Execute(Step(fingerprintStatePath: path));
                await Assert.That(exitCode).IsEqualTo(1);
                await Assert.That(stderr).Contains("error: ");
            }
            finally
            {
                File.Delete(path);
            }
        }

        var (missingExitCode, missingStdout, missingStderr) = await Execute(Step(
            fingerprintStatePath: Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json")));
        await Assert.That(missingExitCode).IsEqualTo(1);
        await Assert.That(missingStderr).Contains("cannot read fingerprint state file");
    }

    [Test]
    public async Task InvalidFingerprintStateValues_Exit1()
    {
        // Not enabled, malformed generic encoding, and a value the
        // fingerprint's own validation rejects.
        var cases = new[]
        {
            "{\"REFC\":\"v1:0=1\"}",
            "{\"HRTI\":\"bogus\"}",
            "{\"HRTI\":\"v1:0=-5\"}",
            "{\"BOOL\":\"v1:0=1\"}",
        };
        foreach (var content in cases)
        {
            var path = await TempFile(content);
            try
            {
                var (exitCode, _, stderr) = await Execute(Step(
                    fingerprintStatePath: path,
                    fingerprints: [new HighResTimerFingerprint()],
                    fingerprintNames: ["HRTI"]));
                await Assert.That(exitCode).IsEqualTo(1);
                await Assert.That(stderr).Contains("error: fingerprintState");
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    [Test]
    public async Task DecliningFingerprint_RootRunReportsUnavailableWithoutDump()
    {
        var execution = new CliExecution(
            StepMode: false, Path: null, Source: "@", State: null, Steps: null,
            AdvanceSteps: null, MaxSteps: null, Input: "", InputClosed: false,
            Json: false, TimeoutMs: null, MaxOutputBytes: null,
            FingerprintStatePath: null, DumpFingerprintStatePath: null,
            Fingerprints: [new DecliningFingerprint()], FingerprintNames: ["FILE"],
            Gates: Processor.FungeStateTokenGates.None);
        var (exitCode, _, stderr) = await Execute(execution);

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stderr).Contains("fingerprint state unavailable: FILE:");
    }
}
