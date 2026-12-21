using Esolang.Funge.Interpreter.Step;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Esolang.Funge.Interpreter.Tests;

/// <summary>
/// The <c>fingerprints</c> subcommand: catalog listing, per-fingerprint
/// explanations, JSON shape, unknown names, and the guard that the
/// --fingerprint-* help letter lists match the live instructions.
/// </summary>
public class FingerprintsCommandTests
{
    static (int ExitCode, string Stdout, string Stderr) Run(string? name, bool json)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exitCode = FungeInterpreterExtensions.ExecuteFingerprints(
            name, json, stdout, stderr);
        return (exitCode, stdout.ToString(), stderr.ToString());
    }

    [Test]
    public async Task List_ShowsAll37WithSummariesAndLetters()
    {
        var (exitCode, stdout, stderr) = Run(null, json: false);
        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stderr).IsEmpty();
        await Assert.That(stdout).Contains("BOOL (0x424F4F4C): Boolean logic functions.");
        await Assert.That(stdout).Contains("instructions: A N O X");
        // The CLI can enable the host-touching five too.
        await Assert.That(stdout).Contains("FILE (0x46494C45)");
        await Assert.That(stdout).Contains("TURT (0x54555254)");
        await Assert.That(Regex.Matches(stdout, @"(?m)^[A-Z0-9]{4} \(0x").Count)
            .IsEqualTo(37);
    }

    [Test]
    public async Task Name_ExplainsEveryInstruction()
    {
        var (exitCode, stdout, _) = Run("bool", json: false);
        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout).Contains("BOOL (0x424F4F4C)");
        await Assert.That(stdout).Contains(
            "A  Logical AND. Pops b, pops a. If both a and b are non-zero, pushes 1, else 0. (operands: Cell, Cell)");
        await Assert.That(stdout.Contains("FILE")).IsFalse();
    }

    [Test]
    public async Task Name_WithEffects_ShowsOperandsAndEffects()
    {
        var (exitCode, stdout, _) = Run("ARRY", json: false);
        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout).Contains("effects: SpaceWrite, MayReflect");
    }

    [Test]
    public async Task UnknownName_IsErrorWithAllowedList()
    {
        var (exitCode, stdout, stderr) = Run("NOPE", json: false);
        await Assert.That(exitCode).IsEqualTo(1);
        await Assert.That(stdout).IsEmpty();
        await Assert.That(stderr).Contains("unknown fingerprint 'NOPE'. Allowed:");
        await Assert.That(stderr).Contains("BOOL");
    }

    [Test]
    public async Task Json_ReturnsFullCatalogShape()
    {
        var (exitCode, stdout, _) = Run(null, json: true);
        await Assert.That(exitCode).IsEqualTo(0);
        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("status").GetString()).IsEqualTo("completed");
        var fingerprints = root.GetProperty("fingerprints");
        await Assert.That(fingerprints.GetArrayLength()).IsEqualTo(37);
        var total = 0;
        foreach (var fingerprint in fingerprints.EnumerateArray())
        {
            foreach (var instruction in fingerprint
                .GetProperty("instructions").EnumerateArray())
            {
                total++;
                await Assert.That(string.IsNullOrWhiteSpace(
                    instruction.GetProperty("description").GetString())).IsFalse();
            }
        }
        await Assert.That(total).IsEqualTo(322 + 26);
    }

    [Test]
    public async Task Json_NameNarrowsAndUnknownIsInvalidRequest()
    {
        var (exitCode, stdout, _) = Run("FING", json: true);
        await Assert.That(exitCode).IsEqualTo(0);
        using var document = JsonDocument.Parse(stdout);
        var fingerprints = document.RootElement.GetProperty("fingerprints");
        await Assert.That(fingerprints.GetArrayLength()).IsEqualTo(1);
        await Assert.That(fingerprints[0].GetProperty("name").GetString())
            .IsEqualTo("FING");
        await Assert.That(fingerprints[0].GetProperty("instructions")
            .GetArrayLength()).IsEqualTo(3);

        var (badExitCode, badStdout, _) = Run("NOPE", json: true);
        await Assert.That(badExitCode).IsEqualTo(1);
        using var badDocument = JsonDocument.Parse(badStdout);
        await Assert.That(badDocument.RootElement.GetProperty("status").GetString())
            .IsEqualTo("invalid_request");
        await Assert.That(badDocument.RootElement.GetProperty("fingerprints")
            .GetArrayLength()).IsEqualTo(0);
    }

    [Test]
    public async Task OptionHelpLetterLists_MatchLiveInstructions()
    {
        // Metadata-rot guard: the --fingerprint-* help texts list
        // instruction letters by hand (FILE/ROMA/STRN/TIME had gone
        // stale); they must match each fingerprint's live letters.
        var (_, stdout, _) = Run(null, json: true);
        using var document = JsonDocument.Parse(stdout);
        var live = document.RootElement.GetProperty("fingerprints")
            .EnumerateArray()
            .ToDictionary(
                static f => f.GetProperty("name").GetString()!,
                static f => f.GetProperty("instructions").EnumerateArray()
                    .Select(static i => i.GetProperty("letter").GetString()!)
                    .ToArray());
        foreach (var option in new FingerprintsOptions().Options)
        {
            var name = option.Name["--fingerprint-".Length..].ToUpperInvariant();
            if (name == "NULL")
                continue; // help says "all 26 instructions reflect"
            var helpLetters = Regex.Matches(option.Description!, @"(?<= )([A-Z])(?=[ .]|$)")
                .Select(static m => m.Groups[1].Value)
                .ToArray();
            await Assert.That(helpLetters).IsEquivalentTo(live[name]);
        }
    }

    sealed class UndescribedFingerprint : IFingerprint
    {
        public int Handprint => 0x1234;
        public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions
            { get; } = new Dictionary<char, FingerprintInstructionDefinition>
            {
                ['A'] = new(static ctx => { ctx.Reflect(); return default; }),
            };
    }

    [Test]
    public async Task CatalogInfo_UndescribedUnknownDescriptor_StillBuilds()
    {
        // A fingerprint registered without metadata (the conservative
        // Unknown descriptor) has no description and every effect;
        // the catalog must still present it.
        var info = FingerprintCatalog.BuildInfo(
            "FAKE", "Fake fingerprint.", new UndescribedFingerprint());
        await Assert.That(info.Handprint).IsEqualTo("0x00001234");
        await Assert.That(info.Instructions.Length).IsEqualTo(1);
        await Assert.That(info.Instructions[0].Description).IsNull();
        await Assert.That(info.Instructions[0].Operands.Length).IsEqualTo(0);
        await Assert.That(info.Instructions[0].Effects).Contains("MayReflect");
        await Assert.That(info.Instructions[0].Effects.Contains("All")).IsFalse();
        await Assert.That(info.Instructions[0].Effects.Contains("None")).IsFalse();
    }

    // The catalog (name/summary) and the factory (name/instance) are
    // maintained side by side; a fingerprint added to one but not the
    // other would silently drop out of the catalog or fail to
    // instantiate.
    [Test]
    public async Task CatalogEntries_MatchFactoryNames()
        => await Assert.That(FingerprintCatalog.Entries
            .Select(static e => e.Name).ToArray())
            .IsEquivalentTo(FingerprintFactory.AllNames);

    [Test]
    public async Task Subcommand_ViaEntryPoint_ReturnsZeroAndOne()
    {
        // Through the real command-line parse, covering the
        // subcommand's action wiring (output goes to the console).
        static int RunEntryPoint(string[] args)
        {
            var entryPoint = typeof(Program).Assembly.EntryPoint;
            Assert.NotNull(entryPoint);
            object?[] parameters = [args];
            var result = entryPoint.Invoke(null, parameters) as int?;
            Assert.NotNull(result);
            return result.Value;
        }
        await Assert.That(RunEntryPoint(["fingerprints", "BOOL"])).IsEqualTo(0);
        await Assert.That(RunEntryPoint(["fingerprints", "NOPE"])).IsEqualTo(1);
    }
}
