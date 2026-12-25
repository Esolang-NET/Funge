using Esolang.Funge.Parser;
using Esolang.Funge.Processor;
using Esolang.Processor;
using System.Globalization;
using System.Text;

namespace Esolang.Funge.Interpreter.Step;

// Shared run/step engine for the dotnet-funge CLI and the
// dotnet-funge-mcp server. Both hosts execute through here with
// different FungeHostPolicy values, so step counting, waiting_input
// handling, state-token issuance, fingerprint-state capture, and
// result shapes are identical by construction; only the sandbox
// policy (gates, allowlist, limits) differs.
static class FungeStepEngine
{
    // Bounded state reporting, identical in both hosts.
    internal const int MaxStateInstructionPointers = 256;
    internal const int MaxStateStacksPerInstructionPointer = 32;
    internal const int MaxStateStackElementsPerStack = 256;
    internal const int MaxStateSpaceChanges = 256;

    // A state token resolved against the supplied source, fingerprints,
    // and input: the decoded data plus everything execution needs, or
    // the rejection (Data is still set when decoding succeeded, so
    // callers can report cumulative counters; TimedOut marks a decode
    // that exceeded the timeout budget).
    internal sealed record ResolvedStateToken(
        FungeStateTokenData? Data,
        string? Source,
        IFingerprint[]? Fingerprints,
        string[]? FingerprintNames,
        bool EffectiveInputClosed,
        string? Error,
        bool TimedOut);

    // Decodes a state token inside the timeout budget (base58
    // conversion of a large crafted token is quadratic-time; the CLI
    // passes no timeout budget but Ctrl+C still cancels) and resolves
    // the source and fingerprints against it, shared by run and step
    // resume in both hosts: embedded source must match a supplied
    // one, hash-only tokens require the source, fingerprints are
    // restored from the token and re-checked against the host policy
    // (MCP allowlist; a supplied set must match), enabled host-access
    // gates are rejected when the policy says so (MCP: the token is
    // unsigned, so a crafted token must not carry host access into
    // the sandbox; MCP requires stored gates disabled, as it issues
    // them. CLI: stored gates are audit information only — the
    // execution gates come from the invocation's --allow-* flags,
    // never from the token, so resuming a gates-enabled token
    // without the flags runs gate-disabled and warns on reflection), and
    // a stored inputClosed declaration accepts no appended input and
    // cannot be reopened. On success the caller owns the fingerprint
    // instances; on rejection any created instances are disposed.
    internal static ResolvedStateToken ResolveStateToken(
        string state,
        string? source,
        string input,
        string[]? suppliedFingerprintNames,
        bool? inputClosed,
        FungeHostPolicy policy,
        Func<string, string?>? validateSource,
        CancellationToken timeoutToken,
        CancellationToken cancellationToken,
        int? timeoutMs = null)
    {
        // A budget already exhausted before decoding starts reports
        // timeout without depending on how far the decoder gets
        // before its first cancellation check; this also lets tests
        // pre-cancel the budget instead of racing a short timer
        // against a huge crafted token.
        if (timeoutToken.IsCancellationRequested
            && !cancellationToken.IsCancellationRequested)
            return new ResolvedStateToken(null, null, null, null, false, null, true);
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, timeoutToken);
        // Timer resolution can lag the budget (notably on Windows),
        // so a decode that overran the budget but finished before
        // the timer fired still reports timeout, deterministically.
        var decodeStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        FungeStateTokenData data;
        bool tokenIncludesSource;
        try
        {
            (data, tokenIncludesSource) =
                FungeStateTokenCodec.Decode(state, linkedSource.Token);
        }
        catch (FungeStateTokenException ex)
        {
            if (timeoutMs is { } budget
                && System.Diagnostics.Stopwatch.GetElapsedTime(decodeStarted)
                    > TimeSpan.FromMilliseconds(budget)
                && !cancellationToken.IsCancellationRequested)
                return new ResolvedStateToken(null, null, null, null, false, null, true);
            return new ResolvedStateToken(null, null, null, null, false, ex.Message, false);
        }
        catch (OperationCanceledException) when (
            timeoutToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return new ResolvedStateToken(null, null, null, null, false, null, true);
        }

        ResolvedStateToken Reject(string error)
            => new(data, null, null, null, false, error, false);

        if (policy.RejectEnabledGates && data.Gates.AnyEnabled)
            return Reject(
                "state token enables host-access gates (system execution or file access) " +
                "that this host does not allow.");
        if (data.InputClosed && input.Length > 0)
            return Reject(
                "input was declared closed in the state token; appended input is not accepted.");
        if (data.InputClosed && inputClosed == false)
            return Reject(
                "input was declared closed in the state token and cannot be reopened.");
        var effectiveInputClosed = data.InputClosed || (inputClosed ?? false);
        string resolvedSource;
        if (tokenIncludesSource)
        {
            resolvedSource = data.Source!;
            if (validateSource?.Invoke(resolvedSource) is { } sourceError)
                return Reject($"state token source is invalid: {sourceError}");
            if (source is not null && source != resolvedSource)
                return Reject(
                    "source does not match the source embedded in the state token.");
        }
        else
        {
            if (source is null)
                return Reject(
                    "source is required: this state token embeds only a source hash " +
                    "(it was issued with includeStateSource false).");
            if (!FungeStateTokenCodec.SourceHash(source).SequenceEqual(data.SourceHash!))
                return Reject(
                    "source does not match the source hash embedded in the state token.");
            resolvedSource = source;
        }

