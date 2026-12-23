using System.IO.Pipelines;
using Microsoft.Extensions.Logging;

namespace Esolang.Funge.Generator.CoverageProbe;

// Generated-method declarations exercised by Generator.Tests so the
// emitted runtime is executed under the coverage collector. The CI
// coverage gate measures the generated file of this assembly
// separately from product code; these declarations are what drives
// it. Every method here must be called by the probe tests, otherwise
// its generated body lines count as uncovered.
public static partial class FungeProbe
{
    const string Hello = "64+\"!dlroW ,olleH\">:#,_@";
    const string Echo = "~,@";
    const string LoadProbe = "\"BORP\"4($$";

    public static IEnumerable<IFingerprint> GetFingerprints() => [new ProbeFingerprint()];

    public static IEnumerable<IFingerprint> GetLifecycleFingerprints()
        => [new ProbeFingerprint(), new LifecycleFingerprint()];

    // ---- Return / output shapes ----
    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial string RunString();

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial string? RunNullableString();

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial void RunVoid(TextWriter output);

    [GenerateFungeMethod(InlineSource = "@")]
    public static partial void RunVoidNoOutput();

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial void RunVoidPipeWriter(PipeWriter output);

    [GenerateFungeMethod(InlineSource = "7q")]
    public static partial int RunInt();

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial int RunIntTextWriter(TextWriter output);

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial int RunIntPipeWriter(PipeWriter output);

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial Task RunTask(TextWriter output);

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial Task RunTaskPipeWriter(PipeWriter output);

    [GenerateFungeMethod(InlineSource = "7q")]
    public static partial Task<int> RunTaskInt();

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial Task<int> RunTaskIntPipeWriter(PipeWriter output);

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial Task<string> RunTaskString(CancellationToken cancellationToken = default);

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial Task<string?> RunTaskNullableString();

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial ValueTask RunValueTask(TextWriter output);

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial ValueTask RunValueTaskPipeWriter(PipeWriter output);

    [GenerateFungeMethod(InlineSource = "7q")]
    public static partial ValueTask<int> RunValueTaskInt();

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial ValueTask<int> RunValueTaskIntPipeWriter(PipeWriter output);

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial ValueTask<string> RunValueTaskString();

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial ValueTask<string?> RunValueTaskNullableString();

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial IEnumerable<byte> RunEnumerable();

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial IEnumerable<byte> RunEnumerableWithToken(CancellationToken cancellationToken);

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial IAsyncEnumerable<byte> RunAsyncEnumerable(CancellationToken cancellationToken = default);

    // ---- Input shapes ----
    [GenerateFungeMethod(InlineSource = Echo)]
    public static partial string RunEchoString(string input);

    [GenerateFungeMethod(InlineSource = "&.@")]
    public static partial string RunReadInt(string input);

    [GenerateFungeMethod(InlineSource = Echo)]
    public static partial string RunEchoTextReader(TextReader input);

    [GenerateFungeMethod(InlineSource = Echo)]
    public static partial string RunEchoPipeReader(PipeReader input);

    [GenerateFungeMethod(InlineSource = Echo)]
    public static partial void RunEchoTextReaderTextWriter(TextReader input, TextWriter output);

    [GenerateFungeMethod(InlineSource = Echo)]
    public static partial Task<string> RunEchoPipeReaderTask(PipeReader input, CancellationToken cancellationToken = default);

    [GenerateFungeMethod(InlineSource = Echo)]
    public static partial IEnumerable<byte> RunEchoEnumerable(string input);

    [GenerateFungeMethod(InlineSource = Echo)]
    public static partial IAsyncEnumerable<byte> RunEchoAsyncEnumerable(string input, CancellationToken cancellationToken = default);

    // Input instruction without an input interface: the runtime throws.
    [GenerateFungeMethod(InlineSource = "~@")]
    public static partial void RunInputWithoutInterface();

    [GenerateFungeMethod(InlineSource = "&@")]
    public static partial void RunIntInputWithoutInterface();

