using Esolang.Funge.Fingerprints.Base;
using Esolang.Processor;
using static Esolang.Processor.IOEvent;

namespace Esolang.Funge.Processor.Tests;

/// <summary>
/// Tests for step counting, step events, the step limit, and the
/// input-waiting observation on <see cref="FungeContext"/>.
/// </summary>
public class FungeStepEventTests
{
    sealed class CollectResult
    {
        public List<IOEvent> Events { get; } = [];
        public List<FungeStepInfo> CompletedSteps { get; } = [];
        public string Output { get; set; } = string.Empty;
    }

    static async Task<CollectResult> Collect(
        FungeContext context,
        bool emitStepEvents = true,
        string? input = null,
        CancellationToken cancellationToken = default)
    {
        var result = new CollectResult();
        var output = new StringWriter();
        var reader = input is null ? TextReader.Null : new StringReader(input);
        var proc = new FungeProcessor(context);
        await foreach (var ev in proc.RunAsyncEnumerable(emitStepEvents, cancellationToken))
        {
            result.Events.Add(ev);
            switch (ev)
            {
                case OutputCharEvent oce: output.Write(oce.Output); break;
                case OutputIntEvent oie: output.Write(oie.Output); break;
                case OutputStringEvent ose: output.Write(ose.Output); break;
                case OutputLineEvent ole: output.WriteLine(ole.Output); break;
                case InputCharEvent ice:
                    var c = reader.Read();
                    if (c != -1) ice.Write((char)c);
                    break;
                case InputIntEvent iie:
                    var line = reader.ReadLine();
                    if (int.TryParse(line, out var val)) iie.Write(val);
                    break;
                case InputLineEvent ile:
                    var line2 = reader.ReadLine();
                    if (line2 is not null) ile.Write(line2);
                    break;
                case StepEvent:
                    result.CompletedSteps.Add(context.LastStep!.Value);
                    break;
            }
        }
        result.Output = output.ToString();
        return result;
    }

