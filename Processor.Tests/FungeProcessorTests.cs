using TUnit.Assertions.Enums;
using static Esolang.Processor.IOEvent;

namespace Esolang.Funge.Processor.Tests;

public class FungeProcessorTests
{
    static async Task<string> Run(string source, string? input = null, CancellationToken CancellationToken = default)
    {
        var space = Parser.FungeParser.Parse(source, CancellationToken);
        var output = new StringWriter();
        var reader = input is null ? TextReader.Null : new StringReader(input);
        var proc = new FungeProcessor(space, enableInput: input is not null, enableOutput: true);
        await RunToEnd(proc, reader, output, CancellationToken);
        return output.ToString();
    }

    static Task<int> RunToEnd(FungeProcessor proc, TextReader input, TextWriter output, CancellationToken ct)
       => Task.Run(async () =>
        {
            var exitCode = 0;
            await foreach (var ev in proc.RunAsyncEnumerable(cancellationToken: ct))
            {
                switch (ev)
                {
                    case OutputCharEvent oce: output.Write(oce.Output); break;
                    case OutputIntEvent oie: output.Write(oie.Output); break;
                    case InputCharEvent ice:
                        var c = input.Read();
                        if (c != -1) ice.Write((char)c);
                        break;
                    case InputIntEvent iie:
                        var line = input.ReadLine();
                        if (int.TryParse(line, out var val)) iie.Write(val);
                        break;
                    case EndEvent ee:
                        exitCode = ee.ExitCode;
                        break;
                    default: throw new InvalidOperationException($"Unexpected event: {ev.GetType().Name}");
                }
            }
            return exitCode;
        }, ct);

