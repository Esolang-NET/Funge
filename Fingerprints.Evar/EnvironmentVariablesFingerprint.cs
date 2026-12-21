using System.Collections;

namespace Esolang.Funge.Fingerprints.Evar;

/// <summary>
/// Provides the standard Funge-98 <c>EVAR</c> fingerprint (handprint <c>0x45564152</c>).
/// </summary>
public sealed partial class EnvironmentVariablesFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"EVAR"</c>.
    /// </summary>
    public const string NAME = "EVAR";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    [FingerprintInstruction('G', Effects = FingerprintEffects.Environment, Description = "Pop name string, push value string (empty if not found)")]
    static string GetVariable(string name)
        => Environment.GetEnvironmentVariable(name) ?? string.Empty;

    [FingerprintInstruction('N', Effects = FingerprintEffects.Environment, Description = "Push count of environment variables")]
    static int CountVariables()
        => Environment.GetEnvironmentVariables().Count;

    [FingerprintInstruction('P', Effects = FingerprintEffects.Environment | FingerprintEffects.MayReflect,
        Description = "Pop \"name=value\" string, set environment variable; reflect if no '='")]
    static void PutVariable(string nameValue, IFungeExecutionContext ctx)
    {
        var eqIndex = nameValue.IndexOf('=');
        if (eqIndex < 0)
        {
            ctx.Reflect();
            return;
        }

        var name = nameValue[..eqIndex];
        var value = nameValue[(eqIndex + 1)..];
        Environment.SetEnvironmentVariable(name, value);
    }

    [FingerprintInstruction('V', Effects = FingerprintEffects.Environment | FingerprintEffects.MayReflect,
        Description = "Pop index i, push i-th env var sorted by key as \"name=value\"; reflect if out of range")]
    static void GetVariableByIndex(int i, IFungeExecutionContext ctx)
    {
        var envVars = Environment.GetEnvironmentVariables();
        var sorted = new List<string>();
        foreach (DictionaryEntry entry in envVars)
            sorted.Add($"{entry.Key}={entry.Value}");
        sorted.Sort(StringComparer.Ordinal);

        if (i < 0 || i >= sorted.Count)
        {
            ctx.Reflect();
            return;
        }

        Push0gnirts(ctx, sorted[i]);
    }

    static void Push0gnirts(IFungeExecutionContext ctx, string value)
    {
        ctx.Push(0);
        for (var i = 0; i < value.Length; i++)
            ctx.Push(value[i]);
    }
}
