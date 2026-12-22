using Esolang.Funge.Parser;
using static Esolang.Processor.IOEvent;
using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Processor.Tests;

file sealed class CoverageFingerprint(string name, IReadOnlyDictionary<char, FingerprintInstruction> instructions) : IFingerprint
{
    public int Handprint { get; } = FingerprintHandprint.Compute(name);
    public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions { get; } =
        instructions.ToDictionary(static kv => kv.Key, static kv => new FingerprintInstructionDefinition(kv.Value));
}

public class CoverageTests
{
    static async Task<(string Output, int ExitCode)> RunFull(
        string source,
        FungeProcessorOptions? options = null,
        string? input = null,
        FungeSpace? space = null,
        CancellationToken cancellationToken = default)
    {
        var output = new StringWriter();
        var reader = input is null ? TextReader.Null : new StringReader(input);
        var proc = new FungeProcessor(space ?? FungeParser.Parse(source, cancellationToken), options ?? new());
        var exitCode = 0;
        await foreach (var ev in proc.RunAsyncEnumerable(cancellationToken: cancellationToken))
        {
            switch (ev)
            {
                case OutputCharEvent oce: output.Write(oce.Output); break;
                case OutputIntEvent oie: output.Write(oie.Output); break;
                case OutputStringEvent ose: output.Write(ose.Output); break;
                case OutputLineEvent ole: output.Write(ole.Output + "\n"); break;
                case InputCharEvent ice:
                    var c = reader.Read();
                    if (c != -1) ice.Write((char)c);
                    break;
                case InputIntEvent iie:
                    if (int.TryParse(reader.ReadLine(), out var val)) iie.Write(val);
                    break;
                case InputLineEvent ile:
                    if (reader.ReadLine() is { } line) ile.Write(line);
                    break;
                case InputStringEvent ise:
                    if (reader.ReadLine() is { } str) ise.Write(str);
                    break;
                case EndEvent ee: exitCode = ee.ExitCode; break;
                default: throw new InvalidOperationException($"Unexpected event: {ev.GetType().Name}");
            }
        }
        return (output.ToString(), exitCode);
    }

    static async Task<string> Run(string source, FungeProcessorOptions? options = null, string? input = null, CancellationToken cancellationToken = default)
        => (await RunFull(source, options, input, cancellationToken: cancellationToken)).Output;

    static string EncodeZeroGnirts(string value)
        => $"0\"{new string([.. value.Reverse()])}\"";

    static IFingerprint Pest(FingerprintInstruction a)
        => new CoverageFingerprint("PEST", new Dictionary<char, FingerprintInstruction> { ['A'] = a });

