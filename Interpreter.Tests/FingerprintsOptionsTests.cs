using System.Collections;

namespace Esolang.Funge.Interpreter.Tests;

public class FingerprintsOptionsTests
{
    static int Run(string[] args)
    {
        var entryPoint = typeof(Program).Assembly.EntryPoint;
        Assert.NotNull(entryPoint);
        object?[] parameters = [args];
        var result = entryPoint.Invoke(null, parameters) as int?;
        Assert.NotNull(result);
        return result.Value;
    }

    [Test]
    public async Task Run_AllFingerprintOptions_ReturnsZero()
    {
        // Enabling every fingerprint instantiates each option's factory;
        // the disposable ones (FILE, SOCK) are disposed after the run.
        string[] fingerprintOptions =
        [
            "--fingerprint-null", "--fingerprint-arry", "--fingerprint-base",
            "--fingerprint-bool", "--fingerprint-date", "--fingerprint-file",
            "--fingerprint-fixp", "--fingerprint-indv", "--fingerprint-rand",
            "--fingerprint-modu", "--fingerprint-roma", "--fingerprint-strn",
            "--fingerprint-time", "--fingerprint-cpli", "--fingerprint-dirf",
            "--fingerprint-evar", "--fingerprint-fpdp", "--fingerprint-fprt",
            "--fingerprint-fpsp", "--fingerprint-hrti", "--fingerprint-ical",
            "--fingerprint-jstr", "--fingerprint-orth", "--fingerprint-mode",
            "--fingerprint-refc", "--fingerprint-sets", "--fingerprint-term",
            "--fingerprint-3dsp", "--fingerprint-toys", "--fingerprint-fing",
            "--fingerprint-frth", "--fingerprint-imth", "--fingerprint-long",
            "--fingerprint-sock", "--fingerprint-stck", "--fingerprint-subr",
            "--fingerprint-turt",
        ];
        var exitCode = Run(["--source", "@", .. fingerprintOptions]);
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task NonGenericEnumerators_YieldOptions()
    {
        var options = new FingerprintsOptions();
        await Assert.That(options.Options.Count()).IsEqualTo(37);

        var enumerator = ((IEnumerable)options).GetEnumerator();
        await Assert.That(enumerator.MoveNext()).IsTrue();

        var pairEnumerator = ((IEnumerable)enumerator.Current!).GetEnumerator();
        await Assert.That(pairEnumerator.MoveNext()).IsTrue();
    }
}
