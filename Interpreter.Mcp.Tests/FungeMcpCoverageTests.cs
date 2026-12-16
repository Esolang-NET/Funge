namespace Esolang.Funge.Interpreter.Mcp.Tests;

public class FungeMcpCoverageTests
{
    [Test]
    public async Task RunAsync_NullSource_IsInvalidRequest()
    {
        var result = await FungeMcpTools.RunAsync(null!);

        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error).Contains("source is required");
    }

    [Test]
    public async Task RunAsync_SourceTooLong_IsInvalidRequest()
    {
        var result = await FungeMcpTools.RunAsync(new string('@', FungeMcpTools.MaxSourceLength + 1));

        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error).Contains("source must be at most");
    }

    [Test]
    public async Task RunAsync_InputTooLong_IsInvalidRequest()
    {
        var result = await FungeMcpTools.RunAsync("@", input: new string('x', FungeMcpTools.MaxInputLength + 1));

        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error).Contains("input must be at most");
    }

    [Test]
    public async Task RunAsync_AllAllowedFingerprints_Completes()
    {
        // Naming every allowed fingerprint instantiates each entry of the
        // allow-list factory.
        string[] fingerprints =
        [
            "NULL", "3DSP", "ARRY", "BASE", "BOOL", "CPLI", "DATE", "FING",
            "FIXP", "FPDP", "FPRT", "FPSP", "FRTH", "HRTI", "ICAL", "IMTH",
            "INDV", "JSTR", "LONG", "MODE", "MODU", "ORTH", "RAND", "REFC",
            "ROMA", "SETS", "STCK", "STRN", "SUBR", "TERM", "TIME", "TOYS",
        ];
        var result = await FungeMcpTools.RunAsync("@", fingerprints: fingerprints);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.ExitCode).IsEqualTo(0);
    }

    [Test]
    public async Task RunAsync_BaseInputLine_Completes()
    {
        // BASE I reads a whole input line through the input-line event.
        var result = await FungeMcpTools.RunAsync(
            "\"ESAB\"4(2I.@",
            input: "101\n",
            fingerprints: ["BASE"]);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo("5 ");
    }

    [Test]
    public async Task RunAsync_BaseInputLineAtEof_Reflects()
    {
        var result = await FungeMcpTools.RunAsync(
            "\"ESAB\"4(2#@I",
            fingerprints: ["BASE"]);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task RunAsync_StringOutputOverLimit_HitsOutputLimit()
    {
        // BASE B writes the string "101"; only two bytes fit.
        var result = await FungeMcpTools.RunAsync(
            "\"ESAB\"4(5B@",
            fingerprints: ["BASE"],
            maxOutputBytes: 2);

        await Assert.That(result.Status).IsEqualTo("output_limit");
        await Assert.That(result.OutputText).IsEqualTo("10");
        await Assert.That(result.Truncated).IsTrue();
    }

    [Test]
    public async Task RunAsync_IntOutputOverLimit_HitsOutputLimit()
    {
        // '.' writes the integer 123 as one event; only two bytes fit.
        var result = await FungeMcpTools.RunAsync("99*67*+.@", maxOutputBytes: 2);

        await Assert.That(result.Status).IsEqualTo("output_limit");
        await Assert.That(result.OutputText).IsEqualTo("12");
        await Assert.That(result.Truncated).IsTrue();
    }

    [Test]
    public async Task RunAsync_PreCancelledHostToken_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            async () => await FungeMcpTools.RunAsync("@", cancellationToken: cancellation.Token));
    }

    [Test]
    public async Task RunAsync_HostCancellationDuringRun_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        var runTask = FungeMcpTools.RunAsync(">", timeoutMs: 30_000, cancellationToken: cancellation.Token);
        await Task.Delay(100);
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await runTask);
    }

    [Test]
    public async Task RunCore_PreCancelledTimeoutToken_ReportsTimeout()
    {
        // Pre-cancelling the timeout token exercises the timeout catch
        // deterministically instead of racing a short real timeout.
        using var timeout = new CancellationTokenSource();
        await timeout.CancelAsync();

        var result = await FungeMcpTools.RunCore(
            "@",
            string.Empty,
            [],
            timeoutMs: 1234,
            maxOutputBytes: 1024,
            maxSteps: 1000,
            cancellationToken: CancellationToken.None,
            timeoutToken: timeout.Token);

        await Assert.That(result.Status).IsEqualTo("timeout");
        await Assert.That(result.ExitCode).IsNull();
        await Assert.That(result.Error).Contains("1234");
    }

    sealed class DisposableFingerprint : IFingerprint, IDisposable
    {
        public bool Disposed { get; private set; }
        public int Handprint => 0;
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions =>
            new Dictionary<char, FingerprintInstructionDefinition>();
        public void Dispose() => Disposed = true;
    }

    [Test]
    public async Task DisposeFingerprints_DisposesDisposableFingerprints()
    {
        var fingerprint = new DisposableFingerprint();
        FungeMcpTools.DisposeFingerprints([fingerprint]);
        await Assert.That(fingerprint.Disposed).IsTrue();

        // RunCore also disposes the fingerprints it was given.
        var runFingerprint = new DisposableFingerprint();
        var result = await FungeMcpTools.RunCore(
            "@", string.Empty, [runFingerprint],
            timeoutMs: 5000, maxOutputBytes: 1024, maxSteps: 1000,
            cancellationToken: CancellationToken.None,
            timeoutToken: CancellationToken.None);
        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(runFingerprint.Disposed).IsTrue();
    }

}