        var fingerprintNames = data.Fingerprints.ToArray();
        if (fingerprintNames.Length > 64
            || fingerprintNames.Distinct(StringComparer.Ordinal).Count()
                != fingerprintNames.Length)
            return Reject(
                "state token fingerprints are not allowed: duplicate or too many " +
                "fingerprint names.");
        var fingerprintInstances = new List<IFingerprint>();
        foreach (var name in fingerprintNames)
        {
            if (policy.AllowedFingerprintNames is { } allowed && !allowed.Contains(name))
            {
                DisposeCreated();
                return Reject(
                    $"state token fingerprints are not allowed: {policy.FingerprintNotAllowedError!(name)}");
            }
            if (FingerprintFactory.Create(name) is not { } instance)
            {
                DisposeCreated();
                return Reject(
                    $"state token fingerprints are not allowed: unknown fingerprint '{name}'.");
            }
            fingerprintInstances.Add(instance);
        }
        if (suppliedFingerprintNames is not null
            && !suppliedFingerprintNames.OrderBy(static name => name, StringComparer.Ordinal)
                .SequenceEqual(fingerprintNames.OrderBy(static name => name, StringComparer.Ordinal)))
        {
            DisposeCreated();
            return Reject(
                "fingerprints do not match the fingerprints embedded in the state token; " +
                "omit fingerprints to use the token's set.");
        }

        void DisposeCreated()
        {
            foreach (var instance in fingerprintInstances)
            {
                if (instance is IDisposable disposable)
                    disposable.Dispose();
            }
        }