    // Output instruction without an output interface: the runtime throws.
    [GenerateFungeMethod(InlineSource = "1.@")]
    public static partial void RunOutputWithoutInterface();

    [GenerateFungeMethod(InlineSource = "1,@")]
    public static partial void RunCharOutputWithoutInterface();

    // EOF on input reflects the instruction pointer onto '@'.
    [GenerateFungeMethod(InlineSource = "~@")]
    public static partial string RunEchoEof(string input);

    [GenerateFungeMethod(InlineSource = "&@")]
    public static partial string RunReadIntEof(string input);

    // ---- Logger / cancellation / args / envs shapes ----
    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial string RunWithLogger(ILogger logger);

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial string RunWithGenericLogger(ILogger<object> logger);

    [GenerateFungeMethod(InlineSource = Hello)]
    public static partial string RunWithNullableLogger(ILogger? logger);

    [GenerateFungeMethod(InlineSource = "@")]
    public static partial int RunWithToken(CancellationToken cancellationToken);

    [GenerateFungeMethod(InlineSource = "0yn89*,@")]
    public static partial string RunSysInfoAll(string[] args, IEnumerable<string> envs);

    [GenerateFungeMethod(InlineSource = "1y.89*66*1+y.aa*y.@")]
    public static partial string RunSysInfoPick(IEnumerable<string> args, string[] envs);

    [GenerateFungeMethod(InlineSource = "0yn1y.@")]
    public static partial string RunSysInfoNoArgs();

    // ---- Core instruction programs ----
    [GenerateFungeMethod(InlineSource = "0123456789abcdefn@")]
    public static partial string RunDigits();

    [GenerateFungeMethod(InlineSource = "89*.53+.95-.84*.82/.82%.12`.21`.@")]
    public static partial string RunArithmetic();

    [GenerateFungeMethod(InlineSource = "50/.50%.@")]
    public static partial string RunDivideByZero();

    [GenerateFungeMethod(InlineSource = "0!.5!.12\\:$..n3.@")]
    public static partial string RunStackOps();

    [GenerateFungeMethod(InlineSource = "\"a  b\",,,@")]
    public static partial string RunStringModeSpaces();

    [GenerateFungeMethod(InlineSource = "z @")]
    public static partial string RunNop();

    [GenerateFungeMethod(InlineSource = "é@")]
    public static partial string RunUnknownCell();

    [GenerateFungeMethod(InlineSource = "1500p @")]
    public static partial string RunControlCell();

    [GenerateFungeMethod(InlineSource = "A@")]
    public static partial string RunUnloadedLetter();

    [GenerateFungeMethod(InlineSource = "0_1_@")]
    public static partial string RunHorizontalIf();

    [GenerateFungeMethod(InlineSource = "0|\n @")]
    public static partial string RunVerticalIfDown();

    [GenerateFungeMethod(InlineSource = "v @\n>1|")]
    public static partial string RunVerticalIfUp();

    [GenerateFungeMethod(InlineSource = "21w\n  @")]
    public static partial string RunCompareTurnDown();

    [GenerateFungeMethod(InlineSource = "v  @\n>12w")]
    public static partial string RunCompareTurnUp();

    [GenerateFungeMethod(InlineSource = "11w@")]
    public static partial string RunCompareStraight();

    [GenerateFungeMethod(InlineSource = "[@\n]@")]
    public static partial string RunTurnLeftRight();

    [GenerateFungeMethod(InlineSource = "v@\n>^")]
    public static partial string RunCardinalDirections();

    [GenerateFungeMethod(InlineSource = "<@")]
    public static partial string RunGoWestWrap();

    [GenerateFungeMethod(InlineSource = "1kr@")]
    public static partial string RunReflect();

    [GenerateFungeMethod(InlineSource = "100x@")]
    public static partial string RunAbsoluteDeltaEast();

    [GenerateFungeMethod(InlineSource = "010x\n   @")]
    public static partial string RunAbsoluteDeltaSouth();

    [GenerateFungeMethod(InlineSource = "12#$.@")]
    public static partial string RunTrampoline();

    [GenerateFungeMethod(InlineSource = "2j12.@")]
    public static partial string RunJumpForward();

