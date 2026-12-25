using Esolang.Funge.Parser;
using Esolang.Processor;
using System.Collections;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using static Esolang.Processor.IOEvent;

namespace Esolang.Funge.Processor;

/// <summary>
/// Executes a Funge-98 program loaded into a <see cref="FungeSpace"/>.
/// Supports the full core instruction set including concurrent IPs (<c>t</c>) and
/// the stack stack (<c>{</c>/<c>}</c>/<c>u</c>).
/// Fingerprints (<c>(</c>/<c>)</c>) are supported when fingerprint implementations are provided.
/// Includes Trefunge 3-D direction instructions (<c>h</c>/<c>l</c>/<c>m</c>).
/// </summary>
public sealed partial class FungeProcessor
{
    readonly FungeSpace _space;
    readonly FungeProcessorOptions _options;
    readonly string[] _commandLineArguments;
    readonly string[] _environmentVariables;
    readonly Dictionary<int, IFingerprint> _fingerprintMap;
    readonly StackCellQuota _stackQuota;
    readonly InstructionOperationBudget _operationBudget;
    readonly FungeRandomSource _random = new();
    int _nextIpId;

    /// <summary>
    /// Initializes the processor to execute the given context, which
    /// carries the program space, execution options, step limit, and
    /// (after a run) the executed step count and last completed step.
    /// </summary>
    /// <param name="context">The execution context.</param>
    /// <remarks>
    /// Note: <c>new FungeProcessor(null)</c> is ambiguous between this
    /// constructor and the program-space overloads (CS0121); pass a
    /// cast to disambiguate.
    /// </remarks>
    public FungeProcessor(FungeContext context)
    {
        Context = context ?? throw new ArgumentNullException(nameof(context));
        _space = context.Space;
        _options = context.Options;
        ValidateLimit(_options.MaxStackCells, nameof(FungeProcessorOptions.MaxStackCells));
        ValidateLimit(_options.MaxSpaceCells, nameof(FungeProcessorOptions.MaxSpaceCells));
        ValidateLimit(_options.MaxInstructionPointers, nameof(FungeProcessorOptions.MaxInstructionPointers));
        ValidateLimit(_options.MaxCellsPerInstruction, nameof(FungeProcessorOptions.MaxCellsPerInstruction));
        if (_options.DisabledInstructionBehavior
            is not (FungeDisabledInstructionBehavior.Throw
                or FungeDisabledInstructionBehavior.Reflect))
            throw new ArgumentOutOfRangeException(
                nameof(FungeProcessorOptions.DisabledInstructionBehavior),
                _options.DisabledInstructionBehavior,
                "Unknown disabled-instruction behavior.");
        _stackQuota = new StackCellQuota(_options.MaxStackCells);
        _operationBudget = new InstructionOperationBudget(_options.MaxCellsPerInstruction);
        _commandLineArguments = (_options.CommandLineArguments ?? Environment.GetCommandLineArgs())
#pragma warning disable IDE0305 // コレクションの初期化を簡略化します
                .ToArray();
#pragma warning restore IDE0305 // コレクションの初期化を簡略化します
        _environmentVariables = [.. _options.EnvironmentVariables
                 ?? Environment.GetEnvironmentVariables()
                .Cast<DictionaryEntry>()
                .Select(static entry => $"{entry.Key}={entry.Value}")];
        _fingerprintMap = _options.Fingerprints is not null
            ? _options.Fingerprints.ToDictionary(static f => f.Handprint)
            : [];
    }

    /// <summary>
    /// The execution context this processor runs, including the step
    /// limit and, after a run, the executed step count
    /// (<see cref="FungeContext.Steps"/>) and last completed step
    /// (<see cref="FungeContext.LastStep"/>).
    /// </summary>
    public FungeContext Context { get; }

    /// <summary>
    /// Initializes a new <see cref="FungeProcessor"/> with the given program space and optional I/O.
    /// All host capability gates (<c>=</c>, <c>i</c>, <c>o</c>) are enabled; use the
    /// <see cref="FungeProcessorOptions"/> constructor to disable them.
    /// </summary>
    /// <param name="space">The parsed Funge-98 program space.</param>
    /// <param name="commandLineArguments">Optional command-line arguments exposed by <c>y</c>. Defaults to host process args.</param>
    /// <param name="environmentVariables">Optional environment variable entries (<c>NAME=VALUE</c>) exposed by <c>y</c>. Defaults to host process environment.</param>
    /// <param name="fingerprints">Optional fingerprint implementations to load on demand via <c>(</c>/<c>)</c>.</param>
    /// <param name="enableInput">Whether to expose the fingerprint input context (core <c>&amp;</c>/<c>~</c> always yield input events).</param>
    /// <param name="enableOutput">Whether to expose the fingerprint output context (core <c>.</c>/<c>,</c> always yield output events).</param>
    /// <remarks>
    /// Note: <c>new FungeProcessor(space, null)</c> is ambiguous between this
    /// constructor and the <see cref="FungeProcessorOptions"/> overload
    /// (CS0121); pass a named argument or a cast to disambiguate.
    /// </remarks>
    public FungeProcessor(
        FungeSpace space,
        IEnumerable<string>? commandLineArguments = null,
        IEnumerable<string>? environmentVariables = null,
        IEnumerable<IFingerprint>? fingerprints = null,
        bool enableInput = true,
        bool enableOutput = true)
        : this(space, new FungeProcessorOptions
        {
            CommandLineArguments = commandLineArguments,
            EnvironmentVariables = environmentVariables,
            Fingerprints = fingerprints,
            EnableInput = enableInput,
            EnableOutput = enableOutput,
        })
    {
    }

    /// <summary>
    /// Initializes a new <see cref="FungeProcessor"/> with the given program space and options,
    /// including capability gates for the host-touching core instructions
    /// (<c>=</c> system execution, <c>i</c>/<c>o</c> file access).
    /// </summary>
    /// <param name="space">The parsed Funge-98 program space.</param>
    /// <param name="options">Execution options. <see langword="null"/> uses the defaults (all gates enabled, no resource limits).</param>
    /// <remarks>
    /// Note: <c>new FungeProcessor(space, null)</c> is ambiguous between this
    /// constructor and the parameter-based overload (CS0121); pass
    /// <c>options: null</c> or a cast to disambiguate.
    /// </remarks>
    public FungeProcessor(FungeSpace space, FungeProcessorOptions? options)
        : this(new FungeContext(space, options))
    {
    }

    void NotifyInstructionPointerCloned(int parentInstructionPointerId, int childInstructionPointerId)
    {
        foreach (var fingerprint in _fingerprintMap.Values.OfType<IFungeInstructionPointerLifecycle>())
            fingerprint.OnInstructionPointerCloned(parentInstructionPointerId, childInstructionPointerId);
    }

    void ReleaseSemanticsQuota(InstructionPointer ip)
        => _stackQuota.Release(ip.Semantics.Values.Sum(static stack => (long)stack.Count));

    void NotifyInstructionPointerTerminated(int instructionPointerId)
    {
        // Capture at a stopped IP's step boundary notifies early so
        // its fingerprint state does not leak into the token; the
        // run loop notifies again when it removes the IP. Each IP
        // is notified once per run.
        if (!_terminationNotified.Add(instructionPointerId))
            return;
        foreach (var fingerprint in _fingerprintMap.Values.OfType<IFungeInstructionPointerLifecycle>())
            fingerprint.OnInstructionPointerTerminated(instructionPointerId);
    }

    static void ValidateLimit(int? limit, string optionName)
    {
        if (limit is <= 0)
            throw new ArgumentOutOfRangeException(optionName, limit, "Resource limits must be positive when specified.");
    }

    // A gated core instruction (= / i / o) executed while its
    // capability gate is disabled: notify the host first (both
    // behaviors), then either reflect without popping operands or
    // touching the host (the Funge-98 unimplemented behavior; the
    // caller breaks out of the instruction) or throw, stopping
    // the execution (the historical default).
    void HandleDisabledInstruction(InstructionPointer ip, char instruction, string optionName)
    {
        _options.OnInstructionDisabled?.Invoke(
            new FungeDisabledInstruction(instruction, optionName));
        if (_options.DisabledInstructionBehavior
            == FungeDisabledInstructionBehavior.Reflect)
        {
            ip.Delta = ip.Delta.Reflect();
            return;
        }
        throw new FungeInstructionDisabledException(instruction, optionName);
    }

