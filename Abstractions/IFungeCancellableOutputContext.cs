namespace Esolang.Funge;

/// <summary>
/// Optional capability for output contexts whose waits observe a
/// <see cref="CancellationToken"/>: cancelling the token ends the
/// wait instead of leaving the handler parked until the host
/// consumes the output event. Handlers should call the token-taking
/// overloads through <see cref="FungeIoContextExtensions"/>, which
/// fall back to racing the token-less wait for contexts that do not
/// implement this interface, so third-party contexts keep working
/// unchanged.
/// </summary>
public interface IFungeCancellableOutputContext : IFungeOutputContext
{
    /// <summary>
    /// Writes text to the program's standard output, abandoning the
    /// wait when <paramref name="cancellationToken"/> is cancelled.
    /// </summary>
    /// <param name="value">The text to write.</param>
    /// <param name="cancellationToken">The execution's token.</param>
    /// <returns>A task that represents the asynchronous write operation.</returns>
    Task WriteStringAsync(string value, CancellationToken cancellationToken);

    /// <summary>
    /// Writes text followed by a line terminator to the program's
    /// standard output, abandoning the wait when
    /// <paramref name="cancellationToken"/> is cancelled.
    /// </summary>
    /// <param name="value">The text to write before the line terminator.</param>
    /// <param name="cancellationToken">The execution's token.</param>
    /// <returns>A task that represents the asynchronous write operation.</returns>
    Task WriteLineAsync(string value, CancellationToken cancellationToken);

    /// <summary>
    /// Writes a single character to the program's standard output,
    /// abandoning the wait when <paramref name="cancellationToken"/>
    /// is cancelled.
    /// </summary>
    /// <param name="value">The character to write.</param>
    /// <param name="cancellationToken">The execution's token.</param>
    /// <returns>A task that represents the asynchronous write operation.</returns>
    Task WriteCharAsync(char value, CancellationToken cancellationToken);

    /// <summary>
    /// Writes an integer to the program's standard output, abandoning
    /// the wait when <paramref name="cancellationToken"/> is cancelled.
    /// </summary>
    /// <param name="value">The integer to write.</param>
    /// <param name="cancellationToken">The execution's token.</param>
    /// <returns>A task that represents the asynchronous write operation.</returns>
    Task WriteIntAsync(int value, CancellationToken cancellationToken);
}