    [GenerateFungeMethod(InlineSource = "01-j@")]
    public static partial string RunJumpBackward();

    [GenerateFungeMethod(InlineSource = "0j@")]
    public static partial string RunJumpZero();

    [GenerateFungeMethod(InlineSource = ";abc;1.@")]
    public static partial string RunComment();

    [GenerateFungeMethod(InlineSource = "'A,89*,88*1+000p000g,001g.@\f@")]
    public static partial string RunFetchStoreGetPut();

    [GenerateFungeMethod(InlineSource = "48*500p @")]
    public static partial string RunPutSpace();

    [GenerateFungeMethod(InlineSource = "48*s @")]
    public static partial string RunStoreSpace();

    [GenerateFungeMethod(InlineSource = "99*00g.@")]
    public static partial string RunGetOutside();

    [GenerateFungeMethod(InlineSource = "0{88*1+000p000g,@")]
    public static partial string RunStorageOffset();

    [GenerateFungeMethod(InlineSource = "9500p @")]
    public static partial string RunTabCell();

    [GenerateFungeMethod(InlineSource = "aa1+900p  @")]
    public static partial string RunVerticalTabCell();

    [GenerateFungeMethod(InlineSource = "aa2+900p  @")]
    public static partial string RunFormFeedCell();

    [GenerateFungeMethod(InlineSource = "9800p\"a  b\",,,@")]
    public static partial string RunStringModeTab();

    // ---- 3D programs ----
    [GenerateFungeMethod(InlineSource = "l\f@")]
    public static partial string RunGoLow();

    [GenerateFungeMethod(InlineSource = "h\f@")]
    public static partial string RunGoHighWrap();

    [GenerateFungeMethod(InlineSource = "0m\f @")]
    public static partial string RunHighLowIfLow();

    [GenerateFungeMethod(InlineSource = "1m\f @")]
    public static partial string RunHighLowIfHigh();

    // ---- Iterate / stack-stack / multi-IP programs ----
    [GenerateFungeMethod(InlineSource = "3k1...@")]
    public static partial string RunIterate();

    [GenerateFungeMethod(InlineSource = "0k1.@")]
    public static partial string RunIterateZero();

    [GenerateFungeMethod(InlineSource = "2k ;xx;1.@")]
    public static partial string RunIterateSkipsComment();

    [GenerateFungeMethod(InlineSource = "1k@")]
    public static partial string RunIterateStop();

    [GenerateFungeMethod(InlineSource = "2kq")]
    public static partial int RunIterateQuit();

    [GenerateFungeMethod(InlineSource = "122{..0}@")]
    public static partial string RunBeginBlock();

    [GenerateFungeMethod(InlineSource = "01-{1}@")]
    public static partial string RunBeginBlockNegative();

    [GenerateFungeMethod(InlineSource = "122{1}..@")]
    public static partial string RunEndBlockTransfer();

    [GenerateFungeMethod(InlineSource = "122{01-}@")]
    public static partial string RunEndBlockNegative();

    [GenerateFungeMethod(InlineSource = "0}@")]
    public static partial string RunEndBlockWithoutStack();

    [GenerateFungeMethod(InlineSource = "122{1u..0}@")]
    public static partial string RunStackTransferDown();

    [GenerateFungeMethod(InlineSource = "122{01-u..0}@")]
    public static partial string RunStackTransferUp();

    [GenerateFungeMethod(InlineSource = "0{0u0}@")]
    public static partial string RunStackTransferZero();

    [GenerateFungeMethod(InlineSource = "1u@")]
    public static partial string RunStackTransferWithoutStack();

    [GenerateFungeMethod(InlineSource = "t@")]
    public static partial string RunSplit();

    [GenerateFungeMethod(InlineSource = "7tq")]
    public static partial int RunSplitQuit();

    // Deep stacks: growth past the initial ring-buffer capacity in both
    // push directions, plus cloning a wrapped deque on split.
    [GenerateFungeMethod(InlineSource = "\"abcdefghijklmnopqrstuvwxyz\",,,,n@")]
    public static partial string RunDeepStackGrowth();

