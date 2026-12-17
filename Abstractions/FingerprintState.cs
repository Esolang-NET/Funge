namespace Esolang.Funge;

/// <summary>
/// One entry of captured fingerprint-internal state: a key (typically an
/// instruction pointer ID, or a fingerprint-defined negative key for
/// instance-wide data) and a flat list of integer values whose shape is
/// defined by the fingerprint that produced the entry.
/// </summary>
public sealed class FingerprintStateEntry
{
    /// <summary>
    /// Initializes a state entry. The values are copied defensively.
    /// </summary>
    /// <param name="key">Entry key, typically an instruction pointer ID.</param>
    /// <param name="values">Flat integer values; the shape is fingerprint-defined.</param>
    public FingerprintStateEntry(long key, IEnumerable<long> values)
    {
        Key = key;
        // Array copy (empty shares the singleton): entries are
        // produced in bulk when a token is decoded.
        Values = values is null
            ? throw new ArgumentNullException(nameof(values))
            : values is long[] { Length: 0 } ? Array.Empty<long>() : [.. values];
    }

    /// <summary>Gets the entry key, typically an instruction pointer ID.</summary>
    public long Key { get; }

    /// <summary>Gets the flat integer values; the shape is fingerprint-defined.</summary>
    public IReadOnlyList<long> Values { get; }
}

/// <summary>
/// Optional capability for fingerprints that hold mutable internal state:
/// capture that state as plain integer entries and restore it into a
/// fresh instance, so a host can serialize a suspended execution (for
/// example into a state token) and resume it later, possibly in another
/// process.
/// </summary>
/// <remarks>
/// A fingerprint that does not implement this interface is assumed to be
/// stateless. A fingerprint whose state cannot be represented as values
/// (for example open file handles or sockets) returns
/// <see langword="false"/> from <see cref="TryCaptureState"/> while it
/// holds such resources, so the host can decline to serialize the
/// execution instead of silently losing the state.
/// </remarks>
public interface IFingerprintStateCapture
{
    /// <summary>
    /// Captures the fingerprint's internal state as integer entries.
    /// </summary>
    /// <param name="entries">
    /// The captured entries when this method returns
    /// <see langword="true"/>; empty when it returns
    /// <see langword="false"/>.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when the state was captured;
    /// <see langword="false"/> when the fingerprint currently holds
    /// state that cannot be represented as values (such as open file
    /// handles or sockets) and the execution must not be serialized.
    /// </returns>
    bool TryCaptureState(out IReadOnlyList<FingerprintStateEntry> entries);

    /// <summary>
    /// Replaces the fingerprint's internal state with previously
    /// captured entries. Entries may come from an untrusted source (a
    /// client-supplied state token), so implementations validate the
    /// shape and ranges before applying anything.
    /// </summary>
    /// <param name="entries">Entries produced by <see cref="TryCaptureState"/>.</param>
    /// <exception cref="ArgumentException">
    /// The entries do not have the shape this fingerprint produces.
    /// </exception>
    void RestoreState(IReadOnlyList<FingerprintStateEntry> entries);
}