    // Pre-check for count operands of single instructions ({ } u ( ) j k):
    // a stack-controlled count must not start a loop the limit forbids.
    void CheckInstructionCount(long count)
    {
        if (_options.MaxCellsPerInstruction is { } max && count > max)
            throw new FungeResourceLimitException(nameof(FungeProcessorOptions.MaxCellsPerInstruction), max);
    }

    // Periodic cancellation check inside long single-instruction loops, so
    // timeouts also bound loops when no count limit is configured. Checking
    // every iteration would measurably slow tight loops; 4096 iterations is
    // far below any timeout granularity.
    static void CheckCancellationPeriodic(ref int counter, CancellationToken cancellationToken)
    {
        if ((++counter & 0xFFF) == 0)
            cancellationToken.ThrowIfCancellationRequested();
    }

    // Space write honoring MaxSpaceCells: only storing a new non-space cell
    // grows the sparse space.
    void WriteSpaceCell(FungeVector pos, int value)
    {
        if (_options.MaxSpaceCells is { } max && value != ' ' && _space[pos] == ' ' && _space.CellCount >= max)
            throw new FungeResourceLimitException(nameof(FungeProcessorOptions.MaxSpaceCells), max);
        _space[pos] = value;
        RecordSpaceChange(pos, value);
    }

    // One step is one instruction execution by one instruction pointer,
    // including k operand executions (which recurse through here) and
    // fingerprint calls. The limit is checked before the instruction
    // runs so the exceeding step produces no output; Steps counts
    // completed steps, so the step event carries the completion ordinal
    // and consecutive step events increase by one even for nested k.
    //
    // Execution is split by whether the instruction can yield events:
    // instructions that produce no I/O run synchronously in
    // TryExecuteCoreSynchronously, allocating no async iterator, and
    // only I/O instructions and k forms that may relay events go
    // through the single async iterator ExecuteStepAsync. A
    // fingerprint descriptor is never trusted to predict I/O (a
    // handler may emit events its descriptor does not declare), so a
    // loaded fingerprint instruction is instead started
    // synchronously and only relayed through ExecuteStepAsync when
    // the handler did not complete without events; a handler that
    // completes synchronously with no events therefore allocates no
    // async iterator either. Likewise a k operand is predicted only
    // from its cell, which is fixed for every iteration, and only
    // when no step events are emitted, because operand step events
    // must reach the consumer between iterations; a fingerprint
    // operand is attempted synchronously per iteration and the k
    // falls back to the async relay from the first iteration that
    // needs it. Both paths share the step-boundary
    // bookkeeping below, in the original order: waiting-token and
    // pre-wait cleanup and the _stepDepth decrement complete before
    // the step is counted complete, the boundary is recorded, and any
    // step event is yielded, so a consumer stopped at a step event or
    // an input event observes the same state as before the split.

    // Bookkeeping for one started step, handed from StartInstruction
    // to whichever path executes it. The executing path owns cleanup
    // (CleanupStepFrame) exactly once; a frame handed to the async
    // iterator is cleaned up by that iterator, including on disposal.
    readonly struct StepFrame(
        InstructionPointer ip,
        LinkedList<InstructionPointer> ips,
        LinkedListNode<InstructionPointer> ipNode,
        FungeState state,
        bool emitStepEvents,
        int? overrideCell,
        bool isTopLevel,
        FungeStepInfo info,
        object? waitingToken)
    {
        public InstructionPointer Ip { get; } = ip;
        public LinkedList<InstructionPointer> Ips { get; } = ips;
        public LinkedListNode<InstructionPointer> IpNode { get; } = ipNode;
        public FungeState State { get; } = state;
        public bool EmitStepEvents { get; } = emitStepEvents;
        public int? OverrideCell { get; } = overrideCell;
        public bool IsTopLevel { get; } = isTopLevel;
        public FungeStepInfo Info { get; } = info;
        public object? WaitingToken { get; } = waitingToken;
    }

    // A k instruction after its count has been popped and its operand
    // located: preparation happens before routing because whether the
    // operand may yield events decides the path, and popping/searching
    // must keep their original position after BeginStep (step-limit
    // and cancellation ordering, stack state on cancellation).
    readonly struct IteratePlan(int count, FungeVector operandPosition, int operand)
    {
        public int Count { get; } = count;
        public FungeVector OperandPosition { get; } = operandPosition;
        public int Operand { get; } = operand;
    }

    // The result of starting one instruction: either it already ran
    // synchronously to completion (Enumerator is null; StepEvent is
    // the step event to yield, when step events are emitted) or it is
    // running as an async iterator the caller relays event by event.
    // The caller must advance that enumerator immediately: the step
    // frame is already begun, and disposing an async iterator before
    // its first MoveNextAsync would not run its cleanup finally.
    readonly struct InstructionStart(
        IAsyncEnumerator<IOEvent>? enumerator, IOEvent? stepEvent)
    {
        public IAsyncEnumerator<IOEvent>? Enumerator { get; } = enumerator;
        public IOEvent? StepEvent { get; } = stepEvent;
    }

    // Begins one step and routes it to the synchronous or async path.
    // Synchronous execution happens here, at the point the caller
    // would first advance an enumerator, so no consumer-visible
    // timing changes; the async path's frame is begun here too and
    // the caller enumerates it immediately, with no yield in between.
    InstructionStart StartInstruction(
        InstructionPointer ip,
        LinkedList<InstructionPointer> ips,
        LinkedListNode<InstructionPointer> ipNode,
        FungeState state,
        bool emitStepEvents,
        int? overrideCell,
        CancellationToken cancellationToken)
    {
        var frame = BeginStepFrame(
            ip, ips, ipNode, state, emitStepEvents, overrideCell);
        var frameOwned = true;
        try
        {
            var cell = overrideCell ?? _space[ip.Position];
            if (!ip.StringMode && cell == 'k')
            {
                var plan = PrepareIterate(frame, cancellationToken);
                if (plan.Count <= 0
                    || !emitStepEvents && IsSynchronousOperand(plan.Operand))
                {
                    var iterateStart = ExecuteIterateSynchronously(
                        frame, plan, cancellationToken);
                    frameOwned = false;
                    if (iterateStart.Enumerator is not null)
                        return iterateStart;
                    CleanupStepFrame(frame);
                    return new InstructionStart(null, CompleteStep(frame));
                }
                var iterateEnumerator = ExecuteStepAsync(frame, plan, cancellationToken)
                    .GetAsyncEnumerator(CancellationToken.None);
                frameOwned = false;
                return new InstructionStart(iterateEnumerator, null);
            }
            if (!ip.StringMode && cell is >= 'A' and <= 'Z'
                && ip.Semantics.TryGetValue((char)cell, out var semStack)
                && semStack.Count > 0)
            {
                var fingerprintStart = StartFingerprintInstruction(
                    frame, semStack.Peek(), cancellationToken);
                frameOwned = false;
                if (fingerprintStart.Enumerator is not null)
                    return fingerprintStart;
                CleanupStepFrame(frame);
                return new InstructionStart(null, CompleteStep(frame));
            }
            if (!TryExecuteCoreSynchronously(frame, cancellationToken))
            {
                var enumerator = ExecuteStepAsync(frame, null, cancellationToken)
                    .GetAsyncEnumerator(CancellationToken.None);
                frameOwned = false;
                return new InstructionStart(enumerator, null);
            }
            frameOwned = false;
            CleanupStepFrame(frame);
            return new InstructionStart(null, CompleteStep(frame));
        }
        catch
        {
            if (frameOwned)
                CleanupStepFrame(frame);
            throw;
        }
    }

