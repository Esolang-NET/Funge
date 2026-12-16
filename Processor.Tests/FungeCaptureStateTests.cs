using Esolang.Funge.Fingerprints.Base;
using Esolang.Funge.Fingerprints.Mode;
using Esolang.Funge.Parser;
using static Esolang.Processor.IOEvent;

namespace Esolang.Funge.Processor.Tests;

/// <summary>
/// Tests for the step-boundary state snapshot
/// (<see cref="FungeContext.CaptureState"/>).
/// </summary>
public class FungeCaptureStateTests
{
    static FungeContext Context(string source, FungeProcessorOptions? options = null)
        => new(FungeParser.Parse(source), options);

    static string Stacks(FungeInstructionPointerSnapshot ip)
        => string.Join(";", ip.StackStack.Select(static stack => string.Join(",", stack)));

    static string Changes(FungeStateSnapshot snapshot)
        => string.Join(";", snapshot.SpaceChanges.Select(static change => $"{change.Position}={change.Cell}"));

    // Runs to the end, capturing the default snapshot at every step event.
    static async Task<List<FungeStateSnapshot>> CaptureAtEachStep(
        FungeContext context,
        CancellationToken cancellationToken)
    {
        var snapshots = new List<FungeStateSnapshot>();
        var proc = new FungeProcessor(context);
        await foreach (var ev in proc.RunAsyncEnumerable(emitStepEvents: true, cancellationToken))
        {
            if (ev is StepEvent)
                snapshots.Add(context.CaptureState());
        }
        return snapshots;
    }

