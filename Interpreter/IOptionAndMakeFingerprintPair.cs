using System.CommandLine;
using System.Diagnostics.CodeAnalysis;

namespace Esolang.Funge.Interpreter;

/// <summary>
/// A command-line option that enables one fingerprint, paired with the
/// factory that creates the fingerprint instance when the option is set.
/// </summary>
interface IOptionAndMakeFingerprintPair : IEnumerable<Option>
{
    // Command-line option name, for example "--fingerprint-hrti";
    // the handprint name is the uppercased suffix ("HRTI").
    string OptionName { get; }

    bool TryGetValue(ParseResult parseResult, [NotNullWhen(true)] out IFingerprint? fingerprint);
}
