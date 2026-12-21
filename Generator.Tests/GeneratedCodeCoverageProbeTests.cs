#if NET11_0_OR_GREATER
using System.IO.Pipelines;
using System.Text;
using Esolang.Funge.Generator.CoverageProbe;
using Microsoft.Extensions.Logging;

namespace Esolang.Funge.Generator.Tests;

// Executes the methods generated into Generator.CoverageProbe so the
// emitted runtime runs under the coverage collector. The CI coverage
// gate measures the generated file of the probe assembly separately
// from product code; these tests are what drives it.
public sealed class GeneratedCodeCoverageProbeTests
{
    const int Timeout = 1000 * 30;

    sealed class ListLogger(bool enabled = true) : ILogger<object>
    {
        public List<string> Logs { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => enabled;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Logs.Add(formatter(state, exception));
    }

    static async Task<string> ReadPipeAsync(Pipe pipe, CancellationToken cancellationToken)
    {
        await pipe.Writer.CompleteAsync();
        using var reader = new StreamReader(pipe.Reader.AsStream());
        var text = await reader.ReadToEndAsync(cancellationToken);
        await pipe.Reader.CompleteAsync();
        return text;
    }

    [Test]
    [Timeout(Timeout)]
    public async Task Probe_SyncShapes(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        await Assert.That(FungeProbe.RunString()).IsEqualTo("Hello, World!\n");
        await Assert.That(FungeProbe.RunNullableString()).IsEqualTo("Hello, World!\n");

        var writer = new StringWriter();
        FungeProbe.RunVoid(writer);
        await Assert.That(writer.ToString()).IsEqualTo("Hello, World!\n");

        FungeProbe.RunVoidNoOutput();
        await Assert.That(FungeProbe.RunInt()).IsEqualTo(7);

        var intWriter = new StringWriter();
        await Assert.That(FungeProbe.RunIntTextWriter(intWriter)).IsEqualTo(0);
        await Assert.That(intWriter.ToString()).IsEqualTo("Hello, World!\n");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task Probe_PipeWriterShapes(CancellationToken cancellationToken)
    {
        var voidPipe = new Pipe();
        FungeProbe.RunVoidPipeWriter(voidPipe.Writer);
        await Assert.That(await ReadPipeAsync(voidPipe, cancellationToken)).IsEqualTo("Hello, World!\n");

        var intPipe = new Pipe();
        await Assert.That(FungeProbe.RunIntPipeWriter(intPipe.Writer)).IsEqualTo(0);
        await Assert.That(await ReadPipeAsync(intPipe, cancellationToken)).IsEqualTo("Hello, World!\n");

        var taskPipe = new Pipe();
        await FungeProbe.RunTaskPipeWriter(taskPipe.Writer);
        await Assert.That(await ReadPipeAsync(taskPipe, cancellationToken)).IsEqualTo("Hello, World!\n");

        var taskIntPipe = new Pipe();
        await Assert.That(await FungeProbe.RunTaskIntPipeWriter(taskIntPipe.Writer)).IsEqualTo(0);
        await Assert.That(await ReadPipeAsync(taskIntPipe, cancellationToken)).IsEqualTo("Hello, World!\n");

        var valueTaskPipe = new Pipe();
        await FungeProbe.RunValueTaskPipeWriter(valueTaskPipe.Writer);
        await Assert.That(await ReadPipeAsync(valueTaskPipe, cancellationToken)).IsEqualTo("Hello, World!\n");

        var valueTaskIntPipe = new Pipe();
        await Assert.That(await FungeProbe.RunValueTaskIntPipeWriter(valueTaskIntPipe.Writer)).IsEqualTo(0);
        await Assert.That(await ReadPipeAsync(valueTaskIntPipe, cancellationToken)).IsEqualTo("Hello, World!\n");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task Probe_AsyncShapes(CancellationToken cancellationToken)
    {
        var taskWriter = new StringWriter();
        await FungeProbe.RunTask(taskWriter);
        await Assert.That(taskWriter.ToString()).IsEqualTo("Hello, World!\n");

        await Assert.That(await FungeProbe.RunTaskInt()).IsEqualTo(7);
        await Assert.That(await FungeProbe.RunTaskString(cancellationToken)).IsEqualTo("Hello, World!\n");
        await Assert.That(await FungeProbe.RunTaskNullableString()).IsEqualTo("Hello, World!\n");

        var valueTaskWriter = new StringWriter();
        await FungeProbe.RunValueTask(valueTaskWriter);
        await Assert.That(valueTaskWriter.ToString()).IsEqualTo("Hello, World!\n");

        await Assert.That(await FungeProbe.RunValueTaskInt()).IsEqualTo(7);
        await Assert.That(await FungeProbe.RunValueTaskString()).IsEqualTo("Hello, World!\n");
        await Assert.That(await FungeProbe.RunValueTaskNullableString()).IsEqualTo("Hello, World!\n");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task Probe_EnumerableShapes(CancellationToken cancellationToken)
    {
        await Assert.That(Encoding.UTF8.GetString([.. FungeProbe.RunEnumerable()]))
            .IsEqualTo("Hello, World!\n");
        await Assert.That(Encoding.UTF8.GetString([.. FungeProbe.RunEnumerableWithToken(cancellationToken)]))
            .IsEqualTo("Hello, World!\n");

        var bytes = new List<byte>();
        await foreach (var b in FungeProbe.RunAsyncEnumerable(cancellationToken))
            bytes.Add(b);
        await Assert.That(Encoding.UTF8.GetString([.. bytes])).IsEqualTo("Hello, World!\n");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task Probe_InputShapes(CancellationToken cancellationToken)
    {
        await Assert.That(FungeProbe.RunEchoString("A")).IsEqualTo("A");
        await Assert.That(FungeProbe.RunEchoString(null!)).IsEqualTo("");
        await Assert.That(FungeProbe.RunReadInt("42\n")).IsEqualTo("42 ");
        await Assert.That(FungeProbe.RunReadInt("abc\n")).IsEqualTo("0 ");
        await Assert.That(FungeProbe.RunEchoTextReader(new StringReader("B"))).IsEqualTo("B");

        var inputPipe = new Pipe();
        await inputPipe.Writer.WriteAsync(Encoding.UTF8.GetBytes("C"), cancellationToken);
        await inputPipe.Writer.CompleteAsync();
        await Assert.That(FungeProbe.RunEchoPipeReader(inputPipe.Reader)).IsEqualTo("C");

        var writer = new StringWriter();
        FungeProbe.RunEchoTextReaderTextWriter(new StringReader("D"), writer);
        await Assert.That(writer.ToString()).IsEqualTo("D");

        var taskPipe = new Pipe();
        await taskPipe.Writer.WriteAsync(Encoding.UTF8.GetBytes("E"), cancellationToken);
        await taskPipe.Writer.CompleteAsync();
        await Assert.That(await FungeProbe.RunEchoPipeReaderTask(taskPipe.Reader, cancellationToken)).IsEqualTo("E");

        await Assert.That(Encoding.UTF8.GetString([.. FungeProbe.RunEchoEnumerable("F")])).IsEqualTo("F");

        var bytes = new List<byte>();
        await foreach (var b in FungeProbe.RunEchoAsyncEnumerable("G", cancellationToken))
            bytes.Add(b);
        await Assert.That(Encoding.UTF8.GetString([.. bytes])).IsEqualTo("G");

        await Assert.That(FungeProbe.RunEchoEof("")).IsEqualTo("");
        await Assert.That(FungeProbe.RunReadIntEof("")).IsEqualTo("");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task Probe_MissingIoInterfacesThrow(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        await Assert.That(() => FungeProbe.RunInputWithoutInterface())
            .Throws<InvalidOperationException>();
        await Assert.That(() => FungeProbe.RunIntInputWithoutInterface())
            .Throws<InvalidOperationException>();
        await Assert.That(() => FungeProbe.RunOutputWithoutInterface())
            .Throws<InvalidOperationException>();
        await Assert.That(() => FungeProbe.RunCharOutputWithoutInterface())
            .Throws<InvalidOperationException>();
    }

    [Test]
    [Timeout(Timeout)]
    public async Task Probe_LoggerAndTokenShapes(CancellationToken cancellationToken)
    {
        var logger = new ListLogger();
        await Assert.That(FungeProbe.RunWithLogger(logger)).IsEqualTo("Hello, World!\n");
        await Assert.That(logger.Logs).IsNotEmpty();

        var disabled = new ListLogger(enabled: false);
        await Assert.That(FungeProbe.RunWithLogger(disabled)).IsEqualTo("Hello, World!\n");
        await Assert.That(disabled.Logs).IsEmpty();

        await Assert.That(FungeProbe.RunWithLogger(null!)).IsEqualTo("Hello, World!\n");
        await Assert.That(FungeProbe.RunWithGenericLogger(new ListLogger())).IsEqualTo("Hello, World!\n");
        await Assert.That(FungeProbe.RunWithNullableLogger(null)).IsEqualTo("Hello, World!\n");
        await Assert.That(FungeProbe.RunWithNullableLogger(new ListLogger())).IsEqualTo("Hello, World!\n");

        await Assert.That(FungeProbe.RunWithToken(cancellationToken)).IsEqualTo(0);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.That(() => FungeProbe.RunWithToken(cancelled.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    [Timeout(Timeout)]
    public async Task Probe_SysInfo(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        await Assert.That(FungeProbe.RunSysInfoAll(["a"], ["K=V"])).IsEqualTo("H");
        await Assert.That(FungeProbe.RunSysInfoPick(["a"], ["K=V"])).IsEqualTo("15 72 0 ");
        await Assert.That(FungeProbe.RunSysInfoNoArgs()).IsEqualTo("15 ");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task Probe_CorePrograms(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        await Assert.That(FungeProbe.RunDigits()).IsEqualTo("");
        await Assert.That(FungeProbe.RunArithmetic()).IsEqualTo("72 8 4 32 4 0 0 1 ");
        await Assert.That(FungeProbe.RunDivideByZero()).IsEqualTo("0 0 ");
        await Assert.That(FungeProbe.RunStackOps()).IsEqualTo("1 0 1 2 3 ");
        await Assert.That(FungeProbe.RunStringModeSpaces()).IsEqualTo("b a");
        await Assert.That(FungeProbe.RunNop()).IsEqualTo("");
        await Assert.That(FungeProbe.RunUnknownCell()).IsEqualTo("");
        await Assert.That(FungeProbe.RunControlCell()).IsEqualTo("");
        await Assert.That(FungeProbe.RunUnloadedLetter()).IsEqualTo("");
        await Assert.That(FungeProbe.RunHorizontalIf()).IsEqualTo("");
        await Assert.That(FungeProbe.RunVerticalIfDown()).IsEqualTo("");
        await Assert.That(FungeProbe.RunVerticalIfUp()).IsEqualTo("");
        await Assert.That(FungeProbe.RunCompareTurnDown()).IsEqualTo("");
        await Assert.That(FungeProbe.RunCompareTurnUp()).IsEqualTo("");
        await Assert.That(FungeProbe.RunCompareStraight()).IsEqualTo("");
        await Assert.That(FungeProbe.RunTurnLeftRight()).IsEqualTo("");
        await Assert.That(FungeProbe.RunCardinalDirections()).IsEqualTo("");
        await Assert.That(FungeProbe.RunGoWestWrap()).IsEqualTo("");
        await Assert.That(FungeProbe.RunReflect()).IsEqualTo("");
        await Assert.That(FungeProbe.RunAbsoluteDeltaEast()).IsEqualTo("");
        await Assert.That(FungeProbe.RunAbsoluteDeltaSouth()).IsEqualTo("");
        await Assert.That(FungeProbe.RunTrampoline()).IsEqualTo("2 ");
        await Assert.That(FungeProbe.RunJumpForward()).IsEqualTo("0 ");
        await Assert.That(FungeProbe.RunJumpBackward()).IsEqualTo("");
        await Assert.That(FungeProbe.RunJumpZero()).IsEqualTo("");
        await Assert.That(FungeProbe.RunComment()).IsEqualTo("1 ");
        await Assert.That(FungeProbe.RunFetchStoreGetPut()).IsEqualTo("AHA64 ");
        await Assert.That(FungeProbe.RunPutSpace()).IsEqualTo("");
        await Assert.That(FungeProbe.RunStoreSpace()).IsEqualTo("");
        await Assert.That(FungeProbe.RunGetOutside()).IsEqualTo("32 ");
        await Assert.That(FungeProbe.RunStorageOffset()).IsEqualTo("A");
        await Assert.That(FungeProbe.RunTabCell()).IsEqualTo("");
        await Assert.That(FungeProbe.RunVerticalTabCell()).IsEqualTo("");
        await Assert.That(FungeProbe.RunFormFeedCell()).IsEqualTo("");
        await Assert.That(FungeProbe.RunStringModeTab()).IsEqualTo("b a");
        await Assert.That(FungeProbe.RunGoLow()).IsEqualTo("");
        await Assert.That(FungeProbe.RunGoHighWrap()).IsEqualTo("");
        await Assert.That(FungeProbe.RunHighLowIfLow()).IsEqualTo("");
        await Assert.That(FungeProbe.RunHighLowIfHigh()).IsEqualTo("");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task Probe_IterateStackStackAndSplit(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        await Assert.That(FungeProbe.RunIterate()).IsEqualTo("1 1 1 ");
        await Assert.That(FungeProbe.RunIterateZero()).IsEqualTo("0 ");
        await Assert.That(FungeProbe.RunIterateSkipsComment()).IsEqualTo("1 ");
        await Assert.That(FungeProbe.RunIterateStop()).IsEqualTo("");
        await Assert.That(FungeProbe.RunIterateQuit()).IsEqualTo(0);
        await Assert.That(FungeProbe.RunBeginBlock()).IsEqualTo("2 1 ");
        await Assert.That(FungeProbe.RunBeginBlockNegative()).IsEqualTo("");
        await Assert.That(FungeProbe.RunEndBlockTransfer()).IsEqualTo("2 0 ");
        await Assert.That(FungeProbe.RunEndBlockNegative()).IsEqualTo("");
        await Assert.That(FungeProbe.RunEndBlockWithoutStack()).IsEqualTo("");
        await Assert.That(FungeProbe.RunStackTransferDown()).IsEqualTo("0 2 ");
        await Assert.That(FungeProbe.RunStackTransferUp()).IsEqualTo("1 0 ");
        await Assert.That(FungeProbe.RunStackTransferZero()).IsEqualTo("");
        await Assert.That(FungeProbe.RunStackTransferWithoutStack()).IsEqualTo("");
        await Assert.That(FungeProbe.RunSplit()).IsEqualTo("");
        await Assert.That(FungeProbe.RunSplitQuit()).IsEqualTo(7);
        await Assert.That(FungeProbe.RunDeepStackGrowth()).IsEqualTo("zyxw");
        await Assert.That(FungeProbe.RunSplitDeepStack()).IsEqualTo("");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task Probe_FingerprintPrograms(CancellationToken cancellationToken)
    {
        await Assert.That(FungeProbe.RunFingerprintCore()).IsEqualTo("42 ");
        await Assert.That(FungeProbe.RunFingerprintIo("xrest\n42\nabc\n"))
            .IsEqualTo("XY" + Environment.NewLine + "Z42");
        FungeProbe.RunFingerprintInputOnly("xrest\n42\nabc\n");
        await Assert.That(FungeProbe.RunFingerprintOutputOnly())
            .IsEqualTo("XY" + Environment.NewLine + "Z42");
        FungeProbe.RunFingerprintNeither();
        await Assert.That(FungeProbe.RunFingerprintUnload()).IsEqualTo("");
        await Assert.That(FungeProbe.RunFingerprintLoadTwice()).IsEqualTo("42 ");
        await Assert.That(FungeProbe.RunFingerprintLoadMissing()).IsEqualTo("");
        await Assert.That(FungeProbe.RunFingerprintUnloadMissing()).IsEqualTo("");
        await Assert.That(FungeProbe.RunFingerprintSemantics()).IsEqualTo("99 ");
        await Assert.That(FungeProbe.RunFingerprintPosition()).IsEqualTo("");
        await Assert.That(FungeProbe.RunFingerprintRandom()).EndsWith(" ");
        await Assert.That(FungeProbe.RunFingerprintStackSpace()).IsEqualTo("65 ");
        await Assert.That(FungeProbe.RunFingerprintModesToggle()).IsEqualTo("H");
        await Assert.That(FungeProbe.RunFingerprintReflect()).IsEqualTo("");
        await Assert.That(() => FungeProbe.RunFingerprintThrows())
            .Throws<InvalidOperationException>();

        var bytes = new List<byte>();
        await foreach (var b in FungeProbe.RunFingerprintDelayAsyncEnumerable(cancellationToken))
            bytes.Add(b);
        await Assert.That(Encoding.UTF8.GetString([.. bytes])).IsEqualTo("H");

        await Assert.That(FungeProbe.RunHoverEast()).IsEqualTo("");
        await Assert.That(FungeProbe.RunHoverDiagonal()).IsEqualTo("");
        await Assert.That(FungeProbe.RunInvertMode()).IsEqualTo("1 2 3 ");
        await Assert.That(FungeProbe.RunQueueMode()).IsEqualTo("1 2 3 ");
        await Assert.That(FungeProbe.RunInvertDeepStack()).IsEqualTo("abcd");
        await Assert.That(FungeProbe.RunQueueDeepStack()).IsEqualTo("abcd");
        await Assert.That(FungeProbe.RunSwitchMode()).IsEqualTo("");
        await Assert.That(FungeProbe.RunRandomDirection()).IsEqualTo("");

        var clonedBefore = LifecycleFingerprint.ClonedCount;
        var terminatedBefore = LifecycleFingerprint.TerminatedCount;
        await Assert.That(FungeProbe.RunFingerprintLifecycle()).IsEqualTo(0);
        await Assert.That(LifecycleFingerprint.ClonedCount).IsGreaterThan(clonedBefore);
        await Assert.That(LifecycleFingerprint.TerminatedCount).IsGreaterThan(terminatedBefore);

        var logger = new ListLogger();
        await Assert.That(FungeProbe.RunFingerprintWithLogger(logger)).IsEqualTo("42 ");
        await Assert.That(logger.Logs).Contains(log => log.Contains("loaded"));
        await Assert.That(logger.Logs).Contains(log => log.Contains("unloaded"));
        await Assert.That(FungeProbe.RunSysInfoWithLogger(logger)).IsEqualTo("15 ");
    }

    [Test]
    [Timeout(Timeout)]
    [NotInParallel("FungeProbeFiles")]
    public async Task Probe_FilePrograms(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        string[] files =
        [
            "funge-probe-input.txt",
            "funge-probe-binary.bin",
            "funge-probe-empty.txt",
            "funge-probe-missing.txt",
            "funge-probe-output.txt",
            "funge-probe-output2.txt",
        ];
        try
        {
            await File.WriteAllTextAsync(files[0], "A\r\nB\fC\tD\vE", cancellationToken);
            await Assert.That(FungeProbe.RunFileInputText()).IsEqualTo("ABCDE");

            await File.WriteAllBytesAsync(files[1], [65, 10, 66], cancellationToken);
            await Assert.That(FungeProbe.RunFileInputBinary()).IsEqualTo("A\nB");

            await File.WriteAllTextAsync(files[2], "", cancellationToken);
            await Assert.That(FungeProbe.RunFileInputEmpty()).IsEqualTo("");

            if (File.Exists(files[3]))
                File.Delete(files[3]);
            await Assert.That(FungeProbe.RunFileInputMissing()).IsEqualTo("");
            await Assert.That(FungeProbe.RunFileInputInvalidName()).IsEqualTo("");

            FungeProbe.RunFileOutputLinear();
            await Assert.That(await File.ReadAllTextAsync(files[4], cancellationToken))
                .IsEqualTo("AB\n\n\f");

            FungeProbe.RunFileOutputBinary();
            await Assert.That(await File.ReadAllTextAsync(files[5], cancellationToken))
                .IsEqualTo("AB \n   \n\f\n   \n   ");

            await Assert.That(FungeProbe.RunFileOutputMissingDirectory()).IsEqualTo("");
            await Assert.That(FungeProbe.RunFileOutputInvalidName()).IsEqualTo("");
        }
        finally
        {
            foreach (var file in files)
            {
                if (File.Exists(file))
                    File.Delete(file);
            }
        }
    }

    [Test]
    [Timeout(Timeout)]
    public async Task Probe_SystemPrograms(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        await Assert.That(FungeProbe.RunSystemExit7()).IsEqualTo(7);
        await Assert.That(FungeProbe.RunSystemMissingCommand()).IsNotEqualTo(0);
        await Assert.That(FungeProbe.RunSystemInvalidCommand()).IsEqualTo("");
    }

    [Test]
    [Timeout(Timeout)]
    public async Task Probe_ContainingTypeShapes(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var logger = new ListLogger();
        await Assert.That(new FungeInstanceProbe(logger).Run()).IsEqualTo("42 ");
        await Assert.That(logger.Logs).IsNotEmpty();
        await Assert.That(new FungeInstanceProbe(null).RunViaPrivate()).IsEqualTo("Hello, World!\n");
        await Assert.That(new FungeInstanceProbe(null).RunViaProtected()).IsEqualTo("");
        await Assert.That(new FungeInstanceProbe(null).RunViaInternal()).IsEqualTo("");
        await Assert.That(FungeGenericProbe<int>.Run()).IsEqualTo("H");
        await Assert.That(FungeOuterProbe.Inner.Run()).IsEqualTo("H");
        await Assert.That(new FungeStructProbe().Run()).IsEqualTo("H");
        await Assert.That(new FungeRecordProbe().Run()).IsEqualTo("H");
        await Assert.That(new FungeRecordStructProbe().Run()).IsEqualTo("H");
        await Assert.That(((IFungeProbe)new FungeInterfaceProbe()).Run()).IsEqualTo("H");
    }
}
#endif