    static async Task RunToEnd(
        FungeContext context,
        bool emitStepEvents,
        CancellationToken cancellationToken)
    {
        var proc = new FungeProcessor(context);
        await foreach (var _ in proc.RunAsyncEnumerable(emitStepEvents, cancellationToken))
        {
        }
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureState_BeforeFirstRun_InitialState(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var context = Context("12@");

        var snapshot = context.CaptureState();

        await Assert.That(snapshot.LastStep).IsNull();
        await Assert.That(snapshot.InstructionPointerCount).IsEqualTo(1);
        await Assert.That(snapshot.InstructionPointers.Count).IsEqualTo(1);
        var ip = snapshot.InstructionPointers[0];
        await Assert.That(ip.Id).IsEqualTo(0);
        await Assert.That(ip.Position).IsEqualTo(new FungeVector(0, 0, 0));
        await Assert.That(ip.Delta).IsEqualTo(FungeVector.East);
        await Assert.That(ip.Offset).IsEqualTo(new FungeVector(0, 0, 0));
        await Assert.That(ip.StringMode).IsFalse();
        await Assert.That(ip.IsStopped).IsFalse();
        await Assert.That(ip.Modes.Count).IsEqualTo(0);
        await Assert.That(Stacks(ip)).IsEqualTo(string.Empty);
        await Assert.That(ip.StackStack.Count).IsEqualTo(1);
        await Assert.That(string.Join(",", ip.StackDepths)).IsEqualTo("0");
        await Assert.That(ip.StackCount).IsEqualTo(1);
        await Assert.That(ip.StackTruncated).IsFalse();
        await Assert.That(ip.Semantics.Count).IsEqualTo(0);
        await Assert.That(snapshot.SpaceChanges.Count).IsEqualTo(0);
        await Assert.That(snapshot.SpaceChangeCount).IsEqualTo(0);
        await Assert.That(snapshot.WaitingForInput.Count).IsEqualTo(0);

        // Zero limits: the counts still report the totals.
        var noIps = context.CaptureState(maxInstructionPointers: 0);
        await Assert.That(noIps.InstructionPointers.Count).IsEqualTo(0);
        await Assert.That(noIps.InstructionPointerCount).IsEqualTo(1);

        // A stack limit of 0 omits the (empty) stack itself: truncated.
        var noStacks = context.CaptureState(maxStacksPerInstructionPointer: 0);
        await Assert.That(noStacks.InstructionPointers[0].StackStack.Count).IsEqualTo(0);
        await Assert.That(noStacks.InstructionPointers[0].StackDepths.Count).IsEqualTo(0);
        await Assert.That(noStacks.InstructionPointers[0].StackCount).IsEqualTo(1);
        await Assert.That(noStacks.InstructionPointers[0].StackTruncated).IsTrue();

        // An element limit of 0 omits nothing from an empty stack.
        var noElements = context.CaptureState(maxStackElementsPerStack: 0);
        await Assert.That(noElements.InstructionPointers[0].StackStack.Count).IsEqualTo(1);
        await Assert.That(noElements.InstructionPointers[0].StackStack[0].Count).IsEqualTo(0);
        await Assert.That(noElements.InstructionPointers[0].StackTruncated).IsFalse();

        var noChanges = context.CaptureState(maxSpaceChanges: 0);
        await Assert.That(noChanges.SpaceChanges.Count).IsEqualTo(0);
        await Assert.That(noChanges.SpaceChangeCount).IsEqualTo(0);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureState_NegativeLimits_Throw(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var context = Context("@");
        await Assert.That(() => context.CaptureState(maxInstructionPointers: -1))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => context.CaptureState(maxStacksPerInstructionPointer: -1))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => context.CaptureState(maxStackElementsPerStack: -1))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => context.CaptureState(maxSpaceChanges: -1))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureState_AtStepBoundaries_PositionStackAndLastStep(CancellationToken CancellationToken)
    {
        var context = Context("123@");
        var snapshots = await CaptureAtEachStep(context, CancellationToken);

        await Assert.That(snapshots.Count).IsEqualTo(4);
        await Assert.That(string.Join(",", snapshots.Select(static s => (char)s.LastStep!.Value.Cell)))
            .IsEqualTo("1,2,3,@");
        // Position is where the completed step executed, before advancing.
        await Assert.That(string.Join(",", snapshots.Select(static s => s.InstructionPointers[0].Position.X)))
            .IsEqualTo("0,1,2,3");
        await Assert.That(string.Join("|", snapshots.Select(static s => Stacks(s.InstructionPointers[0]))))
            .IsEqualTo("1|1,2|1,2,3|1,2,3");
        await Assert.That(snapshots[2].InstructionPointers[0].IsStopped).IsFalse();
        // The @ step still shows the IP, stopped; afterwards it is gone.
        await Assert.That(snapshots[3].InstructionPointers[0].IsStopped).IsTrue();

        var after = context.CaptureState();
        await Assert.That(after.InstructionPointerCount).IsEqualTo(0);
        await Assert.That(after.InstructionPointers.Count).IsEqualTo(0);
        await Assert.That(after.LastStep!.Value.Cell).IsEqualTo('@');
        await Assert.That(after.SpaceChangeCount).IsEqualTo(0);
        // Earlier snapshots are copies, unaffected by later execution.
        await Assert.That(Stacks(snapshots[0].InstructionPointers[0])).IsEqualTo("1");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureState_DirectionChange_ShowsNewDelta(CancellationToken CancellationToken)
    {
        var context = Context("v\n@");
        var snapshots = await CaptureAtEachStep(context, CancellationToken);

        await Assert.That(snapshots[0].InstructionPointers[0].Delta).IsEqualTo(FungeVector.South);
        await Assert.That(snapshots[0].InstructionPointers[0].Position).IsEqualTo(new FungeVector(0, 0, 0));
        await Assert.That(snapshots[1].InstructionPointers[0].Position).IsEqualTo(new FungeVector(0, 1, 0));
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureState_AtInputEvent_WaitingStepVisible(CancellationToken CancellationToken)
    {
        var context = Context("~,@");
        FungeStateSnapshot? atInput = null;
        var proc = new FungeProcessor(context);
        await foreach (var ev in proc.RunAsyncEnumerable(emitStepEvents: true, cancellationToken: CancellationToken))
        {
            if (ev is InputCharEvent ice)
            {
                atInput = context.CaptureState();
                ice.Write('Z');
            }
        }

        await Assert.That(atInput).IsNotNull();
        await Assert.That(atInput!.LastStep).IsNull();
        await Assert.That(atInput.WaitingForInput.Count).IsEqualTo(1);
        await Assert.That(atInput.WaitingForInput[0].Cell).IsEqualTo('~');
        await Assert.That(atInput.InstructionPointers[0].Position).IsEqualTo(new FungeVector(0, 0, 0));
        await Assert.That(Stacks(atInput.InstructionPointers[0])).IsEqualTo(string.Empty);
        await Assert.That(context.CaptureState().WaitingForInput.Count).IsEqualTo(0);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureState_AtOutputEvent_PopAlreadyApplied(CancellationToken CancellationToken)
    {
        // The '.' step has not completed at its output event, but the
        // value it popped is already gone from the stack.
        var context = Context("1.@");
        FungeStateSnapshot? atOutput = null;
        var proc = new FungeProcessor(context);
        await foreach (var ev in proc.RunAsyncEnumerable(emitStepEvents: true, cancellationToken: CancellationToken))
        {
            if (ev is OutputIntEvent)
                atOutput = context.CaptureState();
        }

        await Assert.That(atOutput).IsNotNull();
        await Assert.That(atOutput!.LastStep!.Value.Cell).IsEqualTo('1');
        await Assert.That(Stacks(atOutput.InstructionPointers[0])).IsEqualTo(string.Empty);
        await Assert.That(atOutput.InstructionPointers[0].Position.X).IsEqualTo(1);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureState_SpaceChanges_AddChangeDeleteSortedAndTruncated(CancellationToken CancellationToken)
    {
        // p writes: 7 at (9,2,0) [added], 8 at (0,1,0) [X changed],
        // 32 at (1,1,0) [Y deleted], 9 at (0,0,1) [added].
        var context = Context("7920p8010p84*110p9001p@\nXY");
        await RunToEnd(context, emitStepEvents: true, CancellationToken);

        var snapshot = context.CaptureState();
        await Assert.That(snapshot.SpaceChangeCount).IsEqualTo(4);
        // Sorted by Z, then Y, then X: the z=1 change comes last.
        await Assert.That(Changes(snapshot))
            .IsEqualTo("(0, 1, 0)=8;(1, 1, 0)=32;(9, 2, 0)=7;(0, 0, 1)=9");

        var truncated = context.CaptureState(maxSpaceChanges: 2);
        await Assert.That(Changes(truncated)).IsEqualTo("(0, 1, 0)=8;(1, 1, 0)=32");
        await Assert.That(truncated.SpaceChangeCount).IsEqualTo(4);

        var none = context.CaptureState(maxSpaceChanges: 0);
        await Assert.That(none.SpaceChanges.Count).IsEqualTo(0);
        await Assert.That(none.SpaceChangeCount).IsEqualTo(4);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureState_SpaceChanges_WithoutStepEvents_EmptyAndClearsPrevious(CancellationToken CancellationToken)
    {
        var context = Context("7920p@");
        await RunToEnd(context, emitStepEvents: true, CancellationToken);
        await Assert.That(context.CaptureState().SpaceChangeCount).IsEqualTo(1);
        await Assert.That(Changes(context.CaptureState())).IsEqualTo("(9, 2, 0)=7");

        // A run without step events records no starting cells and clears
        // the earlier recording, even though it rewrites the space
        // (the value written changes from 7 to 8 here).
        context.Space[new FungeVector(0, 0, 0)] = '8';
        await RunToEnd(context, emitStepEvents: false, CancellationToken);
        await Assert.That(context.Space[new FungeVector(9, 2, 0)]).IsEqualTo(8);
        var snapshot = context.CaptureState();
        await Assert.That(snapshot.SpaceChanges.Count).IsEqualTo(0);
        await Assert.That(snapshot.SpaceChangeCount).IsEqualTo(0);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureState_InstructionPointerLimit_Split(CancellationToken CancellationToken)
    {
        var context = Context("t@");
        FungeStateSnapshot? full = null;
        FungeStateSnapshot? limited = null;
        FungeStateSnapshot? none = null;
        var proc = new FungeProcessor(context);
        await foreach (var ev in proc.RunAsyncEnumerable(emitStepEvents: true, cancellationToken: CancellationToken))
        {
            if (ev is StepEvent && full is null)
            {
                full = context.CaptureState();
                limited = context.CaptureState(maxInstructionPointers: 1);
                none = context.CaptureState(maxInstructionPointers: 0);
            }
        }

        // Execution order: parent first, then the split child, which
        // already advanced West from the t cell (wrapping to x=1).
        await Assert.That(full!.InstructionPointerCount).IsEqualTo(2);
        await Assert.That(string.Join(",", full.InstructionPointers.Select(static ip => ip.Id))).IsEqualTo("0,1");
        await Assert.That(full.InstructionPointers[0].Position).IsEqualTo(new FungeVector(0, 0, 0));
        await Assert.That(full.InstructionPointers[0].Delta).IsEqualTo(FungeVector.East);
        await Assert.That(full.InstructionPointers[1].Position).IsEqualTo(new FungeVector(1, 0, 0));
        await Assert.That(full.InstructionPointers[1].Delta).IsEqualTo(FungeVector.West);

        await Assert.That(limited!.InstructionPointers.Count).IsEqualTo(1);
        await Assert.That(limited.InstructionPointers[0].Id).IsEqualTo(0);
        await Assert.That(limited.InstructionPointerCount).IsEqualTo(2);

        await Assert.That(none!.InstructionPointers.Count).IsEqualTo(0);
        await Assert.That(none.InstructionPointerCount).IsEqualTo(2);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureState_StackStackOrderAndLimits(CancellationToken CancellationToken)
    {
        // 12, begin block (offset pushed), 34, begin block moving the 4,
        // then 56 on the new TOSS.
        var context = Context("120{341{56@");
        var captures = new Dictionary<string, FungeStateSnapshot>();
        var proc = new FungeProcessor(context);
        await foreach (var ev in proc.RunAsyncEnumerable(emitStepEvents: true, cancellationToken: CancellationToken))
        {
            if (ev is StepEvent && context.LastStep!.Value.Cell == '@')
            {
                captures["full"] = context.CaptureState();
                captures["stacks2"] = context.CaptureState(maxStacksPerInstructionPointer: 2);
                captures["stacks0"] = context.CaptureState(maxStacksPerInstructionPointer: 0);
                captures["elements2"] = context.CaptureState(maxStackElementsPerStack: 2);
                captures["elements0"] = context.CaptureState(maxStackElementsPerStack: 0);
                captures["topOnly"] = context.CaptureState(
                    maxStacksPerInstructionPointer: 1, maxStackElementsPerStack: 10);
            }
        }

        // Bottom stack first, each stack bottom element first. The two
        // lower stacks end with the storage offsets { pushed.
        var full = captures["full"].InstructionPointers[0];
        await Assert.That(Stacks(full)).IsEqualTo("1,2,0,0,0;3,4,0,0;4,5,6");
        await Assert.That(string.Join(",", full.StackDepths)).IsEqualTo("5,4,3");
        await Assert.That(full.StackCount).IsEqualTo(3);
        await Assert.That(full.StackTruncated).IsFalse();
        await Assert.That(full.Offset).IsEqualTo(new FungeVector(8, 0, 0));

        // The topmost stacks are kept.
        var stacks2 = captures["stacks2"].InstructionPointers[0];
        await Assert.That(Stacks(stacks2)).IsEqualTo("3,4,0,0;4,5,6");
        await Assert.That(string.Join(",", stacks2.StackDepths)).IsEqualTo("4,3");
        await Assert.That(stacks2.StackCount).IsEqualTo(3);
        await Assert.That(stacks2.StackTruncated).IsTrue();

        var stacks0 = captures["stacks0"].InstructionPointers[0];
        await Assert.That(stacks0.StackStack.Count).IsEqualTo(0);
        await Assert.That(stacks0.StackDepths.Count).IsEqualTo(0);
        await Assert.That(stacks0.StackCount).IsEqualTo(3);
        await Assert.That(stacks0.StackTruncated).IsTrue();

        // The topmost elements of each stack are kept; depths are full.
        var elements2 = captures["elements2"].InstructionPointers[0];
        await Assert.That(Stacks(elements2)).IsEqualTo("0,0;0,0;5,6");
        await Assert.That(string.Join(",", elements2.StackDepths)).IsEqualTo("5,4,3");
        await Assert.That(elements2.StackTruncated).IsTrue();

        var elements0 = captures["elements0"].InstructionPointers[0];
        await Assert.That(elements0.StackStack.Count).IsEqualTo(3);
        await Assert.That(Stacks(elements0)).IsEqualTo(";;");
        await Assert.That(string.Join(",", elements0.StackDepths)).IsEqualTo("5,4,3");
        await Assert.That(elements0.StackTruncated).IsTrue();

        var topOnly = captures["topOnly"].InstructionPointers[0];
        await Assert.That(Stacks(topOnly)).IsEqualTo("4,5,6");
        await Assert.That(string.Join(",", topOnly.StackDepths)).IsEqualTo("3");
        await Assert.That(topOnly.StackTruncated).IsTrue();
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureState_ModesAndSemantics_ModeFingerprint(CancellationToken CancellationToken)
    {
        var options = new FungeProcessorOptions { Fingerprints = [new ModeFingerprint()] };
        var context = Context("\"EDOM\"4($$HIQS@", options);
        var snapshots = await CaptureAtEachStep(context, CancellationToken);

        var afterLoad = snapshots.Single(static s => s.LastStep!.Value.Cell == '(');
        await Assert.That(string.Join(",", afterLoad.InstructionPointers[0].Semantics))
            .IsEqualTo("H,I,Q,S");
        await Assert.That(afterLoad.InstructionPointers[0].Modes.Count).IsEqualTo(0);

        var afterHover = snapshots.Single(static s => s.LastStep!.Value.Cell == 'H');
        await Assert.That(string.Join(",", afterHover.InstructionPointers[0].Modes))
            .IsEqualTo("hover");

        var afterAll = snapshots.Single(static s => s.LastStep!.Value.Cell == 'S');
        await Assert.That(string.Join(",", afterAll.InstructionPointers[0].Modes))
            .IsEqualTo("hover,invert,queue,switch");
        await Assert.That(string.Join(",", afterAll.InstructionPointers[0].Semantics))
            .IsEqualTo("H,I,Q,S");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureState_Semantics_SortedAcrossFingerprintsAndUnloadEmpties(CancellationToken CancellationToken)
    {
        var options = new FungeProcessorOptions
        {
            Fingerprints = [new ModeFingerprint(), new BaseFingerprint()],
        };
        var context = Context("\"EDOM\"4($$\"ESAB\"4($$\"ESAB\"4)$$\"EDOM\"4)$$@", options);
        var snapshots = await CaptureAtEachStep(context, CancellationToken);

        // MODE (H,I,Q,S) loaded before BASE (B,H,I,N,O): still A-Z order.
        var loads = snapshots.Where(static s => s.LastStep!.Value.Cell == '(').ToList();
        await Assert.That(string.Join(",", loads[1].InstructionPointers[0].Semantics))
            .IsEqualTo("B,H,I,N,O,Q,S");

        // After unloading both, no letter has loaded semantics left.
        var unloads = snapshots.Where(static s => s.LastStep!.Value.Cell == ')').ToList();
        await Assert.That(string.Join(",", unloads[0].InstructionPointers[0].Semantics))
            .IsEqualTo("H,I,Q,S");
        await Assert.That(unloads[1].InstructionPointers[0].Semantics.Count).IsEqualTo(0);
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureState_StringMode(CancellationToken CancellationToken)
    {
        var context = Context("\"ab\"@");
        var snapshots = await CaptureAtEachStep(context, CancellationToken);

        await Assert.That(string.Join(",", snapshots.Select(
            static s => s.InstructionPointers[0].StringMode))).IsEqualTo("True,True,True,False,False");
        await Assert.That(Stacks(snapshots[2].InstructionPointers[0])).IsEqualTo("97,98");
        await Assert.That(Stacks(snapshots[3].InstructionPointers[0])).IsEqualTo("97,98");
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureState_Quit_KeepsInstructionPointerAfterRun(CancellationToken CancellationToken)
    {
        var context = Context("7q");
        var snapshots = await CaptureAtEachStep(context, CancellationToken);

        await Assert.That(snapshots[1].InstructionPointers[0].IsStopped).IsFalse();
        await Assert.That(snapshots[1].InstructionPointers[0].Position.X).IsEqualTo(1);
        await Assert.That(Stacks(snapshots[1].InstructionPointers[0])).IsEqualTo(string.Empty);

        var after = context.CaptureState();
        await Assert.That(context.ExitCode).IsEqualTo(7);
        await Assert.That(after.InstructionPointerCount).IsEqualTo(1);
        await Assert.That(after.InstructionPointers[0].Position.X).IsEqualTo(1);
        await Assert.That(after.LastStep!.Value.Cell).IsEqualTo('q');
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureState_Cancellation_KeepsInstructionPointerAfterRun(CancellationToken CancellationToken)
    {
        CancellationToken.ThrowIfCancellationRequested();
        using var cancellation = new CancellationTokenSource();
        var context = Context("~@");
        var proc = new FungeProcessor(context);
        await foreach (var ev in proc.RunAsyncEnumerable(
            emitStepEvents: true, cancellationToken: cancellation.Token))
        {
            if (ev is InputCharEvent)
                await cancellation.CancelAsync();
        }

        var after = context.CaptureState();
        await Assert.That(after.InstructionPointerCount).IsEqualTo(1);
        // The unanswered input reflected the IP and the step completed,
        // so the IP advanced West (wrapping to x=1) before the
        // cancellation ended the run.
        await Assert.That(after.InstructionPointers[0].Position).IsEqualTo(new FungeVector(1, 0, 0));
        await Assert.That(after.InstructionPointers[0].Delta).IsEqualTo(FungeVector.West);
        await Assert.That(after.WaitingForInput.Count).IsEqualTo(0);
        await Assert.That(after.LastStep!.Value.Cell).IsEqualTo('~');
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureState_DisposalMidRun_KeepsPausedState(CancellationToken CancellationToken)
    {
        // Stopping enumeration at a step boundary (disposing the
        // enumerator) leaves the paused state capturable.
        var context = Context("123@");
        var proc = new FungeProcessor(context);
        var steps = 0;
        await foreach (var ev in proc.RunAsyncEnumerable(
            emitStepEvents: true, cancellationToken: CancellationToken))
        {
            if (ev is StepEvent && ++steps == 2)
                break;
        }

        var snapshot = context.CaptureState();
        await Assert.That(snapshot.InstructionPointerCount).IsEqualTo(1);
        await Assert.That(snapshot.InstructionPointers[0].Position.X).IsEqualTo(1);
        await Assert.That(Stacks(snapshot.InstructionPointers[0])).IsEqualTo("1,2");
        await Assert.That(snapshot.LastStep!.Value.Cell).IsEqualTo('2');
    }

    [Test]
    [Timeout(Constant.Timeout)]
    public async Task CaptureState_Exception_KeepsInstructionPointerAfterRun(CancellationToken CancellationToken)
    {
        var options = new FungeProcessorOptions { EnableSystemExecution = false };
        var context = Context("0\"x\"=@", options);
        var proc = new FungeProcessor(context);
        await Assert.ThrowsAsync<FungeInstructionDisabledException>(async () =>
        {
            await foreach (var _ in proc.RunAsyncEnumerable(
                emitStepEvents: true, cancellationToken: CancellationToken))
            {
            }
        });

        var after = context.CaptureState();
        await Assert.That(after.InstructionPointerCount).IsEqualTo(1);
        await Assert.That(after.InstructionPointers[0].Position.X).IsEqualTo(4);
        await Assert.That(Stacks(after.InstructionPointers[0])).IsEqualTo("0,120");
        await Assert.That(after.LastStep!.Value.Cell).IsEqualTo('"');
    }
}
