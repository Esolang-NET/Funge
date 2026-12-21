namespace Esolang.Funge.Fingerprints.Dirf;

/// <summary>
/// Provides the standard Funge-98 <c>DIRF</c> fingerprint (handprint <c>0x44495246</c>).
/// </summary>
public sealed partial class DirectoryFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"DIRF"</c>.
    /// </summary>
    public const string NAME = "DIRF";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    [FingerprintInstruction('C', Effects = FingerprintEffects.FileSystem | FingerprintEffects.Environment | FingerprintEffects.MayReflect,
        Description = "Pop path string, change current directory (Directory.SetCurrentDirectory); reflect on error")]
    static void ChangeDirectory(string path, IFungeExecutionContext ctx)
    {
        try
        {
            Directory.SetCurrentDirectory(path);
        }
        catch
        {
            ctx.Reflect();
        }
    }

    [FingerprintInstruction('M', Effects = FingerprintEffects.FileSystem | FingerprintEffects.MayReflect,
        Description = "Pop path string, create directory (Directory.CreateDirectory); reflect on error")]
    static void MakeDirectory(string path, IFungeExecutionContext ctx)
    {
        try
        {
            Directory.CreateDirectory(path);
        }
        catch
        {
            ctx.Reflect();
        }
    }

    [FingerprintInstruction('R', Effects = FingerprintEffects.FileSystem | FingerprintEffects.MayReflect,
        Description = "Pop path string, remove directory (Directory.Delete); reflect on error")]
    static void RemoveDirectory(string path, IFungeExecutionContext ctx)
    {
        try
        {
            Directory.Delete(path);
        }
        catch
        {
            ctx.Reflect();
        }
    }
}