    [GenerateFungeMethod(InlineSource = "\"abcdefghijklmnopqrstuvwxyz\"t@")]
    public static partial string RunSplitDeepStack();

    // ---- Fingerprint programs ----
    [GenerateFungeMethod(InlineSource = LoadProbe + "A.@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunFingerprintCore();

    [GenerateFungeMethod(InlineSource = LoadProbe + "BC@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunFingerprintIo(string input);

    [GenerateFungeMethod(InlineSource = LoadProbe + "B@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial void RunFingerprintInputOnly(string input);

    [GenerateFungeMethod(InlineSource = LoadProbe + "C@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunFingerprintOutputOnly();

    [GenerateFungeMethod(InlineSource = LoadProbe + "A@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial void RunFingerprintNeither();

    [GenerateFungeMethod(InlineSource = LoadProbe + "\"BORP\"4)$$@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunFingerprintUnload();

    [GenerateFungeMethod(InlineSource = LoadProbe + "\"BORP\"4($$\"BORP\"4)$$A.@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunFingerprintLoadTwice();

    [GenerateFungeMethod(InlineSource = "\"XXXX\"4(@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunFingerprintLoadMissing();

    [GenerateFungeMethod(InlineSource = "\"XXXX\"4)@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunFingerprintUnloadMissing();

    [GenerateFungeMethod(InlineSource = LoadProbe + "N Z.@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunFingerprintSemantics();

    [GenerateFungeMethod(InlineSource = LoadProbe + "O@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunFingerprintPosition();

    [GenerateFungeMethod(InlineSource = LoadProbe + "P.@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunFingerprintRandom();

    [GenerateFungeMethod(InlineSource = LoadProbe + "Q.@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunFingerprintStackSpace();

    [GenerateFungeMethod(InlineSource = LoadProbe + "R89*,@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunFingerprintModesToggle();

    [GenerateFungeMethod(InlineSource = LoadProbe + "K\n          @", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunFingerprintReflect();

    [GenerateFungeMethod(InlineSource = LoadProbe + "L@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunFingerprintThrows();

    [GenerateFungeMethod(InlineSource = LoadProbe + "D89*,@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial IAsyncEnumerable<byte> RunFingerprintDelayAsyncEnumerable(CancellationToken cancellationToken = default);

    [GenerateFungeMethod(InlineSource = LoadProbe + "E> @", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunHoverEast();

    [GenerateFungeMethod(InlineSource = LoadProbe + "Ev\n            @", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunHoverDiagonal();

    [GenerateFungeMethod(InlineSource = LoadProbe + "F123I...@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunInvertMode();

    [GenerateFungeMethod(InlineSource = LoadProbe + "G123...I@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunQueueMode();

    [GenerateFungeMethod(InlineSource = LoadProbe + "F\"abcdefghijklmnopqrstuvwxyz\"I,,,,n@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunInvertDeepStack();

    [GenerateFungeMethod(InlineSource = LoadProbe + "G\"abcdefghijklmnopqrstuvwxyz\",,,,I@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunQueueDeepStack();

    [GenerateFungeMethod(InlineSource = LoadProbe + "H\"BORP\"40[\n                   ]{}($$\"BORP\"4)$$@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunSwitchMode();

    [GenerateFungeMethod(InlineSource = LoadProbe + "Jv\n@          ????????", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunRandomDirection();

    [GenerateFungeMethod(InlineSource = LoadProbe + "tq", FingerprintsProvider = nameof(GetLifecycleFingerprints))]
    public static partial int RunFingerprintLifecycle();

    [GenerateFungeMethod(InlineSource = LoadProbe + "A.\"BORP\"4)@", FingerprintsProvider = nameof(GetFingerprints))]
    public static partial string RunFingerprintWithLogger(ILogger logger);

    [GenerateFungeMethod(InlineSource = "0yn1y.@")]
    public static partial string RunSysInfoWithLogger(ILogger logger);

    // ---- File / system programs ----
    // File names are fixed relative paths; the probe tests create and
    // remove them in the test working directory.
    [GenerateFungeMethod(InlineSource = "05000\"txt.tupni-eborp-egnuf\"in050g,060g,051g,251g,451g,@")]
    public static partial string RunFileInputText();

    [GenerateFungeMethod(InlineSource = "05010\"nib.yranib-eborp-egnuf\"in050g,150g,250g,@")]
    public static partial string RunFileInputBinary();

    [GenerateFungeMethod(InlineSource = "00000\"txt.ytpme-eborp-egnuf\"in@")]
    public static partial string RunFileInputEmpty();

    [GenerateFungeMethod(InlineSource = "00000\"txt.gnissim-eborp-egnuf\"i@")]
    public static partial string RunFileInputMissing();

    [GenerateFungeMethod(InlineSource = "0000aa*a*a*7*i@")]
    public static partial string RunFileInputInvalidName();

    [GenerateFungeMethod(InlineSource = "88*1+050p88*2+150paa*a*a*7*250p05021110\"txt.tuptuo-eborp-egnuf\"o@")]
    public static partial void RunFileOutputLinear();

    [GenerateFungeMethod(InlineSource = "88*1+050p88*2+150paa*a*a*7*250p05021100\"txt.2tuptuo-eborp-egnuf\"o@")]
    public static partial void RunFileOutputBinary();

    [GenerateFungeMethod(InlineSource = "00000000\"txt.tuo/rid-on-eborp-egnuf\"o@")]
    public static partial string RunFileOutputMissingDirectory();

    [GenerateFungeMethod(InlineSource = "0000000aa*a*a*7*o@")]
    public static partial string RunFileOutputInvalidName();

    [GenerateFungeMethod(InlineSource = "0\"7 tixe\"=q")]
    public static partial int RunSystemExit7();

    [GenerateFungeMethod(InlineSource = "0\"54321_tsixe_ton_dluohs_dnammoc_siht\"=q")]
    public static partial int RunSystemMissingCommand();

    [GenerateFungeMethod(InlineSource = "aa*a*a*7*=@")]
    public static partial string RunSystemInvalidCommand();
}

// Instance method with a logger field and a fingerprints provider
// property.
public partial class FungeInstanceProbe(ILogger? logger)
{
    readonly ILogger? logger = logger;

    public IEnumerable<IFingerprint> Fingerprints => [new ProbeFingerprint()];

    [GenerateFungeMethod(InlineSource = "\"BORP\"4($$A.@", FingerprintsProvider = nameof(Fingerprints))]
    public partial string Run();

    [GenerateFungeMethod(InlineSource = "64+\"!dlroW ,olleH\">:#,_@")]
    private partial string RunPrivate();

    public string RunViaPrivate() => RunPrivate();

    [GenerateFungeMethod(InlineSource = "@")]
    protected partial string RunProtected();

    public string RunViaProtected() => RunProtected();

    [GenerateFungeMethod(InlineSource = "@")]
    internal partial string RunInternal();

    public string RunViaInternal() => RunInternal();
}

public static partial class FungeGenericProbe<T>
{
    [GenerateFungeMethod(InlineSource = "89*,@")]
    public static partial string Run();
}

public static partial class FungeOuterProbe
{
    public static partial class Inner
    {
        [GenerateFungeMethod(InlineSource = "89*,@")]
        public static partial string Run();
    }
}

public partial struct FungeStructProbe
{
    [GenerateFungeMethod(InlineSource = "89*,@")]
    public partial string Run();
}

public partial record FungeRecordProbe
{
    [GenerateFungeMethod(InlineSource = "89*,@")]
    public partial string Run();
}

public partial record struct FungeRecordStructProbe
{
    [GenerateFungeMethod(InlineSource = "89*,@")]
    public partial string Run();
}

public partial interface IFungeProbe
{
    [GenerateFungeMethod(InlineSource = "89*,@")]
    public partial string Run();
}

public sealed class FungeInterfaceProbe : IFungeProbe
{
}

/// <summary>
/// Fingerprint "PROB" whose letters exercise the generated runtime's
/// execution-context surface. Letter map:
/// A core context, B input context, C output context, D async delay
/// with SuppressAdvance, E hover on, F invert on, G queue on,
/// H switch on, I modes off, J reseed(1), K reflect and move south,
/// L throw, N semantics, O position/delta, P random, Q stack/space,
/// R mode toggle.
/// </summary>
public sealed class ProbeFingerprint : IFingerprint
{
    public int Handprint => FingerprintHandprint.Compute("PROB");

    public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions { get; } =
        new Dictionary<char, FingerprintInstructionDefinition>
        {
            ['A'] = new FingerprintInstructionDefinition(Core),
            ['B'] = new FingerprintInstructionDefinition(Input),
            ['C'] = new FingerprintInstructionDefinition(Output),
            ['D'] = new FingerprintInstructionDefinition(Delay),
            ['E'] = new FingerprintInstructionDefinition(ctx => { SetModes(ctx, hover: true); return default; }),
            ['F'] = new FingerprintInstructionDefinition(ctx => { SetModes(ctx, invert: true); return default; }),
            ['G'] = new FingerprintInstructionDefinition(QueueOn),
            ['H'] = new FingerprintInstructionDefinition(ctx => { SetModes(ctx, switchMode: true); return default; }),
            ['I'] = new FingerprintInstructionDefinition(ctx => { SetModes(ctx); return default; }),
            ['J'] = new FingerprintInstructionDefinition(ReseedOne),
            ['K'] = new FingerprintInstructionDefinition(ReflectSouth),
            ['L'] = new FingerprintInstructionDefinition(Throw),
            ['N'] = new FingerprintInstructionDefinition(Semantics),
            ['O'] = new FingerprintInstructionDefinition(PositionDelta),
            ['P'] = new FingerprintInstructionDefinition(RandomOps),
            ['Q'] = new FingerprintInstructionDefinition(StackSpace),
            ['R'] = new FingerprintInstructionDefinition(ModesToggle),
        };

    static ValueTask Core(IFungeExecutionContext ctx)
    {
        ctx.Push(42);
        var peeked = ctx.Peek();
        var popped = ctx.Pop();
        ctx.Push(peeked + popped - 42);
        if (ctx is IFungeStackContext stack)
            _ = stack.StackDepth;
        if (ctx is IFungeInstructionPointerContext ip)
            _ = ip.InstructionPointerId;
        return default;
    }

    static async ValueTask Input(
        IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeInputContext input)
            return;
        _ = await input.ReadCharAsync(cancellationToken);
        _ = await input.ReadLineAsync(cancellationToken);
        var first = await input.ReadIntAsync(cancellationToken);
        var second = await input.ReadIntAsync(cancellationToken);
        var third = await input.ReadIntAsync(cancellationToken);
        ctx.Push(first + second + third);
    }

    static async ValueTask Output(
        IFungeExecutionContext ctx, CancellationToken cancellationToken)
    {
        if (ctx is not IFungeOutputContext output)
            return;
        await output.WriteStringAsync("X", cancellationToken);
        await output.WriteLineAsync("Y", cancellationToken);
        await output.WriteCharAsync('Z', cancellationToken);
        await output.WriteIntAsync(42, cancellationToken);
    }

    static async ValueTask Delay(IFungeExecutionContext ctx)
    {
        await Task.Delay(100);
        if (ctx is IFungePositionContext position)
        {
            var (x, y, z) = position.Position;
            position.Position = (x + 1, y, z);
            position.SuppressAdvance();
        }
    }

    static void SetModes(IFungeExecutionContext ctx, bool hover = false, bool invert = false, bool queue = false, bool switchMode = false)
    {
        if (ctx is IFungeModeContext modes)
        {
            modes.HoverMode = hover;
            modes.InvertMode = invert;
            modes.QueueMode = queue;
            modes.SwitchMode = switchMode;
        }
    }

    static ValueTask QueueOn(IFungeExecutionContext ctx)
    {
        SetModes(ctx, queue: true);
        ctx.Push(1);
        ctx.Push(2);
        _ = ctx.Peek();
        _ = ctx.Pop();
        _ = ctx.Pop();
        return default;
    }

    static ValueTask ReseedOne(IFungeExecutionContext ctx)
    {
        if (ctx is IFungeRandomContext random)
            random.Reseed(1);
        return default;
    }

    static ValueTask ReflectSouth(IFungeExecutionContext ctx)
    {
        ctx.Reflect();
        if (ctx is IFungePositionContext position)
        {
            var (x, y, z) = position.Position;
            position.Position = (x, y + 1, z);
            position.SuppressAdvance();
        }
        return default;
    }

    static async ValueTask Throw(IFungeExecutionContext ctx)
    {
        _ = ctx;
        await Task.Yield();
        throw new InvalidOperationException("probe fingerprint failure");
    }

    static ValueTask Semantics(IFungeExecutionContext ctx)
    {
        if (ctx is IFungeSemanticsContext semantics)
        {
            _ = semantics.PeekSemantic('Y');
            _ = semantics.PopSemantic('Y');
            semantics.PushSemantic('Z', new FingerprintInstructionDefinition(static inner =>
            {
                inner.Push(99);
                return default;
            }));
            _ = semantics.PeekSemantic('Z');
            var popped = semantics.PopSemantic('Z');
            if (popped is not null)
                semantics.PushSemantic('Z', popped.Value);
        }
        return default;
    }

    static ValueTask PositionDelta(IFungeExecutionContext ctx)
    {
        if (ctx is IFungePositionContext position)
        {
            var current = position.Position;
            position.Position = current;
            var delta = position.Delta;
            position.Delta = delta;
        }
        return default;
    }

    static ValueTask RandomOps(IFungeExecutionContext ctx)
    {
        if (ctx is IFungeRandomContext random)
        {
            try
            {
                _ = random.NextUInt32(0);
            }
            catch (ArgumentOutOfRangeException)
            {
                // Expected: a zero bound is rejected.
            }
            random.Reseed(7);
            ctx.Push((int)random.NextUInt32(6));
            _ = random.NextSingle();
            random.Reseed();
        }
        return default;
    }

    static ValueTask StackSpace(IFungeExecutionContext ctx)
    {
        if (ctx is IFungeVectorContext vector)
        {
            ctx.Push(1);
            ctx.Push(2);
            ctx.Push(3);
            var (x, y, z) = vector.PopVector();
            vector.PushVector(x, y, z);
            _ = ctx.Pop();
            _ = ctx.Pop();
            _ = ctx.Pop();
        }
        if (ctx is IFungeSpaceContext space)
        {
            _ = space.Dimensions;
            space.SetCell(50, 50, 0, 'A');
            ctx.Push(space.GetCell(50, 50, 0));
            space.SetCell(50, 50, 0, ' ');
        }
        if (ctx is IFungeStorageOffsetContext offset)
            _ = offset.StorageOffset;
        return default;
    }

    static ValueTask ModesToggle(IFungeExecutionContext ctx)
    {
        if (ctx is IFungeModeContext modes)
        {
            modes.HoverMode = true;
            modes.InvertMode = true;
            modes.QueueMode = true;
            modes.SwitchMode = true;
            _ = modes.HoverMode;
            _ = modes.InvertMode;
            _ = modes.QueueMode;
            _ = modes.SwitchMode;
            modes.HoverMode = false;
            modes.InvertMode = false;
            modes.QueueMode = false;
            modes.SwitchMode = false;
        }
        return default;
    }
}

/// <summary>
/// Fingerprint "LIFE" that only records lifecycle notifications in
/// static counters the probe tests can observe.
/// </summary>
public sealed class LifecycleFingerprint : IFingerprint, IFungeInstructionPointerLifecycle
{
    static int clonedCount;
    static int terminatedCount;

    public static int ClonedCount => Volatile.Read(ref clonedCount);

    public static int TerminatedCount => Volatile.Read(ref terminatedCount);

    public int Handprint => FingerprintHandprint.Compute("LIFE");

    public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions { get; } =
        new Dictionary<char, FingerprintInstructionDefinition>();

    public void OnInstructionPointerCloned(int parentInstructionPointerId, int childInstructionPointerId)
        => Interlocked.Increment(ref clonedCount);

    public void OnInstructionPointerTerminated(int instructionPointerId)
        => Interlocked.Increment(ref terminatedCount);
}
