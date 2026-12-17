namespace Esolang.Funge;

/// <summary>
/// Provides access to standard output for fingerprint instructions that need to write text.
/// </summary>
public interface IFungeOutputContext
{
    /// <summary>Writes text to the program's standard output.</summary>
    /// <param name="value">The text to write.</param>
    /// <returns>A task that represents the asynchronous write operation.</returns>
    Task WriteStringAsync(string value);

    /// <summary>
    /// Writes text followed by a line terminator to the program's standard output.
    /// </summary>
    /// <param name="value">The text to write before the line terminator.</param>
    /// <returns>A task that represents the asynchronous write operation.</returns>
    Task WriteLineAsync(string value);

    /// <summary>
    /// Writes a single character to the program's standard output.
    /// </summary>
    /// <param name="value">The character to write.</param>
    /// <returns>A task that represents the asynchronous write operation.</returns>
    Task WriteCharAsync(char value);

    /// <summary>
    /// Writes an integer to the program's standard output.
    /// </summary>
    /// <param name="value">The integer to write.</param>
    /// <returns>A task that represents the asynchronous write operation.</returns>
    Task WriteIntAsync(int value);
}
