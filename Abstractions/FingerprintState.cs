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

/// <summary>
/// Optional capability for fingerprints that can represent their
/// internal state as a single fingerprint-defined string, for hosts
/// that exchange fingerprint state separately from a full execution
/// state (for example the <c>dotnet-funge</c> CLI
/// <c>--fingerprint-state</c> / <c>--dump-fingerprint-state</c>
/// options and the MCP <c>fingerprintState</c> argument/result field,
/// which carry a <c>Dictionary&lt;string, string&gt;</c> keyed by
/// handprint name). Hosts prefer this string form when a fingerprint
/// implements it; otherwise they convert the
/// <see cref="IFingerprintStateCapture"/> entry list to and from a
/// generic versioned text encoding at the host boundary, so
/// implementing this interface is only needed when a fingerprint
/// wants a more meaningful (for example named-field) string shape
/// than the generic entry encoding.
/// </summary>
/// <remarks>
/// This interface extends <see cref="IFingerprintStateCapture"/> so a
/// fingerprint with a string state form always also supports the
/// entry-list form used inside state tokens; the two forms must
/// describe the same state. The string shape is defined by the
/// fingerprint (a version prefix such as <c>v1:</c> is recommended so
/// the shape can evolve), and hosts treat it as opaque apart from
/// length limits. As with
/// <see cref="IFingerprintStateCapture.TryCaptureState"/>, a
/// fingerprint holding live resources (open file handles or sockets)
/// declines capture instead of silently losing them.
/// </remarks>
public interface IFingerprintStateText : IFingerprintStateCapture
{
    /// <summary>
    /// Captures the fingerprint's internal state as a
    /// fingerprint-defined string.
    /// </summary>
    /// <param name="text">
    /// The captured state string when this method returns
    /// <see langword="true"/>; <see langword="null"/> when it returns
    /// <see langword="false"/>. An empty state is reported as an
    /// empty string or the fingerprint's empty-state string; hosts
    /// omit fingerprints with no state from the exchanged dictionary.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when the state was captured;
    /// <see langword="false"/> when the fingerprint currently holds
    /// state that cannot be represented as a string (such as open
    /// file handles or sockets).
    /// </returns>
    bool TryCaptureStateText(out string? text);

    /// <summary>
    /// Replaces the fingerprint's internal state with a string
    /// previously produced by <see cref="TryCaptureStateText"/>. The
    /// string may come from an untrusted source (a client-supplied
    /// <c>fingerprintState</c> argument or file), so implementations
    /// validate the shape and ranges before applying anything.
    /// </summary>
    /// <param name="text">State string produced by <see cref="TryCaptureStateText"/>.</param>
    /// <exception cref="ArgumentException">
    /// The string does not have the shape this fingerprint produces.
    /// </exception>
    void RestoreStateText(string text);
}
