using Esolang.Funge.Fingerprints.Arry;
using Esolang.Funge.Fingerprints.Base;
using Esolang.Funge.Fingerprints.Bool;
using Esolang.Funge.Fingerprints.Cpli;
using Esolang.Funge.Fingerprints.Date;
using Esolang.Funge.Fingerprints.Dirf;
using Esolang.Funge.Fingerprints.Evar;
using Esolang.Funge.Fingerprints.File;
using Esolang.Funge.Fingerprints.Fing;
using Esolang.Funge.Fingerprints.Fixp;
using Esolang.Funge.Fingerprints.Fpdp;
using Esolang.Funge.Fingerprints.Fprt;
using Esolang.Funge.Fingerprints.Fpsp;
using Esolang.Funge.Fingerprints.Frth;
using Esolang.Funge.Fingerprints.Hrti;
using Esolang.Funge.Fingerprints.Ical;
using Esolang.Funge.Fingerprints.Imth;
using Esolang.Funge.Fingerprints.Indv;
using Esolang.Funge.Fingerprints.Jstr;
using Esolang.Funge.Fingerprints.Long;
using Esolang.Funge.Fingerprints.Mode;
using Esolang.Funge.Fingerprints.Modu;
using Esolang.Funge.Fingerprints.Orth;
using Esolang.Funge.Fingerprints.Rand;
using Esolang.Funge.Fingerprints.Refc;
using Esolang.Funge.Fingerprints.Roma;
using Esolang.Funge.Fingerprints.Sets;
using Esolang.Funge.Fingerprints.Sock;
using Esolang.Funge.Fingerprints.Stck;
using Esolang.Funge.Fingerprints.Strn;
using Esolang.Funge.Fingerprints.Subr;
using Esolang.Funge.Fingerprints.Term;
using Esolang.Funge.Fingerprints.ThreeDsp;
using Esolang.Funge.Fingerprints.Time;
using Esolang.Funge.Fingerprints.Toys;
using Esolang.Funge.Fingerprints.Turt;

namespace Esolang.Funge.Interpreter.Step;

// Creates built-in fingerprint instances by handprint name, shared by
// the CLI (token resume restores the token's fingerprint set) and
// MCP (which first validates names against its sandbox-safe
// allowlist). Names match the dotnet-funge --fingerprint-<name>
// switches.
static class FingerprintFactory
{
    // Every built-in fingerprint name, in the order the CLI switches
    // and MCP allowlist present them (sandbox-safe set first in MCP).
    internal static readonly string[] AllNames =
    [
        "NULL", "3DSP", "ARRY", "BASE", "BOOL", "CPLI", "DATE", "DIRF",
        "EVAR", "FILE", "FING", "FIXP", "FPDP", "FPRT", "FPSP", "FRTH",
        "HRTI", "ICAL", "IMTH", "INDV", "JSTR", "LONG", "MODE", "MODU",
        "ORTH", "RAND", "REFC", "ROMA", "SETS", "SOCK", "STCK", "STRN",
        "SUBR", "TERM", "TIME", "TOYS", "TURT",
    ];

    // Fingerprints performing filesystem, environment, or network
    // I/O. They can be enabled through the CLI switches, but not
    // through MCP, and a state JSON document naming one (in fp, or
    // by handprint in semantics/fingerprint state) is refused when
    // turned back into a token.
    internal static readonly string[] BlockedNames =
        ["DIRF", "EVAR", "FILE", "SOCK", "TURT"];

    // The sandbox-safe set: every built-in fingerprint except the
    // blocked five. This is the MCP allowlist and the set a state
    // JSON document may name when turned back into a token.
    internal static readonly string[] SandboxSafeNames =
        [.. AllNames.Where(static name => !BlockedNames.Contains(name))];

    // Returns null for unknown names; the caller reports them. Every
    // built-in fingerprint is creatable here: hosts that restrict the
    // set (MCP) validate names against their allowlist before calling.
    internal static IFingerprint? Create(string name) => name switch
    {
        "NULL" => NullFingerprint.Instance,
        "3DSP" => new ThreeDeeSpaceFingerprint(),
        "ARRY" => new ArrayFingerprint(),
        "BASE" => new BaseFingerprint(),
        "BOOL" => new BoolFingerprint(),
        "CPLI" => new ComplexIntegerFingerprint(),
        "DATE" => new DateFingerprint(),
        "DIRF" => new DirectoryFingerprint(),
        "EVAR" => new EnvironmentVariablesFingerprint(),
        "FILE" => new FileFingerprint(),
        "FING" => new FingerprintSemanticsFingerprint(),
        "FIXP" => new FixedPointFingerprint(),
        "FPDP" => new DoublePrecisionFloatFingerprint(),
        "FPRT" => new FormattedPrintFingerprint(),
        "FPSP" => new SinglePrecisionFloatFingerprint(),
        "FRTH" => new ForthFingerprint(),
        "HRTI" => new HighResTimerFingerprint(),
        "ICAL" => new IntercalFingerprint(),
        "IMTH" => new IntegerMathFingerprint(),
        "INDV" => new IndirectVectorFingerprint(),
        "JSTR" => new JstrFingerprint(),
        "LONG" => new LongIntegerFingerprint(),
        "MODE" => new ModeFingerprint(),
        "MODU" => new ModuloFingerprint(),
        "ORTH" => new OrthogonalFingerprint(),
        "RAND" => new RandomFingerprint(),
        "REFC" => new ReferencedCellsFingerprint(),
        "ROMA" => new RomanFingerprint(),
        "SETS" => new SetOperationsFingerprint(),
        "SOCK" => new SocketFingerprint(),
        "STCK" => new StackManipulationFingerprint(),
        "STRN" => new StringFingerprint(),
        "SUBR" => new SubroutineFingerprint(),
        "TERM" => new TerminalFingerprint(),
        "TIME" => new TimeFingerprint(),
        "TOYS" => new ToysFingerprint(),
        "TURT" => new TurtleFingerprint(),
        _ => null,
    };
    // Disposal is part of the fingerprint lifecycle contract (FILE
    // and SOCK hold handles); a fingerprint may implement either
    // disposal shape. Internal so tests can cover both with fakes.
    internal static async Task DisposeAsync(IEnumerable<IFingerprint> fingerprints)
    {
        foreach (var fingerprint in fingerprints)
        {
            if (fingerprint is IAsyncDisposable asyncDisposable)
                await asyncDisposable.DisposeAsync().ConfigureAwait(false);
            else if (fingerprint is IDisposable disposable)
                disposable.Dispose();
        }
    }
}