    static FungeContext Context(string source, FungeProcessorOptions? options = null, long? maxSteps = null)
        => new(Parser.FungeParser.Parse(source), options) { MaxSteps = maxSteps };

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Context_ValidationAndDefaults(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        await Assert.That(() => new FungeContext(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => new FungeProcessor((FungeContext)null!)).Throws<ArgumentNullException>();
        await Assert.That(() => Context("@", maxSteps: 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Context("@", maxSteps: -1)).Throws<ArgumentOutOfRangeException>();

        var context = Context("@");
        await Assert.That(context.Options).IsNotNull();
        await Assert.That(context.MaxSteps).IsNull();
        await Assert.That(context.Steps).IsEqualTo(0);
        await Assert.That(context.LastStep).IsNull();
        await Assert.That(context.WaitingForInput.Count).IsEqualTo(0);
        await Assert.That(context.ExitCode).IsEqualTo(0);

        var proc = new FungeProcessor(context);
        await Assert.That(proc.Context).IsSameReferenceAs(context);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task StepEvents_AfterIoAndBeforeEnd(CancellationToken CancellationToken)
    {
        var context = Context("12+.@");
        var result = await Collect(context, cancellationToken: CancellationToken);

        await Assert.That(result.Output).IsEqualTo("3 ");
        await Assert.That(context.Steps).IsEqualTo(5);
        await Assert.That(context.ExitCode).IsEqualTo(0);
        var stepNumbers = result.Events.OfType<StepEvent>().Select(static e => e.Steps).ToArray();
        await Assert.That(string.Join(',', stepNumbers)).IsEqualTo("1,2,3,4,5");
        // The output events of the '.' step precede its step event, and
        // the end event is last.
        var eventTypes = result.Events.Select(static e => e.GetType().Name).ToArray();
        await Assert.That(string.Join(',', eventTypes)).IsEqualTo(
            "StepEvent,StepEvent,StepEvent,OutputIntEvent,OutputCharEvent,StepEvent,StepEvent,EndEvent");
        await Assert.That(new string([.. result.CompletedSteps.Select(static s => (char)s.Cell)])).IsEqualTo("12+.@");
        await Assert.That(context.LastStep!.Value.Cell).IsEqualTo('@');
        await Assert.That(context.LastStep.Value.Position.X).IsEqualTo(4);
        await Assert.That(context.LastStep.Value.Descriptor).IsNull();
        await Assert.That(context.LastStep.Value.MayWaitForInput).IsFalse();
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task StepEvents_NotEmittedByDefault_ButStepsCounted(CancellationToken CancellationToken)
    {
        var context = Context("7q");
        var result = await Collect(context, emitStepEvents: false, cancellationToken: CancellationToken);

        await Assert.That(result.Events.OfType<StepEvent>().Count()).IsEqualTo(0);
        await Assert.That(context.Steps).IsEqualTo(2);
        await Assert.That(context.ExitCode).IsEqualTo(7);
        await Assert.That(context.LastStep!.Value.Cell).IsEqualTo('q');
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task LegacyConstructor_ExposesContextResults(CancellationToken CancellationToken)
    {
        var proc = new FungeProcessor(Parser.FungeParser.Parse("@@", CancellationToken));
        await foreach (var _ in proc.RunAsyncEnumerable(cancellationToken: CancellationToken))
        {
        }
        await Assert.That(proc.Context.Steps).IsEqualTo(1);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task MaxSteps_StopsBeforeExceedingStepOutput(CancellationToken CancellationToken)
    {
        var context = Context("1.1.1.@", maxSteps: 3);
        var output = new StringWriter();
        var proc = new FungeProcessor(context);
        var exception = await Assert.ThrowsAsync<FungeStepLimitException>(async () =>
        {
            await foreach (var ev in proc.RunAsyncEnumerable(cancellationToken: CancellationToken))
            {
                if (ev is OutputIntEvent oie) output.Write(oie.Output);
                if (ev is OutputCharEvent oce) output.Write(oce.Output);
            }
        });

        await Assert.That(exception!.Limit).IsEqualTo(3);
        await Assert.That(output.ToString()).IsEqualTo("1 ");
        await Assert.That(context.Steps).IsEqualTo(3);
        await Assert.That(context.LastStep!.Value.Cell).IsEqualTo('1');
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Iterate_OperandExecutionsCountAsSteps(CancellationToken CancellationToken)
    {
        var context = Context("3k1.@", maxSteps: 100);
        var result = await Collect(context, cancellationToken: CancellationToken);

        await Assert.That(result.Output).IsEqualTo("1 ");
        // 3, k, operand 1 x3, 1, ., @
        await Assert.That(context.Steps).IsEqualTo(8);
        var stepNumbers = result.Events.OfType<StepEvent>().Select(static e => e.Steps).ToArray();
        await Assert.That(string.Join(',', stepNumbers)).IsEqualTo("1,2,3,4,5,6,7,8");
        await Assert.That(new string([.. result.CompletedSteps.Select(static s => (char)s.Cell)])).IsEqualTo("3111k1.@");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Iterate_StepLimitInsideNestedIteration_StepsBelowLimit(CancellationToken CancellationToken)
    {
        var context = Context("3k1@", maxSteps: 4);
        var proc = new FungeProcessor(context);
        await Assert.ThrowsAsync<FungeStepLimitException>(async () =>
        {
            await foreach (var _ in proc.RunAsyncEnumerable(cancellationToken: CancellationToken))
            {
            }
        });

        // Started: 3, k, operand, operand; the third operand would exceed
        // the limit, and the enclosing k never completes.
        await Assert.That(context.Steps).IsEqualTo(3);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Split_StepsTotalOverAllInstructionPointers(CancellationToken CancellationToken)
    {
        var context = Context("t@");
        var result = await Collect(context, cancellationToken: CancellationToken);

        await Assert.That(context.Steps).IsEqualTo(3);
        await Assert.That(string.Join(',', result.CompletedSteps.Select(static s => s.InstructionPointerId))).IsEqualTo("0,0,1");
        await Assert.That(new string([.. result.CompletedSteps.Select(static s => (char)s.Cell)])).IsEqualTo("t@@");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CoreInput_WaitingPublishedBeforeInputEvent(CancellationToken CancellationToken)
    {
        var context = Context("~,@");
        IReadOnlyList<FungeStepInfo>? waitingAtInput = null;
        var proc = new FungeProcessor(context);
        await foreach (var ev in proc.RunAsyncEnumerable(cancellationToken: CancellationToken))
        {
            if (ev is InputCharEvent ice)
            {
                waitingAtInput = context.WaitingForInput;
                ice.Write('Z');
            }
        }

        await Assert.That(waitingAtInput).IsNotNull();
        await Assert.That(waitingAtInput!.Count).IsEqualTo(1);
        await Assert.That(waitingAtInput[0].Cell).IsEqualTo('~');
        await Assert.That(waitingAtInput[0].MayWaitForInput).IsTrue();
        await Assert.That(waitingAtInput[0].Descriptor).IsNull();
        await Assert.That(context.WaitingForInput.Count).IsEqualTo(0);
        await Assert.That(context.Steps).IsEqualTo(3);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task StringMode_InputCharIsNotWaiting(CancellationToken CancellationToken)
    {
        var context = Context("\"&\",@");
        var result = await Collect(context, cancellationToken: CancellationToken);

        await Assert.That(result.Output).IsEqualTo("&");
        var ampStep = result.CompletedSteps.Single(static s => s.Cell == '&');
        await Assert.That(ampStep.MayWaitForInput).IsFalse();
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task FingerprintInput_WaitingFromDescriptorBeforeDispatch(CancellationToken CancellationToken)
    {
        var options = new FungeProcessorOptions { Fingerprints = [new BaseFingerprint()] };
        var context = Context("\"ESAB\"4(2I.@", options);
        IReadOnlyList<FungeStepInfo>? waitingAtInput = null;
        var proc = new FungeProcessor(context);
        var output = new StringWriter();
        await foreach (var ev in proc.RunAsyncEnumerable(cancellationToken: CancellationToken))
        {
            switch (ev)
            {
                case InputLineEvent ile:
                    waitingAtInput = context.WaitingForInput;
                    ile.Write("101");
                    break;
                case OutputIntEvent oie: output.Write(oie.Output); break;
                case OutputCharEvent oce: output.Write(oce.Output); break;
            }
        }

        await Assert.That(output.ToString()).IsEqualTo("5 ");
        await Assert.That(waitingAtInput).IsNotNull();
        await Assert.That(waitingAtInput!.Count).IsEqualTo(1);
        await Assert.That(waitingAtInput[0].Cell).IsEqualTo('I');
        await Assert.That(waitingAtInput[0].Position.X).IsEqualTo(9);
        await Assert.That(waitingAtInput[0].MayWaitForInput).IsTrue();
        await Assert.That(waitingAtInput[0].Descriptor).IsNotNull();
        await Assert.That(waitingAtInput[0].Descriptor!.MayWaitForInput).IsTrue();
        await Assert.That(context.WaitingForInput.Count).IsEqualTo(0);
        // " E S A B " 4 ( 2 I . @ — the fingerprint call is one step.
        await Assert.That(context.Steps).IsEqualTo(12);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task FingerprintInput_DisabledInputContext_DoesNotWait(CancellationToken CancellationToken)
    {
        var options = new FungeProcessorOptions
        {
            Fingerprints = [new BaseFingerprint()],
            EnableInput = false,
        };
        var context = Context("\"ESAB\"4(2#@I1q", options);
        var result = await Collect(context, cancellationToken: CancellationToken);

        var inputStep = result.CompletedSteps.Single(static s => s.Descriptor is not null);
        await Assert.That(inputStep.Descriptor).IsNotNull();
        await Assert.That(inputStep.MayWaitForInput).IsFalse();
        await Assert.That(context.WaitingForInput.Count).IsEqualTo(0);
    }

    sealed class UnknownDescriptorFingerprint(Action capture) : IFingerprint
    {
        public int Handprint => FingerprintHandprint.Compute("TEST");
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions { get; } =
            new Dictionary<char, FingerprintInstructionDefinition>
            {
                // No descriptor: conservative Unknown, assumed to wait.
                ['A'] = new FingerprintInstructionDefinition(ctx =>
                {
                    capture();
                    ctx.Push(7);
                    return default;
                }),
            };
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task UnknownDescriptor_WaitingPublishedBeforeHandlerRuns(CancellationToken CancellationToken)
    {
        IReadOnlyList<FungeStepInfo>? waitingInHandler = null;
        FungeContext context = null!;
        var fingerprint = new UnknownDescriptorFingerprint(
            () => waitingInHandler = context.WaitingForInput);
        context = Context(
            "\"TSET\"4(A.@",
            new FungeProcessorOptions { Fingerprints = [fingerprint] });

        var result = await Collect(context, cancellationToken: CancellationToken);

        await Assert.That(result.Output).IsEqualTo("7 ");
        await Assert.That(waitingInHandler).IsNotNull();
        await Assert.That(waitingInHandler!.Count).IsEqualTo(1);
        await Assert.That(waitingInHandler[0].Cell).IsEqualTo('A');
        await Assert.That(waitingInHandler[0].Descriptor!.IsUnknown).IsTrue();
        await Assert.That(context.WaitingForInput.Count).IsEqualTo(0);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task UnloadedFingerprintLetter_ReflectsWithoutDescriptor(CancellationToken CancellationToken)
    {
        var context = Context("A@");
        var result = await Collect(context, cancellationToken: CancellationToken);

        await Assert.That(context.Steps).IsEqualTo(2);
        await Assert.That(result.CompletedSteps[0].Cell).IsEqualTo('A');
        await Assert.That(result.CompletedSteps[0].Descriptor).IsNull();
        await Assert.That(result.CompletedSteps[0].MayWaitForInput).IsFalse();
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task ConcurrentRunOnSameContext_IsRejected(CancellationToken CancellationToken)
    {
        var context = Context("1.@");
        var proc = new FungeProcessor(context);
        var first = proc.RunAsyncEnumerable(cancellationToken: CancellationToken)
            .GetAsyncEnumerator(CancellationToken);
        try
        {
            // First event is the '.' output; the run is in progress.
            await Assert.That(await first.MoveNextAsync()).IsTrue();
            await Assert.That(first.Current).IsTypeOf<OutputIntEvent>();

            var second = proc.RunAsyncEnumerable(cancellationToken: CancellationToken)
                .GetAsyncEnumerator(CancellationToken);
            try
            {
                await Assert.ThrowsAsync<InvalidOperationException>(
                    async () => await second.MoveNextAsync());
            }
            finally
            {
                await second.DisposeAsync();
            }
        }
        finally
        {
            await first.DisposeAsync();
        }

        // The guard is released on dispose, and results reset per run.
        var result = await Collect(context, cancellationToken: CancellationToken);
        await Assert.That(result.Output).IsEqualTo("1 ");
        await Assert.That(context.Steps).IsEqualTo(3);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task ThrowingStep_IsNotCounted(CancellationToken CancellationToken)
    {
        var options = new FungeProcessorOptions { EnableSystemExecution = false };
        var context = Context("0\"x\"=@", options);
        var proc = new FungeProcessor(context);
        await Assert.ThrowsAsync<FungeInstructionDisabledException>(async () =>
        {
            await foreach (var _ in proc.RunAsyncEnumerable(cancellationToken: CancellationToken))
            {
            }
        });

        // 0 " x " completed; the gated = step did not.
        await Assert.That(context.Steps).IsEqualTo(4);
        await Assert.That(context.LastStep!.Value.Cell).IsEqualTo('"');
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task Cancellation_YieldsEndAndCountsCompletedSteps(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        using var cancellation = new CancellationTokenSource();
        var context = Context("~@");
        var proc = new FungeProcessor(context);
        var events = new List<IOEvent>();
        await foreach (var ev in proc.RunAsyncEnumerable(cancellationToken: cancellation.Token))
        {
            events.Add(ev);
            if (ev is InputCharEvent)
                await cancellation.CancelAsync();
        }

        await Assert.That(events[^1]).IsTypeOf<EndEvent>();
        await Assert.That(context.Steps).IsEqualTo(1);
        await Assert.That(context.WaitingForInput.Count).IsEqualTo(0);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CancellationDuringK_StopsIteration(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        using var cancellation = new CancellationTokenSource();
        // 1 3 k . @: k repeats . three times. Cancelling at the first
        // operand output must stop the iteration at once: the remaining
        // operand steps do not run and k itself does not complete.
        var context = Context("13k.@");
        var proc = new FungeProcessor(context);
        var events = new List<IOEvent>();
        await foreach (var ev in proc.RunAsyncEnumerable(cancellationToken: cancellation.Token))
        {
            events.Add(ev);
            if (ev is OutputIntEvent)
                await cancellation.CancelAsync();
        }

        await Assert.That(events.Count(static ev => ev is OutputIntEvent)).IsEqualTo(1);
        await Assert.That(events[^1]).IsTypeOf<EndEvent>();
        // 1, 3, and the first . operand completed; k did not.
        await Assert.That(context.Steps).IsEqualTo(3);
        await Assert.That(context.LastStep!.Value.Cell).IsEqualTo('.');
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task StringModeWhitespaceRun_CountsAsOneStep(CancellationToken CancellationToken)
    {
        // " a <space><space> b " @: the whitespace run collapses
        // SGML-style into one step.
        var context = Context("\"a  b\"@");
        var result = await Collect(context, cancellationToken: CancellationToken);

        await Assert.That(context.Steps).IsEqualTo(6);
        await Assert.That(string.Join(',', result.CompletedSteps.Select(static s => (char)s.Cell)))
            .IsEqualTo("\",a, ,b,\",@");
    }
}
