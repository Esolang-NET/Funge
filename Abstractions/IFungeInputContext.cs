namespace Esolang.Funge;

/// <summary>
/// Provides access to standard input for fingerprint instructions that need to read text.
/// </summary>
public interface IFungeInputContext
{
    /// <summary>Reads one character from the program's standard input.</summary>
    Task<char> ReadCharAsync();

    /// <summary>
    /// Reads an integer from the program's standard input.
    /// </summary>
    /// <returns>
    /// A task whose result is the integer supplied by the host;
    /// <c>0</c> when the host supplies none (for example at end of input
    /// or for an unparsable line).
    /// </returns>
    Task<int> ReadIntAsync();

    /// <summary>Reads one line from the program's standard input, or <c>null</c> on EOF.</summary>
    Task<string?> ReadLineAsync();
}