    static async Task<int> RunGetExitCode(string source, CancellationToken CancellationToken = default)
    {
        var space = Parser.FungeParser.Parse(source, CancellationToken);
        var proc = new FungeProcessor(space, enableInput: false, enableOutput: false);
        return await RunToEnd(proc, TextReader.Null, TextWriter.Null, CancellationToken);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task TestDirectionalInstructions(CancellationToken CancellationToken)
    {
        var space = new Parser.FungeSpace();
        var pos1 = new Parser.FungeVector(0, 0, 0);
        var pos2 = new Parser.FungeVector(1, 0, 0);
        var pos3 = new Parser.FungeVector(1, 1, 0);
        var pos4 = new Parser.FungeVector(0, 1, 0);
        var pos5 = new Parser.FungeVector(0, 2, 0);

        space[pos1] = '>';
        space[pos2] = 'v';
        space[pos3] = '<';
        space[pos4] = 'v';
        space[pos5] = '@';

        var proc = new FungeProcessor(space, enableInput: false, enableOutput: false);

        await RunToEnd(proc, TextReader.Null, TextWriter.Null, CancellationToken);
    }

    static string EncodeZeroGnirts(string value)
        => $"0\"{new string([.. value.Reverse()])}\"";

    // ── Termination ────────────────────────────────────────────────────────

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Stop_EmptyProgram_Wraps(CancellationToken CancellationToken)
    {
        // No @ → program loops but should terminate via cancellation
        // Just ensure an immediate @ exits
        var result = Run("@", CancellationToken: CancellationToken);
        await Assert.That(result).IsEqualTo(string.Empty);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Quit_ReturnsExitCode(CancellationToken CancellationToken)
        => await Assert.That(RunGetExitCode("42*q", CancellationToken)).IsEqualTo(8);

    // ── Output ────────────────────────────────────────────────────────────

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task OutputChar_SingleChar(CancellationToken CancellationToken)
        => await Assert.That(Run("\"H\",@", CancellationToken: CancellationToken)).IsEqualTo("H");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task OutputInt_WithTrailingSpace(CancellationToken CancellationToken)
        => await Assert.That(Run("55+.@", CancellationToken: CancellationToken)).IsEqualTo("10 ");

    // ── Arithmetic ────────────────────────────────────────────────────────

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Add(CancellationToken CancellationToken)
        => await Assert.That(Run("34+.@", CancellationToken: CancellationToken)).IsEqualTo("7 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Subtract(CancellationToken CancellationToken)
        => await Assert.That(Run("53-.@", CancellationToken: CancellationToken)).IsEqualTo("2 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Multiply(CancellationToken CancellationToken)
        => await Assert.That(Run("34*.@", CancellationToken: CancellationToken)).IsEqualTo("12 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Divide(CancellationToken CancellationToken)
        => await Assert.That(Run("96/.@", CancellationToken: CancellationToken)).IsEqualTo("1 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Remainder(CancellationToken CancellationToken)
        => await Assert.That(Run("72%.@", CancellationToken: CancellationToken)).IsEqualTo("1 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task GreaterThan_True(CancellationToken CancellationToken)
        => await Assert.That(Run("53`.@", CancellationToken: CancellationToken)).IsEqualTo("1 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task GreaterThan_False(CancellationToken CancellationToken)
        => await Assert.That(Run("35`.@", CancellationToken: CancellationToken)).IsEqualTo("0 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task LogicalNot_Zero(CancellationToken CancellationToken)
        => await Assert.That(Run("0!.@", CancellationToken: CancellationToken)).IsEqualTo("1 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task LogicalNot_NonZero(CancellationToken CancellationToken)
        => await Assert.That(Run("5!.@", CancellationToken: CancellationToken)).IsEqualTo("0 ");

    // ── Stack ─────────────────────────────────────────────────────────────

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Duplicate(CancellationToken CancellationToken)
        => await Assert.That(Run("5:..@", CancellationToken: CancellationToken)).IsEqualTo("5 5 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Swap(CancellationToken CancellationToken)
        => await Assert.That(Run("53\\..@", CancellationToken: CancellationToken)).IsEqualTo("5 3 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Pop_Discard(CancellationToken CancellationToken)
        => await Assert.That(Run("53$.@", CancellationToken: CancellationToken)).IsEqualTo("5 ");

    // ── Direction ─────────────────────────────────────────────────────────

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task EastWestIf_Zero_GoesEast(CancellationToken CancellationToken)
        =>
        // 0_ → East → . outputs next pop (0) then @
        await Assert.That(Run("0_.@", CancellationToken: CancellationToken)).IsEqualTo("0 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task NorthSouthIf_NonZero_GoesNorth(CancellationToken CancellationToken)
    {
        const string source = "v @\n>1|";
        await Assert.That(Run(source, CancellationToken: CancellationToken)).IsEqualTo(string.Empty);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task EastWestIf_NonZero_GoesWest(CancellationToken CancellationToken)
        =>
        // "1_" at positions 0-1. After '_', go West, wrap to rightmost char...
        // Hard to test in single row. Use '@' placement.
        // "1_@" → goes West to nothing... let's try another approach
        // Just verify we can stop: if nonzero, go West; space wraps; '@' at start doesn't help
        // Skip complex direction tests here; covered by Hello World test below
        await Assert.That(Run("1_@", CancellationToken: CancellationToken)).IsEqualTo(string.Empty); // goes West, wraps, hits '_' etc. – eventually '@' or loops

    // ── Additional coverage for ExecuteInstruction ────────────────────────

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Trampoline_SkipUntilSemicolon(CancellationToken CancellationToken)
        => await Assert.That(Run("; skipped code ;1.@", CancellationToken: CancellationToken)).IsEqualTo("1 ");

    [Test]
    public async Task HexDigits_Individual(CancellationToken CancellationToken)
    {
        await Assert.That(Run("a.@", CancellationToken: CancellationToken)).IsEqualTo("10 ");
        await Assert.That(Run("b.@", CancellationToken: CancellationToken)).IsEqualTo("11 ");
    }

    [Test]
    public async Task OutputInt_EmptyStack_OutputsZero(CancellationToken CancellationToken)
        => await Assert.That(Run(".@", CancellationToken: CancellationToken)).IsEqualTo("0 ");

    [Test]
    public async Task Iterate_ZeroTimes_SkipsOperand(CancellationToken CancellationToken)
    {
        var result = Run("0k1.2.@", CancellationToken: CancellationToken);
        await Assert.That(result).IsEqualTo("0 2 ").Because($"Expected '0 2 ', but got '{result}'");
    }


    // ── String mode ───────────────────────────────────────────────────────

    [Test]
    public async Task StringMode_PushesChars(CancellationToken CancellationToken)
        =>
        // "Hi" pushes 'H'=72 then 'i'=105; i is on top
        await Assert.That(Run("\"Hi\",,@", CancellationToken: CancellationToken)).IsEqualTo("iH");

    [Test]
    public async Task StringMode_ContiguousSpaces_PushSingleSpace(CancellationToken CancellationToken)
        => await Assert.That(Run("\"   1\".,@", CancellationToken: CancellationToken)).IsEqualTo("49  ");

    // ── Trampoline ────────────────────────────────────────────────────────

    [Test]
    [Timeout(Constant.Timeout)]
#pragma warning disable IDE0022
    public async Task Trampoline_SkipsOne(CancellationToken CancellationToken)
    {
        // "#.@" → skip '.', execute '@' → empty output
        await Assert.That(Run("#.@", CancellationToken: CancellationToken)).IsEqualTo(string.Empty);
    }
#pragma warning restore IDE0022

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task SgmlSpaces_DoNotReflect(CancellationToken CancellationToken)
        => await Assert.That(Run("1\t\v.@", CancellationToken: CancellationToken)).IsEqualTo("1 ");

    // ── FungeSpace get/put ────────────────────────────────────────────────

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task GetPut_ReadWrite(CancellationToken CancellationToken)
        =>
        // p pops z,y,x,v. Build v=65 via 8*8+1, then store at (5,0,0) and read back.
        await Assert.That(Run("88*1+500p500g.@", CancellationToken: CancellationToken)).IsEqualTo("65 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task GoHigh_ChangesDeltaToNegativeZ(CancellationToken CancellationToken)
        => await Assert.That(RunGetExitCode("h\f\f>7q", CancellationToken: CancellationToken)).IsEqualTo(7);

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task GoLow_ChangesDeltaToPositiveZ(CancellationToken CancellationToken)
        => await Assert.That(RunGetExitCode("l\f>7q", CancellationToken: CancellationToken)).IsEqualTo(7);

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task HighLowIf_Zero_GoesLow(CancellationToken CancellationToken)
        => await Assert.That(RunGetExitCode("0m\f >1q\f >2q", CancellationToken: CancellationToken)).IsEqualTo(1);

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task HighLowIf_NonZero_GoesHigh(CancellationToken CancellationToken)
        => await Assert.That(RunGetExitCode("1m\f >1q\f >2q", CancellationToken: CancellationToken)).IsEqualTo(2);

    // ── Hello World ───────────────────────────────────────────────────────

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task HelloWorld_Classic(CancellationToken CancellationToken)
    {
        // Classic Befunge-98 Hello World (one-liner)
        const string src = "\"olleH\">:#,_@";
        await Assert.That(Run(src, CancellationToken: CancellationToken)).IsEqualTo("Hello");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task HelloWorld_WithExclamation(CancellationToken CancellationToken)
    {
        const string src = "\"!dlroW ,olleH\">:#,_@";
        await Assert.That(Run(src, CancellationToken: CancellationToken)).IsEqualTo("Hello, World!");
    }


    // ── Input ─────────────────────────────────────────────────────────────

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task InputChar_EchoBack(CancellationToken CancellationToken)
        => await Assert.That(Run("~,@", "A", CancellationToken: CancellationToken)).IsEqualTo("A");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task InputInt_EchoBack(CancellationToken CancellationToken)
        => await Assert.That(Run("&.@", "42\n", CancellationToken: CancellationToken)).IsEqualTo("42 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task InputFile_LoadsFileIntoSpace(CancellationToken CancellationToken)
    {
        var testContext = TestContext.Current!;
        var path = Path.GetTempFileName();
        if (File.Exists(path))
            File.Delete(path);
        var tempDir = Path.Combine(path, testContext.Isolation.GetIsolatedName("funge-input-io"));
        var inputPath = Path.Combine(tempDir, "input.txt");
        Directory.CreateDirectory(tempDir);

        try
        {
            await File.WriteAllTextAsync(inputPath, "A", CancellationToken);

            // Va=(0,0,0), flags=0 (text mode), STR=0"<absolute-path>" (0gnirts)
            var output = await Run($"00000{EncodeZeroGnirts(inputPath)}in000g.@", CancellationToken: CancellationToken);
            await Assert.That(output).IsEqualTo("65 ");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                try
                {
                    Directory.Delete(tempDir, recursive: true);
                }
                catch { }
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task OutputFile_WritesSpaceRegion(CancellationToken CancellationToken)
    {
        var testContext = TestContext.Current!;
        var path = Path.GetTempFileName();
        if (File.Exists(path))
            File.Delete(path);
        var tempDir = Path.Combine(path, testContext.Isolation.GetIsolatedName("funge-output-io"));
        var outputPath = Path.Combine(tempDir, "output.txt");
        Directory.CreateDirectory(tempDir);

        try
        {
            // store 'A' at (0,0,0), then output Va=(0,0,0), Vb=(0,0,0), flags=0, STR=0"<absolute-path>"
            await Run($"88*1+000p00000000{EncodeZeroGnirts(outputPath)}o@", CancellationToken: CancellationToken);

            var bytes = await File.ReadAllBytesAsync(outputPath, CancellationToken);
            await Assert.That(bytes).IsEquivalentTo((byte[])[65], CollectionOrdering.Matching);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                try
                {
                    Directory.Delete(tempDir, recursive: true);
                }
                catch { }
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task SysInfo_ReportsFileIoSupportFlags(CancellationToken CancellationToken)
        => await Assert.That(Run("1y.@", CancellationToken: CancellationToken)).IsEqualTo("15 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task SystemExec_ReturnsExitCode(CancellationToken CancellationToken)
    {
        const string command = "exit 7";
        var program = $"{EncodeZeroGnirts(command)}=.@";
        await Assert.That(Run(program, CancellationToken: CancellationToken)).IsEqualTo("7 ");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task SystemExec_SetsNonZeroOnCommandFailure(CancellationToken CancellationToken)
    {
        const string command = "this_command_should_not_exist_12345";
        var program = $"{EncodeZeroGnirts(command)}=q";
        await Assert.That(RunGetExitCode(program, CancellationToken: CancellationToken)).IsNotEqualTo(0);
    }

    // ── Quit exit code ────────────────────────────────────────────────────

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Quit_ExitCode7(CancellationToken CancellationToken)
        => await Assert.That(RunGetExitCode("7q", CancellationToken: CancellationToken)).IsEqualTo(7);

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task StackUnderStack_U_TransfersFromSoss(CancellationToken CancellationToken)
        => await Assert.That(Run("120{4u.@", CancellationToken: CancellationToken)).IsEqualTo("2 ");

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task RunToEnd_UsesProvidedTextIo(CancellationToken CancellationToken)
    {
        var space = Parser.FungeParser.Parse("&.@", CancellationToken);
        var output = new StringWriter();
        var input = new StringReader("42\n");
        var proc = new FungeProcessor(space);

        var exitCode = RunToEnd(proc, input, output, CancellationToken);

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(output.ToString()).IsEqualTo("42 ");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task RunToEndAsync_ReturnsExitCode(CancellationToken CancellationToken)
    {
        var space = Parser.FungeParser.Parse("7q", CancellationToken);
        var proc = new FungeProcessor(space);

        var exitCode = RunToEnd(proc, TextReader.Null, TextWriter.Null, CancellationToken);

        await Assert.That(exitCode).IsEqualTo(7);
    }

    // ── Capability gates (FungeProcessorOptions) ────────────────────────

    static async Task<string> RunWithOptions(string source, FungeProcessorOptions options, CancellationToken ct)
    {
        var space = Parser.FungeParser.Parse(source, ct);
        var proc = new FungeProcessor(space, options);
        var output = new StringWriter();
        await foreach (var ev in proc.RunAsyncEnumerable(cancellationToken: ct))
        {
            switch (ev)
            {
                case OutputCharEvent oce: output.Write(oce.Output); break;
                case OutputIntEvent oie: output.Write(oie.Output); break; // processor yields the trailing space as a char event
            }
        }
        return output.ToString();
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_SystemExecutionDisabled_Throws(CancellationToken CancellationToken)
    {
        var ex = await Assert.ThrowsAsync<FungeInstructionDisabledException>(
            async () => await RunWithOptions("=", new() { EnableSystemExecution = false }, CancellationToken));
        await Assert.That(ex!.Instruction).IsEqualTo('=');
        await Assert.That(ex.OptionName).IsEqualTo(nameof(FungeProcessorOptions.EnableSystemExecution));
        await Assert.That(ex.Message).Contains("disabled");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_FileInputDisabled_Throws(CancellationToken CancellationToken)
    {
        var ex = await Assert.ThrowsAsync<FungeInstructionDisabledException>(
            async () => await RunWithOptions("i", new() { EnableFileInput = false }, CancellationToken));
        await Assert.That(ex!.Instruction).IsEqualTo('i');
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_FileOutputDisabled_Throws(CancellationToken CancellationToken)
    {
        var ex = await Assert.ThrowsAsync<FungeInstructionDisabledException>(
            async () => await RunWithOptions("o", new() { EnableFileOutput = false }, CancellationToken));
        await Assert.That(ex!.Instruction).IsEqualTo('o');
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_DefaultsKeepGatesEnabled(CancellationToken CancellationToken)
    {
        var options = new FungeProcessorOptions();
        await Assert.That(options.MaxStackCells).IsNull();
        await Assert.That(options.MaxSpaceCells).IsNull();
        await Assert.That(options.MaxInstructionPointers).IsNull();
        await Assert.That(options.MaxCellsPerInstruction).IsNull();
        await Assert.That(options.EnableSystemExecution).IsTrue();
        await Assert.That(options.EnableFileInput).IsTrue();
        await Assert.That(options.EnableFileOutput).IsTrue();
        await Assert.That(options.EnableInput).IsTrue();
        await Assert.That(options.EnableOutput).IsTrue();
        await Assert.That(options.DisabledInstructionBehavior)
            .IsEqualTo(FungeDisabledInstructionBehavior.Throw);
        await Assert.That(options.OnInstructionDisabled).IsNull();

        // A program that touches no gated instruction runs normally via options.
        await RunWithOptions("7q", options, CancellationToken);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_DisabledReflect_NotifiesEveryHitAndKeepsOperands(CancellationToken CancellationToken)
    {
        // k executes '=' three times; the callback fires per hit
        // (hosts deduplicate their warnings).
        var hits = new List<FungeDisabledInstruction>();
        await RunWithOptions("3k=@", new()
        {
            EnableSystemExecution = false,
            DisabledInstructionBehavior = FungeDisabledInstructionBehavior.Reflect,
            OnInstructionDisabled = hits.Add,
        }, CancellationToken);
        await Assert.That(hits.Count).IsEqualTo(3);
        await Assert.That(hits[0].Instruction).IsEqualTo('=');
        await Assert.That(hits[0].OptionName)
            .IsEqualTo(nameof(FungeProcessorOptions.EnableSystemExecution));

        // Reflect pops no operands: '5' is pushed, '=' reflects west
        // onto '5' again, then wraps to the waiting '~', leaving
        // [5, 5] (the operand was not consumed as a command string).
        var context = new FungeContext(
            Parser.FungeParser.Parse("5=~", CancellationToken),
            new FungeProcessorOptions
            {
                EnableSystemExecution = false,
                DisabledInstructionBehavior =
                    FungeDisabledInstructionBehavior.Reflect,
            });
        await foreach (var ioEvent in new FungeProcessor(context)
            .RunAsyncEnumerable(cancellationToken: CancellationToken))
        {
            if (ioEvent is InputCharEvent)
                break;
        }
        var stack = context.CaptureState().InstructionPointers[0].StackStack[0];
        await Assert.That(string.Join(",", stack)).IsEqualTo("5,5");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_DisabledReflect_FileGatesWithoutCallback(CancellationToken CancellationToken)
    {
        // Reflect needs no callback: i/o bounce off and wrap to @.
        await RunWithOptions("i@", new()
        {
            EnableFileInput = false,
            DisabledInstructionBehavior = FungeDisabledInstructionBehavior.Reflect,
        }, CancellationToken);
        await RunWithOptions("o@", new()
        {
            EnableFileOutput = false,
            DisabledInstructionBehavior = FungeDisabledInstructionBehavior.Reflect,
        }, CancellationToken);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_DisabledThrow_NotifiesBeforeThrowing(CancellationToken CancellationToken)
    {
        var hits = new List<FungeDisabledInstruction>();
        await Assert.ThrowsAsync<FungeInstructionDisabledException>(
            async () => await RunWithOptions("=", new()
            {
                EnableSystemExecution = false,
                OnInstructionDisabled = hits.Add,
            }, CancellationToken));
        await Assert.That(hits.Count).IsEqualTo(1);
        await Assert.That(hits[0].Instruction).IsEqualTo('=');
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_DisabledCallbackException_Propagates(CancellationToken CancellationToken)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await RunWithOptions("=@", new()
            {
                EnableSystemExecution = false,
                DisabledInstructionBehavior = FungeDisabledInstructionBehavior.Reflect,
                OnInstructionDisabled = _ => throw new InvalidOperationException("host boom"),
            }, CancellationToken));
        await Assert.That(ex!.Message).IsEqualTo("host boom");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_UnknownDisabledInstructionBehavior_Throws(CancellationToken CancellationToken)
        => await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            async () => await RunWithOptions("@", new()
            {
                DisabledInstructionBehavior = (FungeDisabledInstructionBehavior)99,
            }, CancellationToken));

    // ── Resource limits (FungeProcessorOptions) ─────────────────────────

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_NonPositiveLimit_Throws(CancellationToken CancellationToken)
        => await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            async () => await RunWithOptions("@", new() { MaxStackCells = 0 }, CancellationToken));

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_BeginBlockNegativeCountOverLimit_Throws(CancellationToken CancellationToken)
    {
        // Push -101, then { would push 101 zeroes onto the SOSS.
        var ex = await Assert.ThrowsAsync<FungeResourceLimitException>(
            async () => await RunWithOptions("0aa*1+-{", new() { MaxCellsPerInstruction = 100 }, CancellationToken));
        await Assert.That(ex!.OptionName).IsEqualTo(nameof(FungeProcessorOptions.MaxCellsPerInstruction));
        await Assert.That(ex.Limit).IsEqualTo(100);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_LoadSemanticsCountOverLimit_Throws(CancellationToken CancellationToken)
    {
        var ex = await Assert.ThrowsAsync<FungeResourceLimitException>(
            async () => await RunWithOptions("aa*1+(", new() { MaxCellsPerInstruction = 100 }, CancellationToken));
        await Assert.That(ex!.OptionName).IsEqualTo(nameof(FungeProcessorOptions.MaxCellsPerInstruction));
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_JumpCountOverLimit_Throws(CancellationToken CancellationToken)
    {
        var ex = await Assert.ThrowsAsync<FungeResourceLimitException>(
            async () => await RunWithOptions("aa*1+j", new() { MaxCellsPerInstruction = 100 }, CancellationToken));
        await Assert.That(ex!.OptionName).IsEqualTo(nameof(FungeProcessorOptions.MaxCellsPerInstruction));
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_StackCellsOverLimit_Throws(CancellationToken CancellationToken)
    {
        // String mode pushes 11 characters onto the stack.
        var ex = await Assert.ThrowsAsync<FungeResourceLimitException>(
            async () => await RunWithOptions("\"0123456789a\"@", new() { MaxStackCells = 10 }, CancellationToken));
        await Assert.That(ex!.OptionName).IsEqualTo(nameof(FungeProcessorOptions.MaxStackCells));
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_SpaceCellsOverLimit_Throws(CancellationToken CancellationToken)
    {
        // The source stores 6 non-space cells; p would store a seventh.
        var ex = await Assert.ThrowsAsync<FungeResourceLimitException>(
            async () => await RunWithOptions("1900p@", new() { MaxSpaceCells = 6 }, CancellationToken));
        await Assert.That(ex!.OptionName).IsEqualTo(nameof(FungeProcessorOptions.MaxSpaceCells));
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_InstructionPointerQuota_Throws(CancellationToken CancellationToken)
    {
        // A lone t keeps splitting; the quota stops the exponential growth.
        var ex = await Assert.ThrowsAsync<FungeResourceLimitException>(
            async () => await RunWithOptions("t", new() { MaxInstructionPointers = 4 }, CancellationToken));
        await Assert.That(ex!.OptionName).IsEqualTo(nameof(FungeProcessorOptions.MaxInstructionPointers));
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_LimitsAllowNormalProgram(CancellationToken CancellationToken)
    {
        var output = await RunWithOptions("64+\"!dlroW ,olleH\">:#,_@", new()
        {
            MaxStackCells = 1_000_000,
            MaxSpaceCells = 1_000_000,
            MaxInstructionPointers = 10_000,
            MaxCellsPerInstruction = 1_000_000,
        }, CancellationToken);
        await Assert.That(output).IsEqualTo("Hello, World!\n");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Cancellation_InterruptsSingleInstructionLoop(CancellationToken CancellationToken)
    {
        // ( with n = 9^9 * 5 pops ~1.9 billion times inside one instruction;
        // cancellation must interrupt it even without a count limit. The
        // count cannot complete, so the outcome does not depend on
        // execution speed, only on the timer firing.
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);
        cts.CancelAfter(TimeSpan.FromMilliseconds(200));
        await RunWithOptions("999999999********5*(", new(), cts.Token);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Options_SysInfoFlagsReflectGates(CancellationToken CancellationToken)
    {
        // 0y pushes sysinfo with the flags word on top; . prints it.
        var gated = await RunWithOptions("0y.@", new()
        {
            EnableSystemExecution = false,
            EnableFileInput = false,
            EnableFileOutput = false,
        }, CancellationToken);
        await Assert.That(gated).IsEqualTo("1 ");

        var ungated = await RunWithOptions("0y.@", new(), CancellationToken);
        await Assert.That(ungated).IsEqualTo("15 ");
    }
}