        return new ResolvedStateToken(
            data, resolvedSource, [.. fingerprintInstances], fingerprintNames,
            effectiveInputClosed, null, false);
    }

    // Captures and encodes the resumable state at the current stop,
    // shared by run and step in both hosts. Must be called before the
    // run enumerator is disposed (or, for step_limit/timeout stops,
    // while the processor's boundary snapshot is still available),
    // and before the fingerprint instances are disposed. The issued
    // token carries the gates the execution ran with as audit
    // information: MCP always passes them disabled (and rejects
    // enabled gates on resume), the CLI passes its --allow-* flags,
    // so a CLI token issued with a gate enabled is rejected by MCP,
    // while a CLI token issued without flags carries no enabled
    // gates (gt empty) and resumes in MCP. Stored gates never
    // enable host access on resume in either host.
    internal static (string? Token, string? UnavailableReason,
        IReadOnlyList<FungeFingerprintState>? CapturedFingerprintStates) IssueStateToken(
        FungeProcessor processor,
        string source,
        string[]? fingerprintNames,
        bool includeStateSource,
        long inputConsumed,
        bool inputClosed,
        FungeStateTokenGates gates,
        CancellationToken cancellationToken,
        TimeSpan? encodeTimeout = null)
    {
        if (!processor.TryCaptureExecutionState(out var captured, out var reason))
            return (null, reason, null);
        var data = new FungeStateTokenData(
            includeStateSource ? source : null,
            includeStateSource ? null : FungeStateTokenCodec.SourceHash(source),
            fingerprintNames ?? [],
            captured!.Steps,
            inputConsumed,
            inputClosed,
            gates,
            captured);
        string? encoded;
        // Encoding gets its own budget linked only to the caller:
        // on the timeout paths the execution token is already
        // cancelled, and issuance must still complete.
        using var encodeSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken);
        var budget = encodeTimeout ?? TimeSpan.FromSeconds(5);
        if (budget <= TimeSpan.Zero)
            encodeSource.Cancel();
        else
            encodeSource.CancelAfter(budget);
        try
        {
            encoded = FungeStateTokenCodec.Encode(data, includeStateSource, encodeSource.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, "The execution timed out while issuing a state token.",
                captured.FingerprintStates);
        }
        return encoded is not null
            ? (encoded, null, captured.FingerprintStates)
            : (null, "The execution state is too large to encode as a state token.",
                captured.FingerprintStates);
    }

    // On stops where the enumerator has already unwound
    // (step_limit, post-loop timeout), termination cleanup may have
    // cleared per-IP fingerprint state on the live instances;
    // report the boundary state the token holds instead.
    static void CaptureFromToken(
        bool fromToken,
        IReadOnlyList<FungeFingerprintState>? capturedStates,
        FungeHostPolicy policy,
        ref Dictionary<string, string>? capturedFingerprintState,
        ref FungeFingerprintStateUnavailable[]? capturedFingerprintStateUnavailable)
    {
        if (fromToken && capturedStates is not null && capturedFingerprintState is null)
            (capturedFingerprintState, capturedFingerprintStateUnavailable) =
                FingerprintStateText.FromCapturedEntries(capturedStates, policy);
    }

    // Runs from the start (Resume null) or from a decoded state
    // token for up to maxSteps more steps in this call (null =
    // unlimited, CLI only). Output and input are this call's
    // increment on a resume; steps and inputConsumed in the result
    // are cumulative. When InputClosed is false (CLI only; MCP
    // funge_run always declares input complete) exhausting the input
    // stops with waiting_input instead of reflecting, and output /
    // input consumption are committed only when their step completes
    // (step events are enabled for that mode), exactly as in
    // StepCore, so a waiting stop resumes without duplicating the
    // partial step. The issued token stores the input-closed
    // declaration only once the supplied input was fully consumed.
    internal static async Task<FungeRunResult> RunAsync(
        FungeExecutionRequest request, long? maxSteps)
    {
        var source = request.Source;
        var input = request.Input;
        var fingerprints = request.Fingerprints;
        var resume = request.Resume;
        var cancellationToken = request.CancellationToken;
        var gates = GatesFor(request);
        using var timeoutSource = request.TimeoutToken is null && request.TimeoutMs is { } timeoutMs
            ? new CancellationTokenSource(timeoutMs)
            : null;
        var effectiveTimeoutToken = request.TimeoutToken ?? timeoutSource?.Token ?? CancellationToken.None;
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, effectiveTimeoutToken);
        var token = linkedSource.Token;

        var output = new StringBuilder();
        var outputBytes = 0;
        var pendingOutput = new StringBuilder();
        var pendingOutputBytes = 0;
        var truncated = false;
        int? exitCode = null;
        string status;
        string? error = null;
        string? stateToken = null;
        string? stateTokenUnavailableReason = null;
        Dictionary<string, string>? capturedFingerprintState = null;
        FungeFingerprintStateUnavailable[]? capturedFingerprintStateUnavailable = null;

        var initialSteps = resume?.Steps ?? 0;
        var inputIndex = 0;
        var committedInputIndex = 0;
        var warnings = new List<FungeStateWarning>();
        FungeContext? context = null;
        FungeProcessor? processor = null;
        var executionStarted = false;
        try
        {
            // Fresh space per call: p rewrites stay inside this
            // execution, or form the starting space a restored state
            // diffs against. The step limit is cumulative in the
            // context, so offset it by the resumed step count to
            // bound this call to maxSteps more steps.
            var space = FungeParser.Parse(source, token);
            context = CreateContext(space, request,
                maxSteps is { } limit ? SaturatingAdd(initialSteps, limit) : null,
                warnings);
            processor = new FungeProcessor(context);
            if (resume is not null)
            {
                try
                {
                    processor.RestoreExecutionState(resume.ExecutionState, token);
                }
                catch (Exception ex) when (ex is ArgumentException
                    or FungeResourceLimitException)
                {
                    // A crafted token whose state is malformed or over
                    // the resource limits (the allowlist and gates are
                    // re-applied here, so FILE and friends cannot be
                    // smuggled in through semantics).
                    return Result("invalid_request", null, truncated,
                        $"state token cannot be restored: {ex.Message}",
                        initialSteps, null, null, null);
                }
            }
            if (FingerprintStateText.Restore(
                    request.FingerprintState, fingerprints, request.Policy) is { } fingerprintStateError)
            {
                return Result("invalid_request", null, truncated,
                    fingerprintStateError, initialSteps, null, null, null);
            }
            executionStarted = true;
            await foreach (var ioEvent in processor
                .RunAsyncEnumerable(emitStepEvents: !request.InputClosed, cancellationToken: token)
                .ConfigureAwait(false))
            {
                if (ioEvent is IOEvent.StepEvent)
                {
                    // Waiting-input mode only: the step completed, so
                    // its buffered output and input consumption count.
                    output.Append(pendingOutput);
                    outputBytes += pendingOutputBytes;
                    pendingOutput.Clear();
                    pendingOutputBytes = 0;
                    committedInputIndex = inputIndex;
                    continue;
                }
                // Stop acting on I/O events once the timeout has
                // fired; the post-loop handling below reports the
                // timeout and issues the boundary token.
                if (effectiveTimeoutToken.IsCancellationRequested
                    && !cancellationToken.IsCancellationRequested)
                    break;
                cancellationToken.ThrowIfCancellationRequested();
                var outputText = ioEvent switch
                {
                    IOEvent.OutputCharEvent outputChar => outputChar.Output.ToString(),
                    IOEvent.OutputIntEvent outputInt => outputInt.Output.ToString(CultureInfo.InvariantCulture),
                    IOEvent.OutputStringEvent or IOEvent.OutputLineEvent
                        => ioEvent is IOEvent.OutputLineEvent line ? line.Output + "\n" : ((IOEvent.OutputStringEvent)ioEvent).Output,
                    _ => null,
                };
                if (outputText is not null)
                {
                    var fits = request.InputClosed
                        ? TryAppend(output, outputText, request.MaxOutputBytes, ref outputBytes)
                        : TryAppend(pendingOutput, outputText,
                            request.MaxOutputBytes is { } max ? max - outputBytes : null,
                            ref pendingOutputBytes);
                    if (!fits)
                    {
                        truncated = true;
                        // Mid-instruction stop: capture declines with
                        // the reason, as in step mode.
                        (stateToken, stateTokenUnavailableReason) = IssueToken();
                        return Result("output_limit", null, truncated,
                            $"Output limit of {request.MaxOutputBytes} bytes reached.",
                            context.Steps, null, stateToken, stateTokenUnavailableReason);
                    }
                    continue;
                }

                switch (ioEvent)
                {
                    case IOEvent.InputCharEvent inputChar:
                        if (inputIndex < input.Length)
                            inputChar.Write(input[inputIndex++]);
                        else if (!request.InputClosed)
                            return WaitingResult("char");
                        break;
                    case IOEvent.InputIntEvent inputInt:
                        if (inputIndex >= input.Length
                            || input.IndexOf('\n', inputIndex) < 0)
                        {
                            if (!request.InputClosed)
                                return WaitingResult("int");
                            if (TryReadInputInt(input, ref inputIndex, out var finalValue))
                                inputInt.Write(finalValue);
                        }
                        else if (TryReadInputInt(input, ref inputIndex, out var value))
                        {
                            inputInt.Write(value);
                        }
                        break;
                    case IOEvent.InputLineEvent inputLine:
                        if (inputIndex >= input.Length
                            || input.IndexOf('\n', inputIndex) < 0)
                        {
                            if (!request.InputClosed)
                                return WaitingResult("line");
                            if (TryReadInputLine(input, ref inputIndex) is { } finalLine)
                                inputLine.Write(finalLine);
                        }
                        else if (TryReadInputLine(input, ref inputIndex) is { } line)
                        {
                            inputLine.Write(line);
                        }
                        break;
                    case IOEvent.EndEvent end:
                        exitCode = end.ExitCode;
                        break;
                }
            }

            // The processor yields a normal End event even when cancelled, so
            // distinguish timeout by our own cancellation state. The
            // cancelled-boundary snapshot the processor took lets a
            // timeout between steps still issue a token.
            if (effectiveTimeoutToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                throw new OperationCanceledException(effectiveTimeoutToken);
            cancellationToken.ThrowIfCancellationRequested();
            status = "completed";
        }
        catch (OperationCanceledException) when (effectiveTimeoutToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            status = "timeout";
            exitCode = null;
            error = TimeoutError(request);
            // The cancelled-boundary snapshot the processor took
            // lets a timeout between steps still issue a token;
            // mid-instruction capture declines with its reason.
            if (stateToken is null && executionStarted)
                (stateToken, stateTokenUnavailableReason) = IssueToken(fromToken: true);
            if (stateToken is null)
                stateTokenUnavailableReason ??=
                    "No resumable state was captured before the timeout.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (FungeStepLimitException)
        {
            status = "step_limit";
            exitCode = null;
            error = $"Step limit of {maxSteps} reached.";
            // The processor snapshot the boundary state before the
            // exception unwound (declining inside nested k), so the
            // run can continue from here in run or step mode.
            (stateToken, stateTokenUnavailableReason) = IssueToken(fromToken: true);
        }
        catch (Exception ex)
        {
            // Includes FungeResourceLimitException for resource-limit
            // breaches; its message states the limit. Gated = / i / o
            // reflect with a warning instead of throwing (see
            // CreateContext). An OperationCanceledException
            // unrelated to host cancellation or the timeout also lands here
            // as runtime_error.
            status = "runtime_error";
            exitCode = null;
            error = ex.Message;
            if (executionStarted)
                stateTokenUnavailableReason =
                    "The execution failed mid-instruction, so no resumable state is available.";
        }
        finally
        {
            // Capture before disposal: FILE/SOCK decline while their
            // handles are open, and disposal would close them first.
            if (executionStarted && capturedFingerprintState is null)
                (capturedFingerprintState, capturedFingerprintStateUnavailable) =
                    FingerprintStateText.Capture(fingerprints, request.Policy);
            await FingerprintFactory.DisposeAsync(fingerprints).ConfigureAwait(false);
        }
        return Result(status, exitCode, truncated, error,
            executionStarted ? context!.Steps : initialSteps,
            null, stateToken, stateTokenUnavailableReason);

        long CumulativeInputConsumed()
            => (resume?.InputConsumed ?? 0)
                + (request.InputClosed ? inputIndex : committedInputIndex);

        // The input-closed declaration is stored only once the
        // supplied input was fully consumed: the token carries only
        // inputConsumed, not the unconsumed tail, so while a tail
        // remains the token stays open and the tail can be
        // re-supplied on resume (declaring it complete again there).
        (string? Token, string? UnavailableReason) IssueToken(bool fromToken = false)
        {
            var (token, reason, capturedStates) = IssueStateToken(
                processor!, source, request.FingerprintNames,
                request.IncludeStateSource, CumulativeInputConsumed(),
                request.InputClosed && inputIndex == input.Length,
                gates, cancellationToken);
            CaptureFromToken(fromToken, capturedStates, request.Policy,
                ref capturedFingerprintState, ref capturedFingerprintStateUnavailable);
            return (token, reason);
        }

        FungeRunResult WaitingResult(string kind)
        {
            (stateToken, stateTokenUnavailableReason) = IssueToken();
            return Result("waiting_input", null, truncated, null,
                context!.Steps, Waiting(context, kind),
                stateToken, stateTokenUnavailableReason);
        }

        FungeRunResult Result(
            string resultStatus, int? resultExitCode, bool resultTruncated,
            string? resultError, long steps, FungeStepWaitingForInput? waitingForInput,
            string? resultStateToken, string? resultStateTokenUnavailableReason)
        {
            // Fingerprint state is captured at result construction:
            // for stops inside the run loop that is still at the step
            // boundary, before the enumerator is disposed and
            // termination cleanup can clear per-IP fingerprint state.
            // invalid_request never executed, so it reports none.
            if (resultStatus != "invalid_request" && capturedFingerprintState is null)
                (capturedFingerprintState, capturedFingerprintStateUnavailable) =
                    FingerprintStateText.Capture(fingerprints, request.Policy);
            return new FungeRunResult(resultStatus, output.ToString(), resultExitCode,
                resultTruncated, resultError, steps, CumulativeInputConsumed(),
                resultStateToken, resultStateTokenUnavailableReason, waitingForInput,
                capturedFingerprintState ?? [],
                capturedFingerprintStateUnavailable ?? [])
            {
                Warnings = [.. warnings],
            };
        }
    }

    // Executes up to the cumulative requestedSteps, either from the
    // start (Resume null) or from a decoded state token.
    internal static async Task<FungeStepResult> StepAsync(
        FungeExecutionRequest request, long requestedSteps)
    {
        var source = request.Source;
        var input = request.Input;
        var fingerprints = request.Fingerprints;
        var inputClosed = request.InputClosed;
        var resume = request.Resume;
        var cancellationToken = request.CancellationToken;
        var gates = GatesFor(request);
        using var timeoutSource = request.TimeoutToken is null && request.TimeoutMs is { } timeoutMs
            ? new CancellationTokenSource(timeoutMs)
            : null;
        var effectiveTimeoutToken = request.TimeoutToken ?? timeoutSource?.Token ?? CancellationToken.None;
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, effectiveTimeoutToken);
        var token = linkedSource.Token;

        // Output is committed only when its step completes: output of a
        // step stopped by waiting_input, output_limit, or timeout is
        // not reported, matching the completed-step count. A single
        // step can produce several output events (for example .
        // yields the integer and then the trailing space), so they are
        // buffered until the step event. On a resume call the output
        // and input are the increments since the token, while steps
        // and inputConsumed stay cumulative.
        var output = new StringBuilder();
        var outputBytes = 0;
        var pendingOutput = new StringBuilder();
        var pendingOutputBytes = 0;
        var truncated = false;
        int? exitCode = null;
        var initialSteps = resume?.Steps ?? 0;
        var completedSteps = initialSteps;
        var inputIndex = 0;
        // Input consumption is committed only when its step completes,
        // like output: input read by a step stopped by waiting_input,
        // output_limit, timeout, or runtime_error is not reported.
        var committedInputIndex = 0;
        string status;
        string? error = null;
        string? stateToken = null;
        string? stateTokenUnavailableReason = null;
        Dictionary<string, string>? capturedFingerprintState = null;
        FungeFingerprintStateUnavailable[]? capturedFingerprintStateUnavailable = null;
        var warnings = new List<FungeStateWarning>();

        FungeContext? context = null;
        FungeProcessor? processor = null;
        var executionStarted = false;
        try
        {
            // Fresh space per call: re-execution from the start, or the
            // starting space a restored state diffs against.
            var space = FungeParser.Parse(source, token);
            context = CreateContext(space, request, maxSteps: null, warnings);
            processor = new FungeProcessor(context);
            if (resume is not null)
            {
                try
                {
                    processor.RestoreExecutionState(resume.ExecutionState, token);
                }
                catch (Exception ex) when (ex is ArgumentException
                    or FungeResourceLimitException)
                {
                    // A crafted token whose state is malformed or over
                    // the resource limits (the allowlist and gates are
                    // re-applied here, so FILE and friends cannot be
                    // smuggled in through semantics).
                    return Result("invalid_request", output, initialSteps, requestedSteps,
                        truncated, resume.InputConsumed, null, null, null,
                        $"state token cannot be restored: {ex.Message}", null, null);
                }
            }
            if (FingerprintStateText.Restore(
                    request.FingerprintState, fingerprints, request.Policy) is { } fingerprintStateError)
            {
                return Result("invalid_request", output, initialSteps, requestedSteps,
                    truncated, resume?.InputConsumed ?? 0, null, null, null,
                    fingerprintStateError, null, null);
            }
            if (requestedSteps == initialSteps)
            {
                // Observing the initial (or token) state; the program
                // is not executed even if it would terminate
                // immediately.
                (stateToken, stateTokenUnavailableReason) = IssueStateToken();
                return Result("paused", output, completedSteps, requestedSteps, truncated,
                    CumulativeInputConsumed(), null, null,
                    resume is null
                        ? BuildState(context)
                        : BuildState(resume.ExecutionState),
                    null, stateToken, stateTokenUnavailableReason);
            }

            executionStarted = true;
            await foreach (var ioEvent in processor
                .RunAsyncEnumerable(emitStepEvents: true, cancellationToken: token)
                .ConfigureAwait(false))
            {
                if (ioEvent is IOEvent.StepEvent stepEvent)
                {
                    completedSteps = stepEvent.Steps;
                    // The step completed, so its buffered output counts.
                    output.Append(pendingOutput);
                    outputBytes += pendingOutputBytes;
                    pendingOutput.Clear();
                    pendingOutputBytes = 0;
                    committedInputIndex = inputIndex;
                    if (completedSteps >= requestedSteps)
                    {
                        (stateToken, stateTokenUnavailableReason) = IssueStateToken();
                        return Result("paused", output, completedSteps, requestedSteps,
                            truncated, CumulativeInputConsumed(), null, null,
                            BuildState(context), null,
                            stateToken, stateTokenUnavailableReason);
                    }
                    // Checked here too, not only before I/O events: a
                    // timeout that fired during a non-I/O step must
                    // stop at this boundary instead of resuming the
                    // processor for the post-step advance. Returning
                    // directly (instead of throwing) captures the
                    // resumable state before the enumerator is disposed.
                    if (effectiveTimeoutToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                        return TimeoutResult();
                    cancellationToken.ThrowIfCancellationRequested();
                    continue;
                }

                // Timeout / caller cancellation is checked at every
                // event boundary (after a step event has been counted,
                // before an I/O event is acted on). An I/O step stopped
                // this way contributes neither input consumption nor
                // output. Capture declines mid-instruction, except
                // at an input event, where the pre-instruction
                // snapshot resumes cleanly.
                if (effectiveTimeoutToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested) return TimeoutResult();
                cancellationToken.ThrowIfCancellationRequested();

                switch (ioEvent)
                {
                    case IOEvent.InputCharEvent inputChar:
                        if (inputIndex < input.Length)
                            inputChar.Write(input[inputIndex++]);
                        else if (!inputClosed)
                        {
                            // Stop with the input step unexecuted; the
                            // instruction does not reflect.
                            (stateToken, stateTokenUnavailableReason) = IssueStateToken();
                            return Result("waiting_input", output, completedSteps, requestedSteps,
                                truncated, CumulativeInputConsumed(), Waiting(context, "char"), null,
                                BuildState(context), null,
                                stateToken, stateTokenUnavailableReason);
                        }
                        // inputClosed: write nothing (EOF reflects).
                        break;
                    case IOEvent.InputIntEvent inputInt:
                        if (inputIndex >= input.Length)
                        {
                            if (!inputClosed)
                            {
                                (stateToken, stateTokenUnavailableReason) = IssueStateToken();
                                return Result("waiting_input", output, completedSteps, requestedSteps,
                                    truncated, CumulativeInputConsumed(), Waiting(context, "int"), null,
                                    BuildState(context), null,
                                    stateToken, stateTokenUnavailableReason);
                            }
                            // inputClosed: write nothing (EOF reflects).
                        }
                        else if (input.IndexOf('\n', inputIndex) < 0 && !inputClosed)
                        {
                            // The final line is not newline-terminated
                            // yet, so it is not consumed: appending the
                            // rest of the line and resuming reads it
                            // whole.
                            (stateToken, stateTokenUnavailableReason) = IssueStateToken();
                            return Result("waiting_input", output, completedSteps, requestedSteps,
                                truncated, CumulativeInputConsumed(), Waiting(context, "int"), null,
                                BuildState(context), null,
                                stateToken, stateTokenUnavailableReason);
                        }
                        else if (TryReadInputInt(input, ref inputIndex, out var value))
                        {
                            inputInt.Write(value);
                        }
                        // An unparsable line is consumed and reflects,
                        // as in funge_run.
                        break;
                    case IOEvent.InputLineEvent inputLine:
                        if (inputIndex >= input.Length)
                        {
                            if (!inputClosed)
                            {
                                (stateToken, stateTokenUnavailableReason) = IssueStateToken();
                                return Result("waiting_input", output, completedSteps, requestedSteps,
                                    truncated, CumulativeInputConsumed(), Waiting(context, "line"), null,
                                    BuildState(context), null,
                                    stateToken, stateTokenUnavailableReason);
                            }
                            // inputClosed: write nothing (EOF reflects).
                        }
                        else if (input.IndexOf('\n', inputIndex) < 0 && !inputClosed)
                        {
                            (stateToken, stateTokenUnavailableReason) = IssueStateToken();
                            return Result("waiting_input", output, completedSteps, requestedSteps,
                                truncated, CumulativeInputConsumed(), Waiting(context, "line"), null,
                                BuildState(context), null,
                                stateToken, stateTokenUnavailableReason);
                        }
                        else if (TryReadInputLine(input, ref inputIndex) is { } line)
                        {
                            inputLine.Write(line);
                        }
                        break;
                    case IOEvent.OutputCharEvent or IOEvent.OutputIntEvent
                        or IOEvent.OutputStringEvent or IOEvent.OutputLineEvent:
                        var outputText = ioEvent switch
                        {
                            IOEvent.OutputCharEvent outputChar => outputChar.Output.ToString(),
                            IOEvent.OutputIntEvent outputInt => outputInt.Output.ToString(CultureInfo.InvariantCulture),
                            _ => ioEvent is IOEvent.OutputLineEvent outputLine ? outputLine.Output + "\n" : ((IOEvent.OutputStringEvent)ioEvent).Output,
                        };
                        if (!TryAppend(pendingOutput, outputText,
                                request.MaxOutputBytes is { } max ? max - outputBytes : null,
                                ref pendingOutputBytes))
                        {
                            truncated = true;
                            (stateToken, stateTokenUnavailableReason) = IssueStateToken();
                            return Result("output_limit", output, completedSteps, requestedSteps,
                                truncated, CumulativeInputConsumed(), null, null, BuildState(context),
                                $"Output limit of {request.MaxOutputBytes} bytes reached.",
                                stateToken, stateTokenUnavailableReason);
                        }
                        break;
                    case IOEvent.EndEvent end:
                        exitCode = end.ExitCode;
                        break;
                }
            }

            // The processor yields a normal End event even when
            // cancelled between steps; capture the boundary state it
            // snapshot before reporting the timeout. Cancellation
            // that struck after the program ended but before this
            // point is reported the same way, without a token.
            if (effectiveTimeoutToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested) return TimeoutResult(fromToken: true);
            cancellationToken.ThrowIfCancellationRequested();
            status = "completed";
        }
        catch (OperationCanceledException) when (effectiveTimeoutToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            status = "timeout";
            exitCode = null;
            error = TimeoutError(request);
            if (stateToken is null)
                stateTokenUnavailableReason ??=
                    "No resumable state was captured before the timeout.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Includes FungeResourceLimitException for resource-limit
            // breaches. Gated = / i / o reflect with a warning instead
            // of throwing (see CreateContext).
            status = "runtime_error";
            exitCode = null;
            error = ex.Message;
            if (executionStarted)
                stateTokenUnavailableReason =
                    "The execution failed mid-instruction, so no resumable state is available.";
        }
        finally
        {
            if (executionStarted && capturedFingerprintState is null)
                (capturedFingerprintState, capturedFingerprintStateUnavailable) =
                    FingerprintStateText.Capture(fingerprints, request.Policy);
            await FingerprintFactory.DisposeAsync(fingerprints).ConfigureAwait(false);
        }
        return Result(status, output,
            completedSteps, requestedSteps,
            truncated, CumulativeInputConsumed(), null, exitCode,
            executionStarted ? BuildState(context!) : null, error,
            stateToken, stateTokenUnavailableReason);

        long CumulativeInputConsumed()
            => (resume?.InputConsumed ?? 0) + committedInputIndex;

        // Captures and encodes the resumable state at the current stop.
        // Must be called before the run enumerator is disposed, while
        // the processor is still stopped at the boundary.
        (string? Token, string? UnavailableReason) IssueStateToken(bool fromToken = false)
        {
            var (token, reason, capturedStates) = FungeStepEngine.IssueStateToken(
                processor!, source, request.FingerprintNames,
                request.IncludeStateSource, CumulativeInputConsumed(),
                // Stored only once the supplied input was fully
                // consumed, as in RunAsync: an unconsumed tail is not
                // in the token and must be re-suppliable on resume.
                inputClosed && committedInputIndex == input.Length,
                gates, cancellationToken);
            CaptureFromToken(fromToken, capturedStates, request.Policy,
                ref capturedFingerprintState, ref capturedFingerprintStateUnavailable);
            return (token, reason);
        }

        FungeStepResult TimeoutResult(bool fromToken = false)
        {
            (stateToken, stateTokenUnavailableReason) = IssueStateToken(fromToken);
            return Result("timeout", output, completedSteps, requestedSteps,
                truncated, CumulativeInputConsumed(), null, null,
                BuildState(context!),
                TimeoutError(request),
                stateToken, stateTokenUnavailableReason);
        }

        FungeStepResult Result(
            string resultStatus,
            StringBuilder resultOutput,
            long steps,
            long resultRequestedSteps,
            bool resultTruncated,
            long inputConsumed,
            FungeStepWaitingForInput? waitingForInput,
            int? resultExitCode,
            FungeStepState? state,
            string? resultError,
            string? resultStateToken,
            string? resultStateTokenUnavailableReason)
        {
            // Captured at result construction, as in RunAsync:
            // boundary stops capture before enumerator disposal and
            // termination cleanup; invalid_request reports none.
            if (resultStatus != "invalid_request" && capturedFingerprintState is null)
                (capturedFingerprintState, capturedFingerprintStateUnavailable) =
                    FingerprintStateText.Capture(fingerprints, request.Policy);
            return new FungeStepResult(resultStatus, resultOutput.ToString(), steps,
                resultRequestedSteps, resultTruncated, inputConsumed, waitingForInput,
                resultExitCode, state, resultError, resultStateToken,
                resultStateTokenUnavailableReason,
                capturedFingerprintState ?? [],
                capturedFingerprintStateUnavailable ?? [])
            {
                Warnings = [.. warnings],
            };
        }
    }

    // The awaited-input report for a waiting_input stop. Which
    // instruction is waiting comes from the context, where the
    // processor publishes it before the handler runs (core & / ~
    // always, BASE I / STRN I from their declared descriptor).
    static FungeStepWaitingForInput Waiting(FungeContext context, string kind)
    {
        var waiting = context.WaitingForInput;
        return waiting.Count == 0
            ? new FungeStepWaitingForInput(kind, null, null, null, null)
            : new FungeStepWaitingForInput(
                kind,
                waiting[0].InstructionPointerId,
                waiting[0].Cell,
                CellChar(waiting[0].Cell),
                Position(waiting[0].Position));
    }

    static string? CellChar(int cell)
        => cell is >= 32 and <= 126 ? ((char)cell).ToString() : null;

    static FungeStepPosition Position(Esolang.Funge.Parser.FungeVector vector)
        => new(vector.X, vector.Y, vector.Z);

    static FungeStepLastStep StepInfo(FungeStepInfo info)
        => new(
            info.InstructionPointerId,
            info.Cell,
            CellChar(info.Cell),
            Position(info.Position),
            info.MayWaitForInput,
            info.Descriptor is not null);

    // Bounded state capture: the reporting limits are applied in
    // CaptureState, so the returned state stays small however large
    // the stack stack or space grew (the space diff itself still
    // scans the stored cells to count and sort the changes).
    static FungeStepState BuildState(FungeContext context)
    {
        var snapshot = context.CaptureState(
            MaxStateInstructionPointers,
            MaxStateStacksPerInstructionPointer,
            MaxStateStackElementsPerStack,
            MaxStateSpaceChanges);
        return new FungeStepState(
            snapshot.LastStep is { } lastStep ? StepInfo(lastStep) : null,
            [.. snapshot.InstructionPointers.Select(static ip => new FungeStepInstructionPointer(
                ip.Id,
                Position(ip.Position),
                Position(ip.Delta),
                Position(ip.Offset),
                ip.StringMode,
                ip.IsStopped,
                [.. ip.Modes],
                [.. ip.StackStack.Select(static stack => stack.ToArray())],
                [.. ip.StackDepths],
                ip.StackCount,
                ip.StackTruncated,
                [.. ip.Semantics]))],
            snapshot.InstructionPointerCount,
            [.. snapshot.SpaceChanges.Select(static change => new FungeStepSpaceChange(
                Position(change.Position), change.Cell, CellChar(change.Cell)))],
            snapshot.SpaceChangeCount,
            [.. snapshot.WaitingForInput.Select(StepInfo)]);
    }

    // Bounded display state for a token observed without executing
    // (advanceSteps 0): instruction pointers sit at the next cell they
    // will execute, and there is no last step. Truncation matches
    // BuildState(FungeContext).
    static FungeStepState BuildState(FungeExecutionState executionState)
    {
        var instructionPointers = executionState.InstructionPointers
            .Take(MaxStateInstructionPointers)
            .Select(static ip =>
            {
                var shownStacks = ip.StackStack
                    .Skip(Math.Max(0, ip.StackStack.Count - MaxStateStacksPerInstructionPointer))
                    .ToArray();
                var modes = new List<string>();
                if (ip.HoverMode)
                    modes.Add("hover");
                if (ip.InvertMode)
                    modes.Add("invert");
                if (ip.QueueMode)
                    modes.Add("queue");
                if (ip.SwitchMode)
                    modes.Add("switch");
                return new FungeStepInstructionPointer(
                    ip.Id,
                    Position(ip.Position),
                    Position(ip.Delta),
                    Position(ip.Offset),
                    ip.StringMode,
                    IsStopped: false,
                    [.. modes],
                    [.. shownStacks.Select(static stack => stack
                        .Skip(Math.Max(0, stack.Count - MaxStateStackElementsPerStack))
                        .ToArray())],
                    [.. shownStacks.Select(static stack => stack.Count)],
                    ip.StackStack.Count,
                    shownStacks.Length < ip.StackStack.Count
                        || shownStacks.Any(static stack =>
                            stack.Count > MaxStateStackElementsPerStack),
                    [.. ip.Semantics.Select(static semantics => semantics.Letter.ToString()).OrderBy(static letter => letter, StringComparer.Ordinal)]);
            })
            .ToArray();
        return new FungeStepState(
            LastStep: null,
            instructionPointers,
            executionState.InstructionPointers.Count,
            [.. executionState.SpaceChanges
                .Take(MaxStateSpaceChanges)
                .Select(static change => new FungeStepSpaceChange(
                    Position(change.Position), change.Cell, CellChar(change.Cell)))],
            executionState.SpaceChanges.Count,
            WaitingForInput: []);
    }

    // Gates the execution runs with (and issued tokens carry as
    // audit information): decided by the host invocation alone (MCP
    // always None; CLI the --allow-* flags), never by a resumed
    // token's stored gates. A rejecting host policy (MCP) also
    // clamps the request gates to None here, so the sandbox
    // invariant does not depend on the caller passing None.
    static FungeStateTokenGates GatesFor(FungeExecutionRequest request)
        => request.Policy.RejectEnabledGates
            ? FungeStateTokenGates.None
            : request.Gates;

    static string TimeoutError(FungeExecutionRequest request)
        => request.TimeoutMs is { } timeoutMs
            ? $"Execution timed out after {timeoutMs} ms."
            : "Execution timed out.";

    // Cumulative step counts saturate instead of overflowing when a
    // caller passes an unbounded increment (CLI --max-steps /
    // --advance-steps) on top of a token's step count.
    internal static long SaturatingAdd(long left, long right)
        => left > long.MaxValue - right ? long.MaxValue : left + right;

    // Execution context shared by run and step: gates, arguments /
    // environment for y, and resource limits come from the host
    // policy and request. maxSteps is the run limit; step passes
    // null and stops on the step event count instead, because the
    // limit counts started steps and would fire inside nested k
    // iteration before the requested number of steps completed.
    static FungeContext CreateContext(
        Esolang.Funge.Parser.FungeSpace space, FungeExecutionRequest request, long? maxSteps,
        List<FungeStateWarning> warnings)
    {
        var gates = GatesFor(request);
        var warned = new HashSet<char>();
        return new FungeContext(space, new FungeProcessorOptions
        {
            CommandLineArguments = request.CommandLineArguments,
            EnvironmentVariables = request.EnvironmentVariables,
            Fingerprints = request.Fingerprints,
            EnableSystemExecution = gates.SystemExecution,
            EnableFileInput = gates.FileInput,
            EnableFileOutput = gates.FileOutput,
            // Disabled gates reflect (the Funge-98 unimplemented
            // behavior) instead of failing the run, and warn once
            // per gate: into the result's warnings field, plus the
            // host's live sink when it supplied one (CLI stderr).
            DisabledInstructionBehavior =
                FungeDisabledInstructionBehavior.Reflect,
            OnInstructionDisabled = disabled =>
            {
                if (!warned.Add(disabled.Instruction))
                    return;
                var warning = FungeGateWarnings.Create(disabled);
                warnings.Add(warning);
                request.OnWarning?.Invoke(warning);
            },
            // Snapshot before may-wait instructions so waiting_input
            // stops can issue a resumable state token.
            EnableExecutionStateCapture = true,
            MaxStackCells = request.Policy.MaxStackCells,
            MaxSpaceCells = request.Policy.MaxSpaceCells,
            MaxInstructionPointers = request.Policy.MaxInstructionPointers,
            MaxCellsPerInstruction = request.Policy.MaxCellsPerInstruction,
        })
        {
            MaxSteps = maxSteps,
        };
    }

    // Consumes one line from the input and parses it as an integer, matching the
    // console interpreter's ReadLine + int.TryParse behavior. Returns false at
    // end of input or when the line does not parse; the instruction reflects then.
    static bool TryReadInputInt(string input, ref int inputIndex, out int value)
    {
        value = 0;
        var line = TryReadInputLine(input, ref inputIndex);
        return line is not null
            && int.TryParse(line, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    static string? TryReadInputLine(string input, ref int inputIndex)
    {
        if (inputIndex >= input.Length)
            return null;
        var lineEnd = input.IndexOf('\n', inputIndex);
        var line = lineEnd < 0
            ? input[inputIndex..]
            : input[inputIndex..lineEnd];
        inputIndex = lineEnd < 0 ? input.Length : lineEnd + 1;
        return line.TrimEnd('\r');
    }

    // Appends text if it fits within the UTF-8 byte limit (null =
    // unlimited, CLI default). Returns false when text did not fit
    // entirely (output limit reached); nothing is appended then.
    static bool TryAppend(StringBuilder output, string text, int? maxOutputBytes, ref int outputBytes)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            var runeBytes = rune.Utf8SequenceLength;
            if (maxOutputBytes is { } max && runeBytes > max - outputBytes)
                return false;
            output.Append(rune.ToString());
            outputBytes += runeBytes;
        }
        return true;
    }
}
