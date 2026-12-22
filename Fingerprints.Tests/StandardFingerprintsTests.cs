namespace Esolang.Funge.Fingerprints;

public class StandardFingerprintsTests
{
    [Test]
    public async Task CreateAll_ContainsAll37UniqueHandprints()
    {
        using var all = StandardFingerprints.CreateAll();
        await Assert.That(all.Count).IsEqualTo(37);

        var handprints = all.Select(static f => f.Handprint).Distinct().ToList();
        await Assert.That(handprints.Count).IsEqualTo(37);
    }

    [Test]
    public async Task CreateSandboxSafe_ExcludesIoFingerprints()
    {
        using var safe = StandardFingerprints.CreateSandboxSafe();
        await Assert.That(safe.Count).IsEqualTo(32);

        var handprints = safe.Select(static f => f.Handprint).ToHashSet();
        await Assert.That(handprints.Contains(FingerprintHandprint.Compute("FILE"))).IsFalse();
        await Assert.That(handprints.Contains(FingerprintHandprint.Compute("DIRF"))).IsFalse();
        await Assert.That(handprints.Contains(FingerprintHandprint.Compute("EVAR"))).IsFalse();
        await Assert.That(handprints.Contains(FingerprintHandprint.Compute("SOCK"))).IsFalse();
        await Assert.That(handprints.Contains(FingerprintHandprint.Compute("TURT"))).IsFalse();
        await Assert.That(handprints.Contains(FingerprintHandprint.Compute("SUBR"))).IsTrue();
        await Assert.That(handprints.Contains(FingerprintHandprint.Compute("FING"))).IsTrue();
        await Assert.That(handprints.Contains(FingerprintHandprint.Compute("MODE"))).IsTrue();
    }

    [Test]
    public async Task Indexer_AndNonGenericEnumerator_ExposeItems()
    {
        using var all = StandardFingerprints.CreateAll();
        await Assert.That(all[0].Handprint).IsEqualTo(FingerprintHandprint.Compute("NULL"));

        var count = 0;
        foreach (var item in (System.Collections.IEnumerable)all)
        {
            await Assert.That(item is IFingerprint).IsTrue();
            count++;
        }
        await Assert.That(count).IsEqualTo(all.Count);
    }

    [Test]
    public async Task EveryBuiltIn_DeclaresFingerprintExportForAutoload()
    {
        // Compile-time autoload discovery is declaration-based: each
        // built-in fingerprint's assembly must carry a
        // FingerprintExport for its type (generated from the NAME
        // constant, hand-written for FING and NULL), with
        // RequiresHostAccess exactly on the five sandbox-unsafe
        // fingerprints, so an autoload consumer referencing every
        // package discovers the same 37 / 32 sets as CreateAll /
        // CreateSandboxSafe.
        string[] hostAccess = ["DIRF", "EVAR", "FILE", "SOCK", "TURT"];
        using var all = StandardFingerprints.CreateAll();
        foreach (var fingerprint in all)
        {
            var type = fingerprint.GetType();
            var name = (string)type.GetField("NAME")!.GetValue(null)!;
            var exports = type.Assembly
                .GetCustomAttributes(typeof(FingerprintExportAttribute), false)
                .Cast<FingerprintExportAttribute>()
                .Where(export => export.FingerprintType == type)
                .ToList();
            await Assert.That(exports.Count).IsEqualTo(1);
            await Assert.That(exports[0].Name).IsEqualTo(name);
            await Assert.That(exports[0].RequiresHostAccess)
                .IsEqualTo(hostAccess.Contains(name));
            await Assert.That(FingerprintHandprint.Compute(exports[0].Name))
                .IsEqualTo(fingerprint.Handprint);
        }
    }

    [Test]
    public async Task Dispose_Twice_IsNoOpSecondTime()
    {
        var all = StandardFingerprints.CreateSandboxSafe();
        all.Dispose();
        all.Dispose();
        await Assert.That(all.Count).IsEqualTo(32);
    }

}