    // Whether a k operand cell may be attempted synchronously. The
    // operand cell is an override, fixed across iterations, and the
    // only state that can change an operand's routing between
    // iterations is string mode (toggled only by a '"' operand, which
    // is synchronous in both modes) and loaded semantics (an A-Z
    // operand reflects while unloaded and cannot load itself; once
    // loaded, each iteration is attempted synchronously and the k
    // falls back to the async relay from the first iteration whose
    // handler does not complete without events). Core I/O operands
    // always yield events, and a nested k operand is excluded
    // because its own operand is searched from the then-current
    // position and delta.
    static bool IsSynchronousOperand(int operand)
        => operand is not ('.' or ',' or '&' or '~' or 'k');

    // Starts a loaded fingerprint instruction. The handler is
    // invoked here, at the point the caller would first advance an
    // enumerator, under a fresh operation budget. A handler that
    // completes synchronously without emitting events finishes the
    // step synchronously, allocating no async iterator; its fault
    // or cancellation is observed exactly as the relay enumerator
    // observed it (a completed handler with no events ends the
    // instruction, whatever its outcome), while a synchronous throw
    // from the handler delegate itself propagates. Otherwise the
    // started handler is handed to ExecuteStepAsync, which relays
    // its events and ends the budget in its finally; as with every
    // enumerator StartInstruction returns, the caller must advance
    // it immediately so that finally runs.
    InstructionStart StartFingerprintInstruction(
        StepFrame frame,
        FingerprintInstructionDefinition definition,
        CancellationToken cancellationToken)
    {
        var ip = frame.Ip;
        var context = (ip.ExecutionContextFactory ??= new(
            ip, _space, _random,
            !_options.EnableOutput, !_options.EnableInput,
            _options.MaxSpaceCells, RecordSpaceChange))
            .CreateContext(definition);
        _operationBudget.Begin();
        ValueTask handlerTask;
        try
        {
            handlerTask = definition.InvokeAsync(context, cancellationToken);
        }
        catch
        {
            _operationBudget.End();
            throw;
        }
        if (handlerTask.IsCompleted && !context.HasPendingEvents)
        {
            // A faulted handler task ends the instruction (its
            // fault is deliberately not propagated); observe it so
            // it cannot surface as an unobserved task exception.
            if (handlerTask.IsFaulted)
                _ = handlerTask.AsTask().Exception;
            // Synchronous completion: the caller owns frame cleanup
            // and step completion, as on the core synchronous path,
            // so a throw there cannot clean the frame up twice.
            _operationBudget.End();
            return new InstructionStart(null, null);
        }
        var enumerator = ExecuteStepAsync(
                frame, null, cancellationToken,
                fingerprintContext: context,
                fingerprintHandlerTask: handlerTask)
            .GetAsyncEnumerator(CancellationToken.None);
        return new InstructionStart(enumerator, null);
    }

    // Starts a step: depth and boundary bookkeeping, the step-limit
    // check and waiting-for-input publication in BeginStep, and the
    // pre-wait snapshot for an instruction that may wait for input.
    // On failure the depth is restored and no frame is handed out;
    // a published waiting entry is left in place, as before, when
    // the pre-wait snapshot itself throws.
    StepFrame BeginStepFrame(
        InstructionPointer ip,
        LinkedList<InstructionPointer> ips,
        LinkedListNode<InstructionPointer> ipNode,
        FungeState state,
        bool emitStepEvents,
        int? overrideCell)
    {
        _stepDepth++;
        var isTopLevel = _stepDepth == 1;
        if (isTopLevel)
        {
            _boundaryPending = false;
            _boundaryNextInstructionPointerId = ipNode.Next?.Value.Id;
        }
        _pausedInsideNestedStep = false;
        try
        {
            FungeStepInfo info;
            object? waitingToken;
            try
            {
                info = BeginStep(ip, overrideCell, out waitingToken);
            }
            catch (FungeStepLimitException)
            {
                // The limit stops the run before this instruction:
                // snapshot the resumable boundary (or record why a
                // nested-k stop cannot resume) before the exception
                // unwinds past the termination notifications that
                // clear per-IP fingerprint state. Only BeginStep
                // throws this, so the innermost frame records it.
                if (_options.EnableExecutionStateCapture)
                    CaptureStepLimitState(ips, ipNode, isTopLevel);
                throw;
            }
            // Snapshot the resumable state before an instruction that
            // may wait for input runs: by the time its input event
            // reaches the host it may already have popped operands, so
            // the live state is no longer the boundary state.
            if (isTopLevel && info.MayWaitForInput
                && _options.EnableExecutionStateCapture)
                CapturePreWaitState(ip, ips);
            return new StepFrame(
                ip, ips, ipNode, state, emitStepEvents, overrideCell,
                isTopLevel, info, waitingToken);
        }
        catch
        {
            _stepDepth--;
            throw;
        }
    }

    // Ends a started step that did not complete, or whose core has
    // finished: clear the waiting entry if it is still this step's,
    // drop the pre-wait snapshot at the top level, and leave the
    // step depth. Runs before completion handling on success, and
    // from the async iterator's finally on exception or disposal,
    // so a disposed or cancelled step is never counted complete.
    void CleanupStepFrame(StepFrame frame)
    {
        if (frame.WaitingToken is not null
            && Context.WaitingToken == frame.WaitingToken)
        {
            Context.WaitingToken = null;
            Context.WaitingForInput = [];
        }
        if (frame.IsTopLevel)
        {
            _inMayWaitStep = false;
            _atInputEvent = false;
            _preWaitState = null;
            _preWaitUnavailableReason = null;
        }
        _stepDepth--;
    }

    // Counts a completed step and records its boundary, returning
    // the step event to yield when step events are emitted. The
    // caller yields it and then clears _atStepBoundary; recording
    // the boundary before the yield lets a consumer stopped there
    // capture the resumable state (see TryCaptureExecutionState).
    // A nested (k operand) completion instead marks the pause as
    // inside nested iteration, which capture declines.
    IOEvent? CompleteStep(StepFrame frame)
    {
        Context.Steps++;
        Context.LastStep = frame.Info;
        if (frame.IsTopLevel)
        {
            _boundaryInstructionPointerId = frame.Ip.Id;
            _boundarySuppressAdvance =
                frame.State.SuppressAdvance
                || frame.Ip.SuppressAdvanceRequested;
            _boundaryQuit = frame.State.Quit;
            _boundaryExitCode = frame.State.ExitCode;
            _atStepBoundary = true;
            _boundaryPending = true;
        }
        else
        {
            _atStepBoundary = false;
            _pausedInsideNestedStep = true;
        }
        return frame.EmitStepEvents ? Step(Context.Steps) : null;
    }

    // Pops the k count and locates the operand, skipping spaces and
    // semicolon-delimited sections just as normal execution would.
    IteratePlan PrepareIterate(StepFrame frame, CancellationToken cancellationToken)
    {
        var ip = frame.Ip;
        var n = ip.StackStack.Pop();
        if (n > 0)
            CheckInstructionCount(n);

        var instrPos = _space.Advance(ip.Position, ip.Delta);
        var searchCounter = 0;
        while (true)
        {
            CheckCancellationPeriodic(ref searchCounter, cancellationToken);
            var c = _space[instrPos];
            if (c is ' ' or '\t' or '\f' or '\v')
            {
                instrPos = _space.Advance(instrPos, ip.Delta);
            }
            else if (c == ';')
            {
                // skip the semicolon section entirely (same as the ';' instruction)
                instrPos = _space.Advance(instrPos, ip.Delta);
                while (_space[instrPos] != ';')
                {
                    CheckCancellationPeriodic(ref searchCounter, cancellationToken);
                    instrPos = _space.Advance(instrPos, ip.Delta);
                }
                instrPos = _space.Advance(instrPos, ip.Delta);
            }
            else
            {
                break;
            }
        }
        return new IteratePlan(n, instrPos, _space[instrPos]);
    }

