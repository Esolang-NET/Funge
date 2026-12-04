namespace Esolang.Funge.Fingerprints;

public class StandardFingerprintsTests
{
    [Test]
    public async Task CreateAll_ContainsAll36UniqueHandprints()
    {
        using var all = StandardFingerprints.CreateAll();
        await Assert.That(all.Count).IsEqualTo(36);

        var handprints = all.Select(static f => f.Handprint).Distinct().ToList();
        await Assert.That(handprints.Count).IsEqualTo(36);
    }

    [Test]
    public async Task CreateSandboxSafe_ExcludesIoFingerprints()
    {
        using var safe = StandardFingerprints.CreateSandboxSafe();
        await Assert.That(safe.Count).IsEqualTo(31);

        var handprints = safe.Select(static f => f.Handprint).ToHashSet();
        await Assert.That(handprints.Contains(FingerprintHandprint.Compute("FILE"))).IsFalse();
        await Assert.That(handprints.Contains(FingerprintHandprint.Compute("DIRF"))).IsFalse();
        await Assert.That(handprints.Contains(FingerprintHandprint.Compute("EVAR"))).IsFalse();
        await Assert.That(handprints.Contains(FingerprintHandprint.Compute("SOCK"))).IsFalse();
        await Assert.That(handprints.Contains(FingerprintHandprint.Compute("TURT"))).IsFalse();
        await Assert.That(handprints.Contains(FingerprintHandprint.Compute("SUBR"))).IsTrue();
        await Assert.That(handprints.Contains(FingerprintHandprint.Compute("FING"))).IsTrue();
    }
}
