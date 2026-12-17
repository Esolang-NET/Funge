using System.CommandLine;
using System.Diagnostics.CodeAnalysis;

namespace Esolang.Funge.Interpreter;

/// <summary>
/// 
/// </summary>
interface IOptionAndMakeFingerprintPair : IEnumerable<Option>
{
    // Command-line option name, for example "--fingerprint-hrti";
    // the handprint name is the uppercased suffix ("HRTI").
    string OptionName { get; }

    bool TryGetValue(ParseResult parseResult, [NotNullWhen(true)] out IFingerprint? fingerprint);
}