    // Runs a k whose operand iterations emit no step events,
    // attempting each iteration synchronously so nothing needs to
    // reach the consumer between iterations. Each operand is still
    // a full step through StartInstruction. The operand's
    // SuppressAdvance is discarded and its ExitCode/Quit propagate
    // only on completion, matching the sub-state the async path
    // used to allocate per iteration. When an iteration needs the
    // async relay (a fingerprint handler that did not complete
    // without events), the remaining iterations continue through
    // ExecuteStepAsync from that iteration, whose enumerator is
    // returned; a null enumerator means the k completed
    // synchronously and the caller cleans up and completes the
    // frame.
    InstructionStart ExecuteIterateSynchronously(
        StepFrame frame, IteratePlan plan, CancellationToken cancellationToken)
    {
        var ip = frame.Ip;
        var state = frame.State;
        if (plan.Count == 0)
        {
            // n=0: skip the operand. IP moves to the position AFTER the operand.
            ip.Position = _space.Advance(plan.OperandPosition, ip.Delta);
            state.SuppressAdvance = true;
            return default;
        }
        // n>0: execute the discovered operand n times, but execute it AT k.
        // The operand is only searched for; its semantics apply at the current IP position.
        // After k finishes, normal advancement continues from the IP's current position,
        // so position-changing operands such as [ and # behave "from k".
        // A negative count runs no iterations and leaves the position.
        for (var i = 0; i < plan.Count && !ip.IsStopped && !state.Quit; i++)
        {
            // Each iteration is a full step; check every time so
            // cancellation stops the iteration instead of running
            // up to 4095 more steps.
            cancellationToken.ThrowIfCancellationRequested();
            var savedExitCode = state.ExitCode;
            var savedQuit = state.Quit;
            var savedSuppressAdvance = state.SuppressAdvance;
            state.SuppressAdvance = false;
            InstructionStart start;
            try
            {
                start = StartInstruction(
                    ip, frame.Ips, frame.IpNode, state,
                    frame.EmitStepEvents, plan.Operand, cancellationToken);
            }
            catch
            {
                state.ExitCode = savedExitCode;
                state.Quit = savedQuit;
                state.SuppressAdvance = savedSuppressAdvance;
                throw;
            }
            if (start.Enumerator is not null)
            {
                // This iteration needs the async relay. Restore the
                // enclosing state the async k branch saves and
                // restores around the relay itself, then hand it
                // the operand enumerator and the remaining count.
                state.SuppressAdvance = savedSuppressAdvance;
                var enumerator = ExecuteStepAsync(
                        frame, plan, cancellationToken,
                        iterateStartIndex: i,
                        firstOperandEnumerator: start.Enumerator,
                        firstOperandSavedExitCode: savedExitCode,
                        firstOperandSavedQuit: savedQuit)
                    .GetAsyncEnumerator(CancellationToken.None);
                return new InstructionStart(enumerator, null);
            }
            Debug.Assert(start.StepEvent is null);
            _atStepBoundary = false;
            state.SuppressAdvance = savedSuppressAdvance;
        }
        return default;
    }

    // The async path: I/O instructions, loaded fingerprint
    // instructions whose handler did not complete without events,
    // and k forms that relay operand events. A k that fell back
    // from the synchronous attempt enters at iterateStartIndex with
    // that iteration's operand enumerator already started; a
    // fingerprint instruction enters with its context and started
    // handler, and this iterator ends the operation budget the
    // synchronous start began. Every yielded event is tracked the
    // same way the former outer relay tracked it: the pre-wait
    // snapshot is resumable only while stopped at the instruction's
    // first input event at the top level, because after any output
    // or answered input, resuming from before the instruction would
    // duplicate it. _stepDepth still counts this frame (and any
    // operand frame relayed through k) at each yield, exactly as
    // the nested iterators did.
    async IAsyncEnumerable<IOEvent> ExecuteStepAsync(
        StepFrame frame,
        IteratePlan? iteratePlan,
        [EnumeratorCancellation] CancellationToken cancellationToken = default,
        int iterateStartIndex = 0,
        IAsyncEnumerator<IOEvent>? firstOperandEnumerator = null,
        int? firstOperandSavedExitCode = null,
        bool? firstOperandSavedQuit = null,
        FungeFingerprintExecutionContext? fingerprintContext = null,
        ValueTask fingerprintHandlerTask = default)
    {
        var ip = frame.Ip;
        var state = frame.State;
        var sawIoEvent = false;
        var completed = false;

        void TrackEvent(IOEvent ev)
        {
            _atInputEvent = _stepDepth == 1 && !sawIoEvent
                && ev is IOEvent.InputCharEvent
                    or IOEvent.InputIntEvent
                    or IOEvent.InputLineEvent;
            sawIoEvent = true;
        }

        try
        {
            var cell = frame.OverrideCell ?? _space[ip.Position];
            switch (cell)
            {
                case '.': // Output Integer
                    {
                        IOEvent ev = OutputInt(ip.StackStack.Pop());
                        TrackEvent(ev);
                        yield return ev;
                        _atInputEvent = false;
                        ev = OutputChar(' ');
                        TrackEvent(ev);
                        yield return ev;
                        _atInputEvent = false;
                        break;
                    }

                case ',': // Output Character
                    {
                        var ev = OutputChar((char)ip.StackStack.Pop());
                        TrackEvent(ev);
                        yield return ev;
                        _atInputEvent = false;
                        break;
                    }

                case '&': // Input Integer
                    {
                        int? input = null;
                        var ev = InputInt(value => input = value);
                        TrackEvent(ev);
                        yield return ev;
                        _atInputEvent = false;
                        if (input.HasValue) ip.StackStack.Push(input.Value);
                        else ip.Delta = ip.Delta.Reflect();
                        break;
                    }

                case '~': // Input Character
                    {
                        char? input = null;
                        var ev = InputChar(value => input = value);
                        TrackEvent(ev);
                        yield return ev;
                        _atInputEvent = false;
                        if (input.HasValue) ip.StackStack.Push(input.Value);
                        else ip.Delta = ip.Delta.Reflect();
                        break;
                    }

                case 'k': // Iterate: execute next instruction n times
                    {
                        // Routing prepared the plan and sent only
                        // counts above zero here; zero and negative
                        // counts complete synchronously.
                        var plan = iteratePlan!.Value;
                        for (var i = iterateStartIndex; i < plan.Count && !ip.IsStopped && !state.Quit; i++)
                        {
                            // An operand enumerator handed over from
                            // the synchronous attempt is already
                            // started: relay it without a cancellation
                            // check first, exactly as the iteration
                            // that started it would have, so events
                            // it already emitted are not dropped.
                            var enumerator = i == iterateStartIndex
                                ? firstOperandEnumerator
                                : null;
                            // Each iteration is a full step; check every
                            // time so cancellation during an operand's
                            // I/O or step event stops the iteration
                            // instead of running up to 4095 more steps.
                            if (enumerator is null)
                                cancellationToken.ThrowIfCancellationRequested();
                            // A handed-over operand was already
                            // started synchronously: its rollback
                            // state is the one saved before that
                            // attempt, not the state after it.
                            var savedExitCode = enumerator is not null
                                && firstOperandSavedExitCode is { } handedExitCode
                                    ? handedExitCode
                                    : state.ExitCode;
                            var savedQuit = enumerator is not null
                                && firstOperandSavedQuit is { } handedQuit
                                    ? handedQuit
                                    : state.Quit;
                            var savedSuppressAdvance = state.SuppressAdvance;
                            state.SuppressAdvance = false;
                            var operandCompleted = false;
                            try
                            {
                                if (enumerator is null)
                                {
                                    var start = StartInstruction(
                                        ip, frame.Ips, frame.IpNode, state,
                                        frame.EmitStepEvents, plan.Operand,
                                        cancellationToken);
                                    if (start.Enumerator is null)
                                    {
                                        if (start.StepEvent is { } stepEvent)
                                        {
                                            TrackEvent(stepEvent);
                                            yield return stepEvent;
                                            _atInputEvent = false;
                                        }
                                    }
                                    else
                                    {
                                        enumerator = start.Enumerator;
                                    }
                                }
                                if (enumerator is not null)
                                {
                                    try
                                    {
                                        while (await enumerator.MoveNextAsync())
                                        {
                                            var ev = enumerator.Current;
                                            TrackEvent(ev);
                                            yield return ev;
                                            _atInputEvent = false;
                                        }
                                    }
                                    finally
                                    {
                                        await enumerator.DisposeAsync();
                                    }
                                }
                                _atStepBoundary = false;
                                operandCompleted = true;
                            }
                            finally
                            {
                                // The operand's SuppressAdvance is
                                // discarded; its ExitCode/Quit
                                // propagate only on completion, as
                                // with the former per-iteration
                                // sub-state. Disposal at a relayed
                                // event therefore leaves the
                                // enclosing state untouched.
                                state.SuppressAdvance = savedSuppressAdvance;
                                if (!operandCompleted)
                                {
                                    state.ExitCode = savedExitCode;
                                    state.Quit = savedQuit;
                                }
                            }
                        }
                        break;
                    }

                default:
                    // A loaded fingerprint instruction whose handler
                    // was started synchronously and did not complete
                    // without events: relay the started handler. The
                    // operation budget begun at dispatch ends in the
                    // finally below.
                    {
                        var enumerator = fingerprintContext!
                            .GetAsyncEnumerator(
                                fingerprintHandlerTask, cancellationToken);
                        try
                        {
                            while (await enumerator.MoveNextAsync())
                            {
                                var ev = enumerator.Current;
                                TrackEvent(ev);
                                yield return ev;
                                _atInputEvent = false;
                            }
                        }
                        finally
                        {
                            await enumerator.DisposeAsync();
                        }
                        // The relay also ends when the token is
                        // cancelled while the handler is still
                        // waiting (with or without events): that is
                        // an interrupted instruction, not a completed
                        // step, so surface it as cancellation instead
                        // of counting the step and recording a
                        // resumable boundary past a handler that
                        // never finished. Disposal above has already
                        // cancelled the I/O waiters, so a handler
                        // parked on input/output stops too.
                        cancellationToken.ThrowIfCancellationRequested();
                        break;
                    }
            }
            completed = true;
        }
        finally
        {
            CleanupStepFrame(frame);
            if (fingerprintContext is not null)
                _operationBudget.End();
        }

        if (completed)
        {
            var stepEvent = CompleteStep(frame);
            if (stepEvent is not null)
                yield return stepEvent;
            _atStepBoundary = false;
        }
    }

