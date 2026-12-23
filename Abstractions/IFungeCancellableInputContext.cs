namespace Esolang.Funge;

/// <summary>
/// Optional capability for input contexts whose waits observe a
/// <see cref="CancellationToken"/>: cancelling the token ends the
/// wait instead of leaving the handler parked until the host answers
/// the input event. Handlers should call the token-taking overloads
/// through <see cref="FungeIoContextExtensions"/>, which fall back to
/// racing the token-less wait for contexts that do not implement
/// this interface, so third-party contexts keep working unchanged.
/// </summary>
public interface IFungeCancellableInputContext : IFungeInputContext
{
    /// <summary>
    /// Reads one character from the program's standard input,
    /// abandoning the wait when <paramref name="cancellationToken"/>
    /// is cancelled.
    /// </summary>
    /// <param name="cancellationToken">The execution's token.</param>
    Task<char> ReadCharAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Reads an integer from the program's standard input,
    /// abandoning the wait when <paramref name="cancellationToken"/>
    /// is cancelled.
    /// </summary>
    /// <param name="cancellationToken">The execution's token.</param>
    /// <returns>
    /// A task whose result is the integer supplied by the host;
    /// <c>0</c> when the host supplies none (for example at end of input
    /// or for an unparsable line).
    /// </returns>
    Task<int> ReadIntAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Reads one line from the program's standard input, or
    /// <see langword="null"/> on EOF, abandoning the wait when
    /// <paramref name="cancellationToken"/> is cancelled.
    /// </summary>
    /// <param name="cancellationToken">The execution's token.</param>
    Task<string?> ReadLineAsync(CancellationToken cancellationToken);
}