    // ── Core instructions ─────────────────────────────────────────────────

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task HexDigits_DAndF(CancellationToken cancellationToken)
        => await Assert.That(await Run("df..@", cancellationToken: cancellationToken)).IsEqualTo("15 13 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task GoAway_AllSixDirections(CancellationToken cancellationToken)
    {
        // Find one seed per NextUInt32(6) outcome using the same random
        // source the processor uses, then reseed through a fingerprint
        // instruction so each '?' draw is deterministic. '@' neighbours on
        // all six sides of '?' terminate every direction.
        var seeds = new Dictionary<uint, uint>();
        var probe = new FungeRandomSource();
        for (uint seed = 0; seeds.Count < 6; seed++)
        {
            probe.Reseed(seed);
            seeds.TryAdd(probe.NextUInt32(6), seed);
        }

        foreach (var seed in seeds.Values)
        {
            var space = FungeParser.Parse("\"TSEP\"4($$A#@?@", cancellationToken);
            space[new FungeVector(13, 1, 0)] = '@';
            space[new FungeVector(13, -1, 0)] = '@';
            space[new FungeVector(13, 0, 1)] = '@';
            space[new FungeVector(13, 0, -1)] = '@';
            var fp = Pest(ctx =>
            {
                ((IFungeRandomContext)ctx).Reseed(seed);
                return default;
            });
            var (output, exitCode) = await RunFull(
                string.Empty,
                new() { Fingerprints = [fp] },
                space: space,
                cancellationToken: cancellationToken);
            await Assert.That(output).IsEqualTo(string.Empty);
            await Assert.That(exitCode).IsEqualTo(0);
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task TurnLeft_EastToNorth(CancellationToken cancellationToken)
        => await Assert.That(await Run("v@\n>[", cancellationToken: cancellationToken)).IsEqualTo(string.Empty);

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Reflect_ReversesDelta(CancellationToken cancellationToken)
        => await Assert.That(await Run("#@r", cancellationToken: cancellationToken)).IsEqualTo(string.Empty);

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task AbsoluteDelta_EastAndSouth(CancellationToken cancellationToken)
    {
        await Assert.That(await Run("100x@", cancellationToken: cancellationToken)).IsEqualTo(string.Empty);
        await Assert.That(await Run("010x\n   @", cancellationToken: cancellationToken)).IsEqualTo(string.Empty);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Compare_GreaterLessEqual(CancellationToken cancellationToken)
    {
        // a > b: turn right (east -> south) onto '@' below.
        await Assert.That(await Run("21w\n  @", cancellationToken: cancellationToken)).IsEqualTo(string.Empty);
        // a < b: turn left (east -> north) onto '@' above.
        await Assert.That(await Run("v  @\n>12w", cancellationToken: cancellationToken)).IsEqualTo(string.Empty);
        // a == b: keep going east.
        await Assert.That(await Run("11w@", cancellationToken: cancellationToken)).IsEqualTo(string.Empty);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Jump_ForwardAndBackward(CancellationToken cancellationToken)
    {
        // 1j acts like #: jumps over '1', '.' prints empty-stack 0.
        await Assert.That(await Run("1j1.@", cancellationToken: cancellationToken)).IsEqualTo("0 ");
        // 0j jumps over nothing and execution continues normally.
        await Assert.That(await Run("0j1.@", cancellationToken: cancellationToken)).IsEqualTo("1 ");
        // Jump backwards, then advance normally onto 'j' with an empty
        // stack (0j) and fall through to '@'.
        await Assert.That(await Run("01-j@", cancellationToken: cancellationToken)).IsEqualTo(string.Empty);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task FetchAndStoreCharacter(CancellationToken cancellationToken)
    {
        await Assert.That(await Run("'A,@", cancellationToken: cancellationToken)).IsEqualTo("A");
        // Store 'B' over 'X' at x=4, then read it back with g.
        await Assert.That(await Run("\"B\"sX400g,@", cancellationToken: cancellationToken)).IsEqualTo("B");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task InvalidZeroTerminatedString_Reflects(CancellationToken cancellationToken)
    {
        // -1 is not a valid character, so i/o/= reflect west onto '@'.
        await Assert.That(await Run("#@01-i", cancellationToken: cancellationToken)).IsEqualTo(string.Empty);
        await Assert.That(await Run("#@01-o", cancellationToken: cancellationToken)).IsEqualTo(string.Empty);
        await Assert.That(await Run("#@01-=", cancellationToken: cancellationToken)).IsEqualTo(string.Empty);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task UnloadUnknownHandprint_Reflects(CancellationToken cancellationToken)
        => await Assert.That(await Run("#@1)", cancellationToken: cancellationToken)).IsEqualTo(string.Empty);

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Iterate_PositiveCount(CancellationToken cancellationToken)
        // '+' executed three times at k, then once more as the IP passes it.
        => await Assert.That(await Run("23k+.@", cancellationToken: cancellationToken)).IsEqualTo("2 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Iterate_SkipsSpacesAndSemicolonSections(CancellationToken cancellationToken)
    {
        await Assert.That(await Run("2k 1.@", cancellationToken: cancellationToken)).IsEqualTo("1 ");
        await Assert.That(await Run("2k;xx;1.@", cancellationToken: cancellationToken)).IsEqualTo("1 ");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Iterate_OperandIoEventsAreYielded(CancellationToken cancellationToken)
        // '.' executed twice at k, then once more as the IP passes it.
        => await Assert.That(await Run("2k.@", cancellationToken: cancellationToken)).IsEqualTo("0 0 0 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task InputAtEof_Reflects(CancellationToken cancellationToken)
    {
        await Assert.That(await Run("&.@", cancellationToken: cancellationToken)).IsEqualTo(string.Empty);
        await Assert.That(await Run("~.@", cancellationToken: cancellationToken)).IsEqualTo(string.Empty);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Iterate_NegativeCount_ExecutesOperandOnce(CancellationToken cancellationToken)
        => await Assert.That(await Run("01-k1.@", cancellationToken: cancellationToken)).IsEqualTo("1 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task BeginBlock_PositiveAndNegativeCounts(CancellationToken cancellationToken)
    {
        // Move 3 and 2 into the new TOSS (3 on top).
        await Assert.That(await Run("1232{..@", cancellationToken: cancellationToken)).IsEqualTo("3 2 ");
        // Negative count pushes a zero onto the SOSS; u brings it up.
        await Assert.That(await Run("1201-{1u.@", cancellationToken: cancellationToken)).IsEqualTo("0 ");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task EndBlock_PositiveNegativeAndNoSoss(CancellationToken cancellationToken)
    {
        // Keep the top two block items (5, 4).
        await Assert.That(await Run("120{3452}..@", cancellationToken: cancellationToken)).IsEqualTo("5 4 ");
        // Negative count discards one item from the restored stack.
        await Assert.That(await Run("120{3401-}..@", cancellationToken: cancellationToken)).IsEqualTo("1 0 ");
        // No SOSS: reflect west onto '@'.
        await Assert.That(await Run("#@0}", cancellationToken: cancellationToken)).IsEqualTo(string.Empty);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task StackUnderStack_NegativeCountAndNoSoss(CancellationToken cancellationToken)
    {
        // Move 4 down to the SOSS and back up again.
        await Assert.That(await Run("120{3401-u1u.@", cancellationToken: cancellationToken)).IsEqualTo("4 ");
        await Assert.That(await Run("#@1u", cancellationToken: cancellationToken)).IsEqualTo(string.Empty);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task SysInfo_PickBeyondPayload(CancellationToken cancellationToken)
    {
        // With no arguments/environment the y payload is 30 items, so
        // c=31 picks the item that was below c on the stack (42), and a
        // c past the whole stack picks 0.
        var options = new FungeProcessorOptions { CommandLineArguments = [], EnvironmentVariables = [] };
        await Assert.That(await Run("67*ff+1+y.@", options, cancellationToken: cancellationToken)).IsEqualTo("42 ");
        await Assert.That(await Run("99*99++y.@", options, cancellationToken: cancellationToken)).IsEqualTo("0 ");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task SwitchMode_RewritesLoadUnloadAndTurnLeft(CancellationToken cancellationToken)
    {
        var fp = Pest(ctx =>
        {
            ((IFungeModeContext)ctx).SwitchMode = true;
            return default;
        });
        var options = new FungeProcessorOptions { Fingerprints = [fp] };

        // '(' at x=16 becomes ')' and ')' at x=24 becomes '('.
        await Assert.That(await Run(
            "\"TSEP\"4(A\"TSEP\"4(\"TSEP\"4)$$f1+00g,cc+00g,@",
            options,
            cancellationToken: cancellationToken)).IsEqualTo(")(");

        // '[' at x=11 becomes ']' and turns the IP north onto the reader row.
        var space = FungeParser.Parse("\"TSEP\"4($$A[", cancellationToken);
        var reader = "b00g,@";
        space[new FungeVector(11, -1, 0)] = '>';
        for (var i = 0; i < reader.Length; i++)
            space[new FungeVector(12 + i, -1, 0)] = reader[i];
        var (output, _) = await RunFull(string.Empty, options, space: space, cancellationToken: cancellationToken);
        await Assert.That(output).IsEqualTo("]");
    }

    // ── File I/O and system execution ─────────────────────────────────────

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task InputFile_TextModeEscapes(CancellationToken cancellationToken)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.txt");
        try
        {
            // A(0,0,0) B(0,1,0) C(0,0,1) space D(2,0,1) space E(4,0,1):
            // size vector is (4,1,1), printed z y x.
            await File.WriteAllTextAsync(path, "A\r\nB\fC\tD\vE", cancellationToken);
            var output = await Run($"0000{EncodeZeroGnirts(path)}i...@", cancellationToken: cancellationToken);
            await Assert.That(output).IsEqualTo("1 1 4 ");
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task InputFile_BinaryModeStoresControlBytes(CancellationToken cancellationToken)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.bin");
        try
        {
            await File.WriteAllBytesAsync(path, [65, 10, 66], cancellationToken);
            var space = FungeParser.Parse($"0001{EncodeZeroGnirts(path)}i...@", cancellationToken);
            var (output, _) = await RunFull(string.Empty, space: space, cancellationToken: cancellationToken);
            await Assert.That(output).IsEqualTo("0 0 2 ");
            await Assert.That(space[new FungeVector(1, 0, 0)]).IsEqualTo(10);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task InputFile_MissingFileReflects(CancellationToken cancellationToken)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.missing");
        var output = await Run($"0000{EncodeZeroGnirts(path)}#@i@", cancellationToken: cancellationToken);
        await Assert.That(output).IsEqualTo(string.Empty);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task OutputFile_LinearTextMultiLayerTrimsTrailingEmptyRows(CancellationToken cancellationToken)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.txt");
        try
        {
            // Region (0,0,0)..(0,0,1): '0' on the first layer, space on the
            // second. Linear text joins layers with a form feed row and
            // trims the trailing empty row.
            await Run($"0000011{EncodeZeroGnirts(path)}o@", cancellationToken: cancellationToken);
            var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
            await Assert.That(bytes).IsEquivalentTo((byte[])[(byte)'0', (byte)'\n', (byte)'\f']);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task OutputFile_UnwritablePathReflects(CancellationToken cancellationToken)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}", "output.txt");
        var output = await Run($"0000000{EncodeZeroGnirts(path)}#@o@", cancellationToken: cancellationToken);
        await Assert.That(output).IsEqualTo(string.Empty);
        await Assert.That(File.Exists(path)).IsFalse();
    }

    [Test]
    public async Task ExecuteSystemCommand_MissingShellReturnsMinusOne()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}", "no-such-shell");
        await Assert.That(FungeProcessor.ExecuteSystemCommand("exit 0", missing, "-c")).IsEqualTo(-1);

        var (shell, argument) = OperatingSystem.IsWindows() ? ("cmd.exe", "/c") : ("/bin/sh", "-c");
        await Assert.That(FungeProcessor.ExecuteSystemCommand("exit 3", shell, argument)).IsEqualTo(3);
    }

    // ── Fingerprint execution contexts ────────────────────────────────────

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task FingerprintContext_IoReadsWritesAndPeeks(CancellationToken cancellationToken)
    {
        var fp = Pest(async ctx =>
        {
            var peek = ctx.Peek();
            var input = (IFungeInputContext)ctx;
            var output = (IFungeOutputContext)ctx;
            var c = await input.ReadCharAsync();
            var i = await input.ReadIntAsync();
            var line = await input.ReadLineAsync();
            await output.WriteCharAsync(c);
            await output.WriteIntAsync(i);
            await output.WriteLineAsync(line!);
            await output.WriteStringAsync("end");
            ctx.Push(peek);
        });
        var output = await Run(
            "\"TSEP\"4($$5A.@",
            new() { Fingerprints = [fp] },
            input: "A42\nhello\n",
            cancellationToken: cancellationToken);
        await Assert.That(output).IsEqualTo("A42hello\nend5 ");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task FingerprintContext_InputOnly(CancellationToken cancellationToken)
    {
        var fp = Pest(async ctx =>
        {
            var input = (IFungeInputContext)ctx;
            var c = await input.ReadCharAsync();
            var i = await input.ReadIntAsync();
            var line = await input.ReadLineAsync();
            ctx.Push(c == 'A' && i == 42 && line == "hello" && ctx is not IFungeOutputContext ? 1 : 0);
        });
        var (_, exitCode) = await RunFull(
            "\"TSEP\"4($$Aq",
            new() { Fingerprints = [fp], EnableOutput = false },
            input: "A42\nhello\n",
            cancellationToken: cancellationToken);
        await Assert.That(exitCode).IsEqualTo(1);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task FingerprintContext_OutputOnly(CancellationToken cancellationToken)
    {
        var fp = Pest(async ctx =>
        {
            var output = (IFungeOutputContext)ctx;
            await output.WriteCharAsync(ctx is IFungeInputContext ? '?' : 'X');
            await output.WriteIntAsync(7);
            await output.WriteLineAsync("line");
            await output.WriteStringAsync("str");
        });
        var output = await Run(
            "\"TSEP\"4($$A@",
            new() { Fingerprints = [fp], EnableInput = false },
            cancellationToken: cancellationToken);
        await Assert.That(output).IsEqualTo("X7line\nstr");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task FingerprintContext_CoreOnlyWhenIoDisabled(CancellationToken cancellationToken)
    {
        var fp = Pest(ctx =>
        {
            ctx.Push(ctx is IFungeInputContext or IFungeOutputContext ? 0 : 7);
            return default;
        });
        var (_, exitCode) = await RunFull(
            "\"TSEP\"4($$Aq",
            new() { Fingerprints = [fp], EnableInput = false, EnableOutput = false },
            cancellationToken: cancellationToken);
        await Assert.That(exitCode).IsEqualTo(7);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task FingerprintContext_RandomCapability(CancellationToken cancellationToken)
    {
        var fp = Pest(ctx =>
        {
            var random = (IFungeRandomContext)ctx;
            var single = random.NextSingle();
            random.Reseed();
            random.Reseed(123u);
            ctx.Push(single is >= 0f and < 1f && random.NextUInt32(1) == 0 ? 1 : 0);
            return default;
        });
        var (_, exitCode) = await RunFull(
            "\"TSEP\"4($$Aq",
            new() { Fingerprints = [fp] },
            cancellationToken: cancellationToken);
        await Assert.That(exitCode).IsEqualTo(1);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task FingerprintContext_PushSemanticForNewLetter(CancellationToken cancellationToken)
    {
        var fp = Pest(ctx =>
        {
            ((IFungeSemanticsContext)ctx).PushSemantic('B', new FingerprintInstructionDefinition(c =>
            {
                c.Push(9);
                return default;
            }));
            return default;
        });
        var output = await Run(
            "\"TSEP\"4($$AB.@",
            new() { Fingerprints = [fp] },
            cancellationToken: cancellationToken);
        await Assert.That(output).IsEqualTo("9 ");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task FingerprintContext_OperationBudgetLimitThrows(CancellationToken cancellationToken)
    {
        var fp = Pest(ctx =>
        {
            for (var i = 0; i < 100; i++)
                ctx.Push(i);
            return default;
        });
        var ex = await Assert.ThrowsAsync<FungeResourceLimitException>(
            async () => await RunFull(
                "\"TSEP\"4($$A@",
                new() { Fingerprints = [fp], MaxCellsPerInstruction = 10 },
                cancellationToken: cancellationToken));
        await Assert.That(ex!.OptionName).IsEqualTo(nameof(FungeProcessorOptions.MaxCellsPerInstruction));
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task FingerprintContext_SpaceCellLimitThrows(CancellationToken cancellationToken)
    {
        var fp = Pest(ctx =>
        {
            ((IFungeSpaceContext)ctx).SetCell(100, 100, 0, 'X');
            return default;
        });
        var ex = await Assert.ThrowsAsync<FungeResourceLimitException>(
            async () => await RunFull(
                "\"TSEP\"4($$A@",
                new() { Fingerprints = [fp], MaxSpaceCells = 1 },
                cancellationToken: cancellationToken));
        await Assert.That(ex!.OptionName).IsEqualTo(nameof(FungeProcessorOptions.MaxSpaceCells));
    }

    // ── Async enumerator ──────────────────────────────────────────────────

    static FungeFingerprintExecutionContextAsyncEnumerator CreateEnumerator(
        FingerprintInstruction function,
        CancellationToken cancellationToken = default)
    {
        var factory = new FungeFingerprintExecutionContextFactory(
            new InstructionPointer(0),
            new FungeSpace(),
            new FungeRandomSource());
        return factory.CreateContext(function).GetAsyncEnumerator(cancellationToken);
    }

    [Test]
    public async Task Enumerator_CancelledBeforeStart()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var invoked = false;
        var enumerator = CreateEnumerator(
            _ => { invoked = true; return default; }, cts.Token);
        await Assert.That(enumerator.ToString()).Contains("State=Initial");
        await Assert.That(await enumerator.MoveNextAsync()).IsFalse();
        await Assert.That(enumerator.ToString()).Contains("State=Finished");
        await Assert.That(await enumerator.MoveNextAsync()).IsFalse();
        // A pre-cancelled enumeration never starts the handler.
        await Assert.That(invoked).IsFalse();
        enumerator.Dispose();
    }

    [Test]
    public async Task Enumerator_SyncFunctionWithoutIoCompletes()
    {
        // Dispatch normally completes such handlers before an
        // enumerator exists; the enumerator itself still ends
        // immediately when handed one directly.
        var enumerator = CreateEnumerator(_ => default);
        await Assert.That(await enumerator.MoveNextAsync()).IsFalse();
        enumerator.Dispose();
    }

    [Test]
    public async Task Enumerator_AsyncFunctionWithoutIoCompletes()
    {
        var enumerator = CreateEnumerator(async _ => await Task.Yield());
        await Assert.That(await enumerator.MoveNextAsync()).IsFalse();
        enumerator.Dispose();
    }

    [Test]
    public async Task Enumerator_CancelWhileFunctionWaits()
    {
        using var cts = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var enumerator = CreateEnumerator(async _ =>
        {
            entered.TrySetResult();
            await gate.Task;
        }, cts.Token);

        var moveTask = enumerator.MoveNextAsync().AsTask();
        await entered.Task;
        await cts.CancelAsync();
        await Assert.That(await moveTask).IsFalse();
        enumerator.Dispose();
        gate.TrySetResult();
    }

    [Test]
    public async Task Enumerator_TwoIoEvents()
    {
        var enumerator = CreateEnumerator(async ctx =>
        {
            var output = (IFungeOutputContext)ctx;
            await output.WriteCharAsync('A');
            await output.WriteCharAsync('B');
        });

        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(((OutputCharEvent)enumerator.Current).Output).IsEqualTo('A');
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(((OutputCharEvent)enumerator.Current).Output).IsEqualTo('B');
        await Assert.That(await enumerator.MoveNextAsync()).IsFalse();
        enumerator.Dispose();
    }

    [Test]
    public async Task Enumerator_CancelWhileWaitingForSecondEvent()
    {
        using var cts = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var enumerator = CreateEnumerator(async ctx =>
        {
            await ((IFungeOutputContext)ctx).WriteCharAsync('A');
            entered.TrySetResult();
            await gate.Task;
        }, cts.Token);

        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        var moveTask = enumerator.MoveNextAsync().AsTask();
        await entered.Task;
        await cts.CancelAsync();
        await Assert.That(await moveTask).IsFalse();
        enumerator.Dispose();
        gate.TrySetResult();
    }

    // ── Random source, stack stack, instruction pointer ───────────────────

    [Test]
    public async Task RandomSource_NextSingleAndReseed()
    {
        var source = new FungeRandomSource();
        var single = source.NextSingle();
        await Assert.That(single).IsGreaterThanOrEqualTo(0f);
        await Assert.That(single).IsLessThan(1f);

        source.Reseed(42u);
        var first = source.NextUInt32(1000);
        source.Reseed(42u);
        await Assert.That(source.NextUInt32(1000)).IsEqualTo(first);

        source.Reseed();
        await Assert.That(source.NextUInt32(10)).IsLessThan(10u);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            async () => await Task.Run(() => source.NextUInt32(0)));
    }

    [Test]
    public async Task RandomSource_RejectionSampling()
    {
        // With bound 2^31 the acceptance limit is 2^31, so a first raw
        // candidate in the upper half must be rejected and redrawn. Find
        // such a seed by replaying the raw byte generation directly.
        const uint bound = 1u << 31;
        var expected = 0u;
        var seed = 0;
        for (; ; seed++)
        {
            var random = new Random(seed);
            var bytes = new byte[4];
            random.NextBytes(bytes);
            if (BitConverter.ToUInt32(bytes, 0) < bound)
                continue;
            random.NextBytes(bytes);
            var second = BitConverter.ToUInt32(bytes, 0);
            if (second >= bound)
                continue;
            expected = second % bound;
            break;
        }

        var source = new FungeRandomSource();
        source.Reseed((uint)seed);
        await Assert.That(source.NextUInt32(bound)).IsEqualTo(expected);
    }

    [Test]
    public async Task StackStack_PeekEmptyAndSossOperations()
    {
        var ss = new StackStack();
        await Assert.That(ss.Peek()).IsEqualTo(0);

        ss.Push(1);
        ss.PushNewStack();
        await Assert.That(ss.PopSoss()).IsEqualTo(1);
        await Assert.That(ss.PopSoss()).IsEqualTo(0);

        ss.PushSoss(7);
        await Assert.That(ss.PopSoss()).IsEqualTo(7);
    }

    [Test]
    public async Task InstructionPointer_CreateChildCopiesSemantics()
    {
        static ValueTask Instruction(IFungeExecutionContext _) => default;
        FingerprintInstructionDefinition instruction = new(Instruction);
        var parent = new InstructionPointer(1);
        parent.Semantics['A'] = new Stack<FingerprintInstructionDefinition>([instruction]);

        var child = parent.CreateChild(2);

        await Assert.That(child.Semantics['A'].Count).IsEqualTo(1);
        await Assert.That(child.Semantics['A'].Peek() == instruction).IsTrue();
        child.Semantics['A'].Pop();
        await Assert.That(parent.Semantics['A'].Count).IsEqualTo(1);
    }

    [Test]
    public async Task InstructionPointer_ExecutionAndSemanticsContexts()
    {
        var ip = new InstructionPointer(0);
        var execution = (IFungeExecutionContext)ip;
        await Assert.That(execution.Peek()).IsEqualTo(0);
        execution.Push(5);
        await Assert.That(execution.Peek()).IsEqualTo(5);

        static ValueTask Instruction(IFungeExecutionContext _) => default;
        FingerprintInstructionDefinition instruction = new(Instruction);
        var semantics = (IFungeSemanticsContext)ip;
        semantics.PushSemantic('Z', instruction);
        await Assert.That(semantics.PeekSemantic('Z') == instruction).IsTrue();
        await Assert.That(semantics.PopSemantic('Z') == instruction).IsTrue();
        await Assert.That(semantics.PopSemantic('Z') is null).IsTrue();
    }

}