    // Counts the step about to start and, when the instruction may wait
    // for input, publishes it on the context before the handler runs:
    // for a fingerprint instruction this comes from the declared
    // descriptor on the semantics stack top, ahead of dispatch.
    FungeStepInfo BeginStep(InstructionPointer ip, int? overrideCell, out object? waitingToken)
    {
        if (Context.MaxSteps is { } maxSteps && Context.StartedSteps >= maxSteps)
            throw new FungeStepLimitException(maxSteps);
        Context.StartedSteps++;

        var cell = overrideCell ?? _space[ip.Position];
        FingerprintInstructionDescriptor? descriptor = null;
        var mayWaitForInput = false;
        if (!ip.StringMode)
        {
            if (cell is '&' or '~')
            {
                // Core input always yields an input event to the host,
                // regardless of the fingerprint input gate.
                mayWaitForInput = true;
            }
            else if (cell is >= 'A' and <= 'Z'
                && ip.Semantics.TryGetValue((char)cell, out var semStack)
                && semStack.Count > 0)
            {
                descriptor = semStack.Peek().Descriptor;
                mayWaitForInput = descriptor.MayWaitForInput && _options.EnableInput;
            }
        }

        var info = new FungeStepInfo(ip.Id, cell, ip.Position, mayWaitForInput, descriptor);
        waitingToken = null;
        if (mayWaitForInput)
        {
            waitingToken = new object();
            Context.WaitingToken = waitingToken;
            Context.WaitingForInput = [info];
        }
        return info;
    }

