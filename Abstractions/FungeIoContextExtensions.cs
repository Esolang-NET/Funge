namespace Esolang.Funge;

/// <summary>
/// Token-taking I/O for fingerprint handlers. Each method dispatches
/// to the context's <see cref="IFungeCancellableInputContext"/> /
/// <see cref="IFungeCancellableOutputContext"/> implementation when
/// it has one (both bundled runtimes do); otherwise it races the
/// token-less wait against the token, so a handler waiting on a
/// third-party context still stops on cancellation even though the
/// underlying wait is abandoned rather than cancelled. A token that
/// is already cancelled returns a cancelled task before any event
/// is emitted.
/// </summary>
public static class FungeIoContextExtensions
{
    /// <summary>Reads one character, abandoning the wait on cancellation.</summary>
    /// <param name="context">The input context.</param>
    /// <param name="cancellationToken">The execution's token.</param>
    public static Task<char> ReadCharAsync(
        this IFungeInputContext context, CancellationToken cancellationToken)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<char>(cancellationToken);
        return context is IFungeCancellableInputContext cancellable
            ? cancellable.ReadCharAsync(cancellationToken)
            : WithCancellation(context.ReadCharAsync(), cancellationToken);
    }

    /// <summary>Reads an integer, abandoning the wait on cancellation.</summary>
    /// <param name="context">The input context.</param>
    /// <param name="cancellationToken">The execution's token.</param>
    public static Task<int> ReadIntAsync(
        this IFungeInputContext context, CancellationToken cancellationToken)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<int>(cancellationToken);
        return context is IFungeCancellableInputContext cancellable
            ? cancellable.ReadIntAsync(cancellationToken)
            : WithCancellation(context.ReadIntAsync(), cancellationToken);
    }

    /// <summary>Reads one line, abandoning the wait on cancellation.</summary>
    /// <param name="context">The input context.</param>
    /// <param name="cancellationToken">The execution's token.</param>
    public static Task<string?> ReadLineAsync(
        this IFungeInputContext context, CancellationToken cancellationToken)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<string?>(cancellationToken);
        return context is IFungeCancellableInputContext cancellable
            ? cancellable.ReadLineAsync(cancellationToken)
            : WithCancellation(context.ReadLineAsync(), cancellationToken);
    }

    /// <summary>Writes text, abandoning the wait on cancellation.</summary>
    /// <param name="context">The output context.</param>
    /// <param name="value">The text to write.</param>
    /// <param name="cancellationToken">The execution's token.</param>
    public static Task WriteStringAsync(
        this IFungeOutputContext context, string value,
        CancellationToken cancellationToken)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled(cancellationToken);
        return context is IFungeCancellableOutputContext cancellable
            ? cancellable.WriteStringAsync(value, cancellationToken)
            : WithCancellation(context.WriteStringAsync(value), cancellationToken);
    }

    /// <summary>
    /// Writes text followed by a line terminator, abandoning the wait
    /// on cancellation.
    /// </summary>
    /// <param name="context">The output context.</param>
    /// <param name="value">The text to write before the line terminator.</param>
    /// <param name="cancellationToken">The execution's token.</param>
    public static Task WriteLineAsync(
        this IFungeOutputContext context, string value,
        CancellationToken cancellationToken)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled(cancellationToken);
        return context is IFungeCancellableOutputContext cancellable
            ? cancellable.WriteLineAsync(value, cancellationToken)
            : WithCancellation(context.WriteLineAsync(value), cancellationToken);
    }

    /// <summary>Writes a single character, abandoning the wait on cancellation.</summary>
    /// <param name="context">The output context.</param>
    /// <param name="value">The character to write.</param>
    /// <param name="cancellationToken">The execution's token.</param>
    public static Task WriteCharAsync(
        this IFungeOutputContext context, char value,
        CancellationToken cancellationToken)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled(cancellationToken);
        return context is IFungeCancellableOutputContext cancellable
            ? cancellable.WriteCharAsync(value, cancellationToken)
            : WithCancellation(context.WriteCharAsync(value), cancellationToken);
    }

    /// <summary>Writes an integer, abandoning the wait on cancellation.</summary>
    /// <param name="context">The output context.</param>
    /// <param name="value">The integer to write.</param>
    /// <param name="cancellationToken">The execution's token.</param>
    public static Task WriteIntAsync(
        this IFungeOutputContext context, int value,
        CancellationToken cancellationToken)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled(cancellationToken);
        return context is IFungeCancellableOutputContext cancellable
            ? cancellable.WriteIntAsync(value, cancellationToken)
            : WithCancellation(context.WriteIntAsync(value), cancellationToken);
    }

    static async Task<T> WithCancellation<T>(
        Task<T> task, CancellationToken cancellationToken)
    {
        await Race(task, cancellationToken).ConfigureAwait(false);
        return task.Result;
    }

    static Task WithCancellation(
        Task task, CancellationToken cancellationToken) =>
        Race(task, cancellationToken);

    static async Task Race(Task task, CancellationToken cancellationToken)
    {
        if (!cancellationToken.CanBeCanceled || task.IsCompleted)
        {
            await task.ConfigureAwait(false);
            return;
        }
        // Observe a fault of the abandoned wait so it cannot surface
        // as an unobserved task exception after cancellation wins.
        _ = task.ContinueWith(
            static t => _ = t.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted
                | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        var cancelled = new TaskCompletionSource<object?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = cancellationToken.Register(
            () => cancelled.TrySetCanceled(cancellationToken));
        await (await Task.WhenAny(task, cancelled.Task).ConfigureAwait(false))
            .ConfigureAwait(false);
    }
}
