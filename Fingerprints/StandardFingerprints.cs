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
using System.Collections;

namespace Esolang.Funge.Fingerprints;

/// <summary>
/// A disposable collection of <see cref="IFingerprint"/> instances that disposes
/// any member implementing <see cref="IDisposable"/> (such as <c>FILE</c> or <c>SOCK</c>).
/// </summary>
public sealed class FingerprintCollection : IReadOnlyList<IFingerprint>, IDisposable
{
    readonly IFingerprint[] _items;
    bool _disposed;

    /// <summary>
    /// Initializes a new instance of <see cref="FingerprintCollection"/> with the given fingerprints.
    /// </summary>
    /// <param name="items">The fingerprint instances to manage.</param>
    public FingerprintCollection(IEnumerable<IFingerprint> items)
        => _items = [.. items];

    /// <inheritdoc/>
    public int Count => _items.Length;

    /// <inheritdoc/>
    public IFingerprint this[int index] => _items[index];

    /// <inheritdoc/>
    public IEnumerator<IFingerprint> GetEnumerator()
        => ((IEnumerable<IFingerprint>)_items).GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        foreach (var item in _items)
        {
            if (item is IDisposable disposable)
                disposable.Dispose();
        }
    }
}

/// <summary>
/// Factory methods for instantiating the built-in Funge-98 fingerprints bundled by <c>Esolang.Funge.Fingerprints</c>.
/// </summary>
public static class StandardFingerprints
{
    /// <summary>
    /// Creates instances of all built-in Funge-98 fingerprints shipped with <c>Esolang.Funge.Fingerprints</c>,
    /// including I/O-capable fingerprints (<c>DIRF</c>, <c>EVAR</c>, <c>FILE</c>, <c>SOCK</c>, <c>TURT</c>).
    /// Dispose the returned collection after execution to release file and socket handles.
    /// </summary>
    public static FingerprintCollection CreateAll() => new(
    [
        NullFingerprint.Instance,
        new ThreeDeeSpaceFingerprint(),
        new ArrayFingerprint(),
        new BaseFingerprint(),
        new BoolFingerprint(),
        new ComplexIntegerFingerprint(),
        new DateFingerprint(),
        new DirectoryFingerprint(),
        new EnvironmentVariablesFingerprint(),
        new FileFingerprint(),
        new FingerprintSemanticsFingerprint(),
        new FixedPointFingerprint(),
        new DoublePrecisionFloatFingerprint(),
        new FormattedPrintFingerprint(),
        new SinglePrecisionFloatFingerprint(),
        new ForthFingerprint(),
        new HighResTimerFingerprint(),
        new IntercalFingerprint(),
        new IntegerMathFingerprint(),
        new IndirectVectorFingerprint(),
        new JstrFingerprint(),
        new LongIntegerFingerprint(),
        new ModeFingerprint(),
        new ModuloFingerprint(),
        new OrthogonalFingerprint(),
        new RandomFingerprint(),
        new ReferencedCellsFingerprint(),
        new RomanFingerprint(),
        new SetOperationsFingerprint(),
        new SocketFingerprint(),
        new StackManipulationFingerprint(),
        new StringFingerprint(),
        new SubroutineFingerprint(),
        new TerminalFingerprint(),
        new TimeFingerprint(),
        new ToysFingerprint(),
        new TurtleFingerprint(),
    ]);

    /// <summary>
    /// Creates instances of all built-in Funge-98 fingerprints that do not perform filesystem,
    /// environment, or network I/O (excludes <c>DIRF</c>, <c>EVAR</c>, <c>FILE</c>, <c>SOCK</c>, and <c>TURT</c>).
    /// </summary>
    public static FingerprintCollection CreateSandboxSafe() => new(
    [
        NullFingerprint.Instance,
        new ThreeDeeSpaceFingerprint(),
        new ArrayFingerprint(),
        new BaseFingerprint(),
        new BoolFingerprint(),
        new ComplexIntegerFingerprint(),
        new DateFingerprint(),
        new FingerprintSemanticsFingerprint(),
        new FixedPointFingerprint(),
        new DoublePrecisionFloatFingerprint(),
        new FormattedPrintFingerprint(),
        new SinglePrecisionFloatFingerprint(),
        new ForthFingerprint(),
        new HighResTimerFingerprint(),
        new IntercalFingerprint(),
        new IntegerMathFingerprint(),
        new IndirectVectorFingerprint(),
        new JstrFingerprint(),
        new LongIntegerFingerprint(),
        new ModeFingerprint(),
        new ModuloFingerprint(),
        new OrthogonalFingerprint(),
        new RandomFingerprint(),
        new ReferencedCellsFingerprint(),
        new RomanFingerprint(),
        new SetOperationsFingerprint(),
        new StackManipulationFingerprint(),
        new StringFingerprint(),
        new SubroutineFingerprint(),
        new TerminalFingerprint(),
        new TimeFingerprint(),
        new ToysFingerprint(),
    ]);
}