    // The synchronous core: every instruction that cannot yield an
    // event. Returns false, before mutating anything, for the
    // instructions that can (core I/O, k, and loaded fingerprint
    // instructions), which StartInstruction then runs through
    // ExecuteStepAsync with the same begun frame. String-mode cells
    // are always synchronous, whatever character they push.
    bool TryExecuteCoreSynchronously(
        StepFrame frame, CancellationToken cancellationToken)
    {
        var ip = frame.Ip;
        var ips = frame.Ips;
        var ipNode = frame.IpNode;
        var state = frame.State;
        var overrideCell = frame.OverrideCell;
        var cell = overrideCell ?? _space[ip.Position];

        // String mode: push each character until closing "
        if (ip.StringMode)
        {
            if (cell == '"')
            {
                ip.StringMode = false;
            }
            else if (cell is ' ' or '\t' or '\f' or '\v')
            {
                // Funge-98 stringmode treats contiguous spaces SGML-style:
                // one pushed space, one tick.
                ip.StackStack.Push(' ');
                var skipCounter = 0;
                while (true)
                {
                    CheckCancellationPeriodic(ref skipCounter, cancellationToken);
                    var next = _space.Advance(ip.Position, ip.Delta);
                    var nextCell = _space[next];
                    if (nextCell is ' ' or '\t' or '\f' or '\v')
                    {
                        ip.Position = next;
                    }
                    else
                    {
                        break;
                    }
                }
            }
            else
            {
                ip.StackStack.Push(cell);
            }
            return true;
        }

        switch (cell)
        {
            // ── No-ops ──────────────────────────────────────────────────────
            case ' ': // Space: no-op (IP passes through)
            case '\t': // SGML space: tab
            case '\f': // SGML space: form feed
            case '\v': // SGML space: vertical tab
            case 'z': // z: explicit no-op
                break;

            // ── Stack manipulation ───────────────────────────────────────────
            case '!': // Logical Not
                ip.StackStack.Push(ip.StackStack.Pop() == 0 ? 1 : 0);
                break;

            case '$': // Pop
                ip.StackStack.Pop();
                break;

            case ':': // Duplicate
                {
                    var v = ip.StackStack.Pop();
                    ip.StackStack.Push(v);
                    ip.StackStack.Push(v);
                    break;
                }

            case '\\': // Swap
                {
                    int b = ip.StackStack.Pop(), a = ip.StackStack.Pop();
                    ip.StackStack.Push(b);
                    ip.StackStack.Push(a);
                    break;
                }

            case 'n': // Clear Stack
                ip.StackStack.ClearToss();
                break;

            // ── Arithmetic ───────────────────────────────────────────────────
            case '+':
                {
                    int b = ip.StackStack.Pop(), a = ip.StackStack.Pop();
                    ip.StackStack.Push(a + b);
                    break;
                }

            case '-':
                {
                    int b = ip.StackStack.Pop(), a = ip.StackStack.Pop();
                    ip.StackStack.Push(a - b);
                    break;
                }

            case '*':
                {
                    int b = ip.StackStack.Pop(), a = ip.StackStack.Pop();
                    ip.StackStack.Push(a * b);
                    break;
                }

            case '/':
                {
                    int b = ip.StackStack.Pop(), a = ip.StackStack.Pop();
                    ip.StackStack.Push(b == 0 ? 0 : a / b);
                    break;
                }

            case '%': // Remainder
                {
                    int b = ip.StackStack.Pop(), a = ip.StackStack.Pop();
                    ip.StackStack.Push(b == 0 ? 0 : a % b);
                    break;
                }

            case '`': // Greater Than
                {
                    int b = ip.StackStack.Pop(), a = ip.StackStack.Pop();
                    ip.StackStack.Push(a > b ? 1 : 0);
                    break;
                }

            // ── Digit/hex pushers ────────────────────────────────────────────
            case '0' or '1' or '2' or '3' or '4'
              or '5' or '6' or '7' or '8' or '9':
                ip.StackStack.Push(cell - '0');
                break;

            case 'a': ip.StackStack.Push(10); break;
            case 'b': ip.StackStack.Push(11); break;
            case 'c': ip.StackStack.Push(12); break;
            case 'd': ip.StackStack.Push(13); break;
            case 'e': ip.StackStack.Push(14); break;
            case 'f': ip.StackStack.Push(15); break;

            // ── Direction ───────────────────────────────────────────────────
            case '>': ip.ApplyCardinalDirection(FungeVector.East); break;
            case '<': ip.ApplyCardinalDirection(FungeVector.West); break;
            case '^': ip.ApplyCardinalDirection(FungeVector.North); break;
            case 'v': ip.ApplyCardinalDirection(FungeVector.South); break;

            case '?': // Go Away: random cardinal direction
                ip.Delta = _random.NextUInt32(6) switch
                {
                    0 => FungeVector.East,
                    1 => FungeVector.West,
                    2 => FungeVector.North,
                    3 => FungeVector.South,
                    4 => FungeVector.High,
                    _ => FungeVector.Low,
                };
                break;

            case 'h': // Go High (3-D)
                ip.ApplyCardinalDirection(FungeVector.High);
                break;

            case 'l': // Go Low (3-D)
                ip.ApplyCardinalDirection(FungeVector.Low);
                break;

            case 'm': // High-Low If (3-D)
                ip.ApplyCardinalDirection(ip.StackStack.Pop() == 0 ? FungeVector.Low : FungeVector.High);
                break;

            case '_': // East-West If
                ip.ApplyCardinalDirection(ip.StackStack.Pop() == 0 ? FungeVector.East : FungeVector.West);
                break;

            case '|': // North-South If
                ip.ApplyCardinalDirection(ip.StackStack.Pop() == 0 ? FungeVector.South : FungeVector.North);
                break;

            case '[': // Turn Left (CCW 90°)
                TrySwitchBracket(ip, cell, overrideCell);
                ip.Delta = ip.Delta.RotateLeft();
                break;

            case ']': // Turn Right (CW 90°)
                TrySwitchBracket(ip, cell, overrideCell);
                ip.Delta = ip.Delta.RotateRight();
                break;

            case 'r': // Reflect
                ip.Delta = ip.Delta.Reflect();
                break;

            case 'x': // Absolute Delta
                {
                    int dz = ip.StackStack.Pop(), dy = ip.StackStack.Pop(), dx = ip.StackStack.Pop();
                    ip.Delta = new FungeVector(dx, dy, dz);
                    break;
                }

            case 'w': // Compare
                {
                    int b = ip.StackStack.Pop(), a = ip.StackStack.Pop();
                    if (a > b) ip.Delta = ip.Delta.RotateRight();
                    else if (a < b) ip.Delta = ip.Delta.RotateLeft();
                    // a == b: no change (acts as 'z')
                    break;
                }

            // ── Movement modifiers ───────────────────────────────────────────
            case '#': // Trampoline: skip next cell
                ip.Position = _space.Advance(ip.Position, ip.Delta);
                break;

            case 'j': // Jump Forward: move s cells, then the normal advance (1j acts like #)
                {
                    var s = ip.StackStack.Pop();
                    CheckInstructionCount(Math.Abs((long)s));
                    var dir = s >= 0 ? ip.Delta : ip.Delta.Reflect();
                    var jumpCounter = 0;
                    for (long i = 0; i < Math.Abs((long)s); i++)
                    {
                        CheckCancellationPeriodic(ref jumpCounter, cancellationToken);
                        ip.Position = _space.Advance(ip.Position, dir);
                    }
                    break;
                }

            case ';': // Jump Over: skip until next ;
                ip.Position = _space.Advance(ip.Position, ip.Delta);
                var semicolonCounter = 0;
                while (_space[ip.Position] != ';')
                {
                    CheckCancellationPeriodic(ref semicolonCounter, cancellationToken);
                    ip.Position = _space.Advance(ip.Position, ip.Delta);
                }
                break;

            // ── Character fetch/store ────────────────────────────────────────
            case '\'': // Fetch Character: push value of next cell, skip it
                ip.Position = _space.Advance(ip.Position, ip.Delta);
                ip.StackStack.Push(_space[ip.Position]);
                break;

            case 's': // Store Character: store to next cell, skip it
                {
                    var val = ip.StackStack.Pop();
                    ip.Position = _space.Advance(ip.Position, ip.Delta);
                    WriteSpaceCell(ip.Position, val);
                    break;
                }

            // ── String mode ──────────────────────────────────────────────────
            case '"': // Toggle Stringmode
                ip.StringMode = true;
                break;

            // ── FungeSpace get/put ───────────────────────────────────────────
            case 'g': // Get: read cell at (x+offset, y+offset, z+offset)
                {
                    int z = ip.StackStack.Pop(), y = ip.StackStack.Pop(), x = ip.StackStack.Pop();
                    ip.StackStack.Push(_space[new FungeVector(x + ip.Offset.X, y + ip.Offset.Y, z + ip.Offset.Z)]);
                    break;
                }

            case 'p': // Put: write cell at (x+offset, y+offset, z+offset)
                {
                    int z = ip.StackStack.Pop(), y = ip.StackStack.Pop(), x = ip.StackStack.Pop();
                    var val = ip.StackStack.Pop();
                    WriteSpaceCell(new FungeVector(x + ip.Offset.X, y + ip.Offset.Y, z + ip.Offset.Z), val);
                    break;
                }

            // ── I/O ──────────────────────────────────────────────────────────
            // ── I/O that yields events: async path ─────────────────────────
            // Returning false here mutates nothing; the begun frame is
            // handed to ExecuteStepAsync. 'k' is intercepted by
            // StartInstruction before this core runs and is listed
            // only so it can never fall through to the default.
            case '.' or ',' or '&' or '~' or 'k':
                return false;

            case 'i': // Input File
                {
                    if (!_options.EnableFileInput)
                    {
                        HandleDisabledInstruction(ip, 'i', nameof(FungeProcessorOptions.EnableFileInput));
                        break;
                    }
                    if (!TryPopZeroTerminatedString(ip.StackStack, out var fileName))
                    {
                        ip.Delta = ip.Delta.Reflect();
                        break;
                    }

                    var flags = ip.StackStack.Pop();
                    var va = PopVector(ip.StackStack) + ip.Offset;
                    var binaryMode = (flags & 1) != 0;

                    if (!TryInputFile(va, fileName, binaryMode, out var vb))
                    {
                        ip.Delta = ip.Delta.Reflect();
                        break;
                    }

                    PushVector(ip.StackStack, va - ip.Offset);
                    PushVector(ip.StackStack, vb);
                    break;
                }

            case 'o': // Output File
                {
                    if (!_options.EnableFileOutput)
                    {
                        HandleDisabledInstruction(ip, 'o', nameof(FungeProcessorOptions.EnableFileOutput));
                        break;
                    }
                    if (!TryPopZeroTerminatedString(ip.StackStack, out var fileName))
                    {
                        ip.Delta = ip.Delta.Reflect();
                        break;
                    }

                    var flags = ip.StackStack.Pop();
                    var vb = PopVector(ip.StackStack);
                    var va = PopVector(ip.StackStack) + ip.Offset;
                    var linearText = (flags & 1) != 0;

                    if (!TryOutputFile(va, vb, fileName, linearText))
                        ip.Delta = ip.Delta.Reflect();
                    break;
                }

            // ── Control flow ─────────────────────────────────────────────────
            case '@': // Stop this IP
                ip.IsStopped = true;
                break;

            case 'q': // Quit program immediately
                state.ExitCode = ip.StackStack.Pop();
                state.Quit = true;
                break;

            // ── Concurrency ──────────────────────────────────────────────────
            case 't': // Split: create child IP with reflected delta
                {
                    if (_options.MaxInstructionPointers is { } maxIps && ips.Count >= maxIps)
                        throw new FungeResourceLimitException(nameof(FungeProcessorOptions.MaxInstructionPointers), maxIps);
                    if (_nextIpId == int.MaxValue)
                        throw new InvalidOperationException(
                            "Instruction pointer ID space exhausted.");
                    var child = ip.CreateChild(_nextIpId++);
                    // The child starts moving from the 't' cell in its
                    // reflected direction; without this step it would
                    // execute 't' again and split forever.
                    child.Position = _space.Advance(child.Position, child.Delta);
                    NotifyInstructionPointerCloned(ip.Id, child.Id);
                    ips.AddAfter(ipNode, child);
                    break;
                }

            // ── Stack Stack operations ────────────────────────────────────────
            case '{': // Begin Block
                {
                    TrySwitchBracket(ip, cell, overrideCell);
                    var n = ip.StackStack.Pop();
                    CheckInstructionCount(Math.Abs((long)n));

                    // Collect n items from TOSS (top item first)
                    var items = new List<int>();
                    var blockCounter = 0;
                    if (n > 0)
                        for (var i = 0; i < n; i++)
                        {
                            CheckCancellationPeriodic(ref blockCounter, cancellationToken);
                            items.Add(ip.StackStack.Pop());
                        }

                    // Push storage offset to current TOSS (will become SOSS)
                    ip.StackStack.Push(ip.Offset.X);
                    ip.StackStack.Push(ip.Offset.Y);
                    ip.StackStack.Push(ip.Offset.Z);

                    // Push new empty stack (old TOSS becomes SOSS)
                    ip.StackStack.PushNewStack();

                    if (n > 0)
                    {
                        // Re-push items so original top is on top of new TOSS
                        for (var i = items.Count - 1; i >= 0; i--)
                        {
                            CheckCancellationPeriodic(ref blockCounter, cancellationToken);
                            ip.StackStack.Push(items[i]);
                        }
                    }
                    else if (n < 0)
                    {
                        // Push |n| zeros to SOSS
                        for (long i = 0; i < -(long)n; i++)
                        {
                            CheckCancellationPeriodic(ref blockCounter, cancellationToken);
                            ip.StackStack.PushSoss(0);
                        }
                    }

                    // Set storage offset to next cell position
                    ip.Offset = _space.Advance(ip.Position, ip.Delta);
                    break;
                }

            case '}': // End Block
                {
                    TrySwitchBracket(ip, cell, overrideCell);
                    var n = ip.StackStack.Pop();
                    CheckInstructionCount(Math.Abs((long)n));
                    if (!ip.StackStack.HasSOSS)
                    {
                        ip.Delta = ip.Delta.Reflect();
                        break;
                    }

                    // Collect items from TOSS
                    var items = new List<int>();
                    var endBlockCounter = 0;
                    for (var i = 0; i < Math.Max(0, n); i++)
                    {
                        CheckCancellationPeriodic(ref endBlockCounter, cancellationToken);
                        items.Add(ip.StackStack.Pop());
                    }

                    // Pop current TOSS (discard remaining items)
                    ip.StackStack.PopCurrentStack();

                    // Restore storage offset (Z on top, then Y, then X)
                    var oz = ip.StackStack.Pop();
                    var oy = ip.StackStack.Pop();
                    var ox = ip.StackStack.Pop();
                    ip.Offset = new FungeVector(ox, oy, oz);

                    // If n < 0, discard |n| items from (now current) TOSS
                    if (n < 0)
                        for (long i = 0; i < -(long)n; i++)
                        {
                            CheckCancellationPeriodic(ref endBlockCounter, cancellationToken);
                            ip.StackStack.Pop();
                        }

                    // Push collected items (original top on top)
                    for (var i = items.Count - 1; i >= 0; i--)
                    {
                        CheckCancellationPeriodic(ref endBlockCounter, cancellationToken);
                        ip.StackStack.Push(items[i]);
                    }
                    break;
                }

            case 'u': // Stack Under Stack
                {
                    var n = ip.StackStack.Pop();
                    CheckInstructionCount(Math.Abs((long)n));
                    if (!ip.StackStack.HasSOSS)
                    {
                        ip.Delta = ip.Delta.Reflect();
                        break;
                    }
                    var underCounter = 0;
                    if (n > 0)
                        for (var i = 0; i < n; i++)
                        {
                            CheckCancellationPeriodic(ref underCounter, cancellationToken);
                            ip.StackStack.Push(ip.StackStack.PopSoss());
                        }
                    else if (n < 0)
                        for (long i = 0; i < -(long)n; i++)
                        {
                            CheckCancellationPeriodic(ref underCounter, cancellationToken);
                            ip.StackStack.PushSoss(ip.StackStack.Pop());
                        }
                    break;
                }

            // ── System info ──────────────────────────────────────────────────
            case 'y': // Get SysInfo
                {
                    var c = ip.StackStack.Pop();
                    PushSysInfo(ip, ips.Count, c);
                    break;
                }

            // ── Fingerprints ─────────────────────────────────────────────────
            case '(': // Load Semantics
                {
                    TrySwitchBracket(ip, cell, overrideCell);
                    var n = ip.StackStack.Pop();
                    CheckInstructionCount(Math.Max(0, n));
                    var handprint = 0;
                    var loadCounter = 0;
                    for (var i = 0; i < n; i++)
                    {
                        CheckCancellationPeriodic(ref loadCounter, cancellationToken);
                        handprint = (handprint << 8) | (ip.StackStack.Pop() & 0xFF);
                    }
                    if (!_fingerprintMap.TryGetValue(handprint, out var fingerprint))
                    {
                        ip.Delta = ip.Delta.Reflect();
                        break;
                    }
                    // Loaded semantics are per-IP state; charge them against
                    // the stack quota so repeated loads stay bounded.
                    _stackQuota.Charge(fingerprint.Instructions.Count);
                    foreach (var (letter, instruction) in fingerprint.Instructions)
                    {
                        if (!ip.Semantics.TryGetValue(letter, out var stack))
                            ip.Semantics[letter] = stack = new Stack<FingerprintInstructionDefinition>();
                        stack.Push(instruction);
                    }
                    ip.StackStack.Push(handprint);
                    ip.StackStack.Push(1); // Success
                    break;
                }

            case ')': // Unload Semantics
                {
                    TrySwitchBracket(ip, cell, overrideCell);
                    var n = ip.StackStack.Pop();
                    CheckInstructionCount(Math.Max(0, n));
                    var handprint = 0;
                    var unloadCounter = 0;
                    for (var i = 0; i < n; i++)
                    {
                        CheckCancellationPeriodic(ref unloadCounter, cancellationToken);
                        handprint = (handprint << 8) | (ip.StackStack.Pop() & 0xFF);
                    }
                    if (!_fingerprintMap.TryGetValue(handprint, out var fingerprint))
                    {
                        ip.Delta = ip.Delta.Reflect();
                        break;
                    }
                    foreach (var (letter, _) in fingerprint.Instructions)
                    {
                        if (ip.Semantics.TryGetValue(letter, out var stack) && stack.Count > 0)
                        {
                            stack.Pop();
                            _stackQuota.Release(1);
                        }
                    }
                    ip.StackStack.Push(handprint);
                    ip.StackStack.Push(1); // Success
                    break;
                }

            // ── Optional (reflect) ────────────────────────────────────────────
            case '=': // Execute (system exec)
                {
                    if (!_options.EnableSystemExecution)
                    {
                        HandleDisabledInstruction(ip, '=', nameof(FungeProcessorOptions.EnableSystemExecution));
                        break;
                    }
                    if (!TryPopZeroTerminatedString(ip.StackStack, out var command))
                    {
                        ip.Delta = ip.Delta.Reflect();
                        break;
                    }

                    ip.StackStack.Push(ExecuteSystemCommand(command));
                    break;
                }

            default:
                // A-Z with loaded semantics is dispatched by
                // StartInstruction before this core runs and never
                // reaches here. Unloaded A-Z reflects, and all other
                // characters are no-ops.
                if (cell is >= 'A' and <= 'Z')
                    ip.Delta = ip.Delta.Reflect();
                break;
        }
        return true;
    }

    static FungeVector PopVector(StackStack stack)
    {
        var z = stack.Pop();
        var y = stack.Pop();
        var x = stack.Pop();
        return new FungeVector(x, y, z);
    }

    static void PushVector(StackStack stack, FungeVector vector)
    {
        stack.Push(vector.X);
        stack.Push(vector.Y);
        stack.Push(vector.Z);
    }

    static bool TryPopZeroTerminatedString(StackStack stack, out string result)
    {
        var chars = new List<char>();
        while (true)
        {
            var value = stack.Pop();
            if (value == 0)
            {
                result = new string([.. chars]);
                return true;
            }

            if (value is < char.MinValue or > char.MaxValue)
            {
                result = string.Empty;
                return false;
            }

            chars.Add((char)value);
        }
    }

    bool TryInputFile(FungeVector leastPoint, string fileName, bool binaryMode, out FungeVector size)
    {
        size = new FungeVector(0, 0, 0);

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(fileName);
        }
        catch
        {
            return false;
        }

        var x = 0;
        var y = 0;
        var z = 0;
        var wroteAny = false;
        var maxX = 0;
        var maxY = 0;
        var maxZ = 0;

        foreach (var raw in bytes)
        {
            var cell = (int)raw;

            if (!binaryMode)
            {
                if (cell == '\r')
                    continue;
                if (cell == '\n')
                {
                    x = 0;
                    y++;
                    continue;
                }
                if (cell == '\f')
                {
                    x = 0;
                    y = 0;
                    z++;
                    continue;
                }
                if (cell is '\t' or '\v')
                    cell = ' ';
            }

            var pos = new FungeVector(leastPoint.X + x, leastPoint.Y + y, leastPoint.Z + z);
            _space.EnsureBounds(pos);

            if (binaryMode || cell != ' ')
                WriteSpaceCell(pos, cell);

            wroteAny = true;
            if (x > maxX) maxX = x;
            if (y > maxY) maxY = y;
            if (z > maxZ) maxZ = z;
            x++;
        }

        size = wroteAny ? new FungeVector(maxX, maxY, maxZ) : new FungeVector(0, 0, 0);
        return true;
    }

    bool TryOutputFile(FungeVector leastPoint, FungeVector size, string fileName, bool linearText)
    {
        var sx = Math.Max(0, size.X);
        var sy = Math.Max(0, size.Y);
        var sz = Math.Max(0, size.Z);

        // The output rectangle is materialized in memory; bound it by the
        // per-instruction cell limit when one is configured.
        CheckInstructionCount((long)(sx + 1) * (sy + 1) * (sz + 1));

        var rows = new List<string>();
        for (var z = 0; z <= sz; z++)
        {
            for (var y = 0; y <= sy; y++)
            {
                var chars = new char[sx + 1];
                for (var x = 0; x <= sx; x++)
                {
                    var c = _space[new FungeVector(leastPoint.X + x, leastPoint.Y + y, leastPoint.Z + z)];
                    chars[x] = c is >= char.MinValue and <= char.MaxValue ? (char)c : ' ';
                }

                var row = new string(chars);
                rows.Add(linearText ? row.TrimEnd(' ') : row);
            }

            if (z != sz)
                rows.Add("\f");
        }

        if (linearText)
        {
            while (rows.Count > 0 && rows[^1].Length == 0)
                rows.RemoveAt(rows.Count - 1);
        }

        var text = string.Join("\n", rows);
        var bytes = text.Select(static ch => (byte)(ch & 0xFF)).ToArray();

        try
        {
            File.WriteAllBytes(fileName, bytes);
            return true;
        }
        catch
        {
            return false;
        }
    }

    static int ExecuteSystemCommand(string command)
        => ExecuteSystemCommand(
            command,
            OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh",
            OperatingSystem.IsWindows() ? "/c" : "-c");

    // The shell is a parameter so tests can point it at a missing executable
    // and deterministically exercise the failure path.
    internal static int ExecuteSystemCommand(string command, string shell, string shellArgument)
    {
        try
        {
            var processStartInfo = new ProcessStartInfo
            {
                FileName = shell,
                UseShellExecute = false,
                RedirectStandardOutput = false,
                RedirectStandardError = false,
                CreateNoWindow = true,
            };
            processStartInfo.ArgumentList.Add(shellArgument);
            processStartInfo.ArgumentList.Add(command);

            using var process = Process.Start(processStartInfo)!;
            process.WaitForExit();
            return process.ExitCode;
        }
        catch
        {
            return -1;
        }
    }

    /// <summary>
    /// Pushes system information onto the TOSS of the given IP.
    /// If <paramref name="c"/> is greater than zero, only item <paramref name="c"/>
    /// (1-indexed from top) is left on the stack.
    /// </summary>
    void PushSysInfo(InstructionPointer ip, int _, int c)
    {
        // Build list of items in order: items[0] will be last-pushed (item 1 from top)
        List<int> items = [];

        // 1. Flags: /t + /i + /o + /= supported, reflecting the capability
        // gates so gated-off instructions are not advertised as available.
        items.Add(0x01
            | (_options.EnableFileInput ? 0x02 : 0)
            | (_options.EnableFileOutput ? 0x04 : 0)
            | (_options.EnableSystemExecution ? 0x08 : 0));
        // 2. Cell size in bytes
        items.Add(4);
        // 3. Interpreter handprint ("Fung" as big-endian int)
        items.Add(unchecked((int)0x46756E67u));
        // 4. Version (Funge-98 = 9800)
        items.Add(9800);
        // 5. Operating paradigm (1 = equivalent to C system() behavior)
        items.Add(1);
        // 6. Path separator
        items.Add(Path.DirectorySeparatorChar);
        // 7. Number of dimensions (3 = Trefunge)
        items.Add(3);
        // 8. IP unique ID
        items.Add(ip.Id);
        // 9. IP team number
        items.Add(0);
        // 10-12. IP position (X, Y, Z; Z on top)
        items.Add(ip.Position.X);
        items.Add(ip.Position.Y);
        items.Add(ip.Position.Z);
        // 13-15. IP delta (dX, dY, dZ; dZ on top)
        items.Add(ip.Delta.X);
        items.Add(ip.Delta.Y);
        items.Add(ip.Delta.Z);
        // 16-18. Storage offset (oX, oY, oZ; oZ on top)
        items.Add(ip.Offset.X);
        items.Add(ip.Offset.Y);
        items.Add(ip.Offset.Z);
        // 19-21. Least point of LSAB (minX, minY, minZ; minZ on top)
        items.Add(_space.MinX);
        items.Add(_space.MinY);
        items.Add(_space.MinZ);
        // 22-24. Greatest point relative to least point (max-min)
        items.Add(_space.MaxX - _space.MinX);
        items.Add(_space.MaxY - _space.MinY);
        items.Add(_space.MaxZ - _space.MinZ);

        var now = DateTime.Now;
        // 20. Current date: (year-1900)*256*256 + month*256 + day
        items.Add((now.Year - 1900) * 256 * 256 + now.Month * 256 + now.Day);
        // 21. Current time: HH*256*256 + MM*256 + SS
        items.Add(now.Hour * 256 * 256 + now.Minute * 256 + now.Second);
        // 22. Number of stacks in stack stack
        items.Add(ip.StackStack.StackCount);
        // 23+. Size of each stack (TOSS first)
        foreach (var stack in ip.StackStack.AllStacks)
            items.Add(stack.Count);
        // Command-line args: null-terminated strings, series terminated by extra null.
        foreach (var arg in _commandLineArguments)
        {
            foreach (var ch in arg)
                items.Add(ch);
            items.Add(0);
        }
        // Series terminator
        items.Add(0);

        // Environment variables: null-terminated strings, series terminated by extra null.
        foreach (var env in _environmentVariables)
        {
            foreach (var ch in env)
                items.Add(ch);
            items.Add(0);
        }
        // Series terminator
        items.Add(0);

        if (c > 0)
        {
            // y with positive c: keep only the c-th item from the top of the full stack.
            // This naturally allows "pick" behavior when c exceeds y's own payload length.
            int picked;
            if (c <= items.Count)
            {
                picked = items[c - 1];
            }
            else
            {
                var existing = ip.StackStack.TOSS.ToArray(); // top-first
                var idx = c - items.Count - 1;
                picked = idx < existing.Length ? existing[idx] : 0;
            }

            ip.StackStack.Push(picked);
        }
        else
        {
            // Push in reverse order so items[0] ends up on top (= item 1)
            for (var i = items.Count - 1; i >= 0; i--)
                ip.StackStack.Push(items[i]);
        }
    }

    void TrySwitchBracket(InstructionPointer ip, int cell, int? overrideCell)
    {
        if (!ip.SwitchMode || overrideCell is not null)
            return;

        // Callers only pass one of the six bracket cells, so the matching
        // opposite bracket is the neighbouring character in this list.
        const string brackets = "[]{}()";
        WriteSpaceCell(ip.Position, brackets[brackets.IndexOf((char)cell) ^ 1]);
    }
}
