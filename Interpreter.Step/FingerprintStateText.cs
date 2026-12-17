using Esolang.Funge.Processor;
using System.Globalization;
using System.Text;

namespace Esolang.Funge.Interpreter.Step;

// Host-boundary conversion between fingerprint-internal state and the
// Dictionary<string, string> exchanged by the CLI
// (--fingerprint-state / --dump-fingerprint-state JSON files) and MCP
// (fingerprintState argument/result field): keys are handprint names
// (for example "HRTI"), values are fingerprint-defined strings. A
// fingerprint implementing IFingerprintStateText defines its own
// string shape; every other stateful fingerprint goes through the
// generic encoding of its IFingerprintStateCapture entry list:
//
//   v1:<key>=<value>,<value>;<key>=<value>;...
//
// with entries separated by ';', values by ',', an empty value list
// as "<key>=", and no entries as just "v1:". The token-internal form
// stays the entry list; this text form exists only at the host
// boundary. A missing key means the fingerprint has no state; a
// fingerprint that declines capture (FILE/SOCK holding open handles
// or sockets) is reported separately as unavailable, never as an
// empty or partial value.
static class FingerprintStateText
{
    internal const string GenericPrefix = "v1:";

    // Handprint name for a dictionary key: the four ASCII bytes of
    // the handprint when printable (every built-in fingerprint), or
    // a hex form for a custom fingerprint with a non-printable
    // handprint, so capture/restore still round-trips.
    internal static string HandprintName(int handprint)
    {
        Span<char> chars = stackalloc char[4];
        for (var i = 0; i < 4; i++)
        {
            var b = (handprint >> (24 - 8 * i)) & 0xFF;
            if (b is < 32 or > 126)
                return $"0X{handprint:X8}";
            chars[i] = (char)b;
        }
        return new string(chars);
    }

    internal static string EncodeEntries(IReadOnlyList<FingerprintStateEntry> entries)
    {
        var builder = new StringBuilder(GenericPrefix);
        for (var i = 0; i < entries.Count; i++)
        {
            if (i > 0)
                builder.Append(';');
            builder.Append(entries[i].Key.ToString(CultureInfo.InvariantCulture));
            builder.Append('=');
            for (var j = 0; j < entries[i].Values.Count; j++)
            {
                if (j > 0)
                    builder.Append(',');
                builder.Append(entries[i].Values[j].ToString(CultureInfo.InvariantCulture));
            }
        }
        return builder.ToString();
    }

    static long EncodedLength(IReadOnlyList<FingerprintStateEntry> entries)
    {
        long length = GenericPrefix.Length;
        foreach (var entry in entries)
        {
            length += DigitCount(entry.Key) + 2;
            foreach (var value in entry.Values)
                length += DigitCount(value) + 1;
        }
        return length;

        static int DigitCount(long value)
        {
            var count = value < 0 ? 2 : 1;
            var remaining = value < 0 ? -(value + 1) : value;
            while (remaining >= 10)
            {
                remaining /= 10;
                count++;
            }
            return count;
        }
    }

    static string NormalizeKey(string? key)
        => key?.Trim().ToUpperInvariant() ?? string.Empty;

    static string Truncate(ReadOnlySpan<char> text)
        => text.Length <= 64 ? text.ToString() : string.Concat(text[..64], "...");

    // Strict parse of the generic encoding. Caps bound the entry and
    // value counts before allocation-heavy work; shape/range
    // validation of the values themselves is the fingerprint's
    // RestoreState job.
    internal static bool TryDecodeEntries(
        string text,
        int maxEntryCount,
        int maxValueCount,
        out IReadOnlyList<FingerprintStateEntry> entries,
        out string error)
    {
        entries = [];
        error = string.Empty;
        if (!text.StartsWith(GenericPrefix, StringComparison.Ordinal))
        {
            error = $"expected the generic state encoding starting with \"{GenericPrefix}\" " +
                "(or a fingerprint-defined string form)";
            return false;
        }
        var body = text.AsSpan(GenericPrefix.Length);
        if (body.Length == 0)
            return true;
        // Parse incrementally without Split: a crafted value full of
        // separators must hit the entry/value caps before allocating
        // arrays proportional to its length.
        var result = new List<FingerprintStateEntry>();
        var totalValues = 0;
        var rest = body;
        while (true)
        {
            if (result.Count >= maxEntryCount)
            {
                error = $"more than {maxEntryCount} state entries";
                return false;
            }
            var separator = rest.IndexOf(';');
            var segment = separator < 0 ? rest : rest[..separator];
            var equals = segment.IndexOf('=');
            if (equals < 0
                || !long.TryParse(segment[..equals],
                    NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var key))
            {
                error = $"malformed state entry \"{Truncate(segment)}\"";
                return false;
            }
            var valuesPart = segment[(equals + 1)..];
            var values = new List<long>();
            if (valuesPart.Length > 0)
            {
                var valueRest = valuesPart;
                while (true)
                {
                    if (totalValues >= maxValueCount)
                    {
                        error = $"more than {maxValueCount} state values";
                        return false;
                    }
                    var comma = valueRest.IndexOf(',');
                    var part = comma < 0 ? valueRest : valueRest[..comma];
                    if (!long.TryParse(part,
                            NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
                    {
                        error = $"malformed state value \"{Truncate(part)}\"";
                        return false;
                    }
                    values.Add(value);
                    totalValues++;
                    if (comma < 0)
                        break;
                    valueRest = valueRest[(comma + 1)..];
                }
            }
            result.Add(new FingerprintStateEntry(key, values));
            if (separator < 0)
                break;
            rest = rest[(separator + 1)..];
        }
        entries = result;
        return true;
    }

    // Captures every enabled fingerprint's state into the exchange
    // dictionary. Stateless fingerprints and fingerprints whose state
    // is currently empty are omitted (missing key = no state);
    // declining, oversized, or throwing captures are reported as
    // unavailable with the reason, distinct from having no state.
    internal static (Dictionary<string, string> State, FungeFingerprintStateUnavailable[] Unavailable)
        Capture(IFingerprint[] fingerprints, FungeHostPolicy policy)
    {
        var state = new Dictionary<string, string>(StringComparer.Ordinal);
        var unavailable = new List<FungeFingerprintStateUnavailable>();
        long totalLength = 0;
        foreach (var fingerprint in fingerprints)
        {
            var name = HandprintName(fingerprint.Handprint);
            try
            {
                string? text;
                if (fingerprint is IFingerprintStateText textCapture)
                {
                    if (!textCapture.TryCaptureStateText(out text))
                    {
                        unavailable.Add(new FungeFingerprintStateUnavailable(name,
                            $"{name} declined to capture its state (it may hold live resources " +
                            "such as open file handles or sockets, which are never serialized)."));
                        continue;
                    }
                }
                else if (fingerprint is IFingerprintStateCapture capture)
                {
                    if (!capture.TryCaptureState(out var entries))
                    {
                        unavailable.Add(new FungeFingerprintStateUnavailable(name,
                            $"{name} declined to capture its state (it may hold live resources " +
                            "such as open file handles or sockets, which are never serialized)."));
                        continue;
                    }
                    if (entries.Count == 0)
                        continue;
                    if (entries.Count > policy.MaxFingerprintStateEntryCount
                        || entries.Sum(static entry => (long)entry.Values.Count)
                            > policy.MaxFingerprintStateValueCount)
                    {
                        unavailable.Add(new FungeFingerprintStateUnavailable(name,
                            $"{name} state has too many entries or values to capture " +
                            $"as fingerprint state (caps: {policy.MaxFingerprintStateEntryCount} entries, " +
                            $"{policy.MaxFingerprintStateValueCount} values)."));
                        continue;
                    }
                    // Bound the encoded length before building it:
                    // value-count caps alone still allow tens of
                    // megabytes of digits.
                    if (EncodedLength(entries) > policy.MaxFingerprintStateValueLength)
                    {
                        unavailable.Add(new FungeFingerprintStateUnavailable(name,
                            $"{name} state is too large to capture as fingerprint state " +
                            $"(over {policy.MaxFingerprintStateValueLength} characters)."));
                        continue;
                    }
                    text = EncodeEntries(entries);
                }
                else
                {
                    continue;
                }
                if (string.IsNullOrEmpty(text))
                    continue;
                if (text.Length > policy.MaxFingerprintStateValueLength)
                {
                    unavailable.Add(new FungeFingerprintStateUnavailable(name,
                        $"{name} state is too large to capture as fingerprint state " +
                        $"({text.Length} characters, cap {policy.MaxFingerprintStateValueLength})."));
                    continue;
                }
                // The dictionary as a whole must stay within the
                // same entry/total caps Restore enforces, so a
                // captured dictionary always round-trips.
                if (!state.ContainsKey(name)
                    && state.Count >= policy.MaxFingerprintStateEntries)
                {
                    unavailable.Add(new FungeFingerprintStateUnavailable(name,
                        $"{name} state was not captured: the fingerprint state " +
                        $"dictionary is capped at {policy.MaxFingerprintStateEntries} entries."));
                    continue;
                }
                if (totalLength + text.Length > policy.MaxFingerprintStateTotalLength)
                {
                    unavailable.Add(new FungeFingerprintStateUnavailable(name,
                        $"{name} state was not captured: the fingerprint state " +
                        $"dictionary is capped at {policy.MaxFingerprintStateTotalLength} " +
                        "characters in total."));
                    continue;
                }
                if (state.TryGetValue(name, out var replaced))
                    totalLength -= replaced.Length;
                totalLength += text.Length;
                state[name] = text;
            }
            catch (Exception ex)
            {
                unavailable.Add(new FungeFingerprintStateUnavailable(name,
                    $"{name} state capture failed: {ex.Message}"));
            }
        }
        return (state, [.. unavailable]);
    }

    // Converts fingerprint state captured inside a state token to
    // the exchange dictionary. Used on stops where the live
    // instances have already run termination cleanup (step_limit,
    // post-loop timeout) but the token preserved the boundary
    // state, so the reported dictionary matches the token. The
    // generic encoding is used even for IFingerprintStateText
    // fingerprints here, since the token stores entry lists.
    internal static (Dictionary<string, string> State, FungeFingerprintStateUnavailable[] Unavailable)
        FromCapturedEntries(
            IReadOnlyList<FungeFingerprintState> captured, FungeHostPolicy policy)
    {
        var state = new Dictionary<string, string>(StringComparer.Ordinal);
        var unavailable = new List<FungeFingerprintStateUnavailable>();
        long totalLength = 0;
        foreach (var entry in captured)
        {
            if (entry.Entries.Count == 0)
                continue;
            var name = HandprintName(entry.Handprint);
            if (EncodedLength(entry.Entries) > policy.MaxFingerprintStateValueLength
                || state.Count >= policy.MaxFingerprintStateEntries)
            {
                unavailable.Add(new FungeFingerprintStateUnavailable(name,
                    $"{name} state is too large to capture as fingerprint state."));
                continue;
            }
            var text = EncodeEntries(entry.Entries);
            if (totalLength + text.Length > policy.MaxFingerprintStateTotalLength)
            {
                unavailable.Add(new FungeFingerprintStateUnavailable(name,
                    $"{name} state was not captured: the fingerprint state " +
                    $"dictionary is capped at {policy.MaxFingerprintStateTotalLength} " +
                    "characters in total."));
                continue;
            }
            totalLength += text.Length;
            state[name] = text;
        }
        return (state, [.. unavailable]);
    }

    // Restores an exchange dictionary into the enabled fingerprint
    // instances. Returns the error detail, or null on success. Keys
    // are normalized like fingerprint names (trim, uppercase); every
    // key must name an enabled fingerprint that supports state
    // restore, and caps are enforced before any restore runs. A
    // failure partway leaves earlier fingerprints restored, but the
    // caller does not execute in that case.
    internal static string? Restore(
        IReadOnlyDictionary<string, string>? state,
        IFingerprint[] fingerprints,
        FungeHostPolicy policy)
    {
        if (state is null || state.Count == 0)
            return null;
        if (state.Count > policy.MaxFingerprintStateEntries)
            return $"fingerprintState must contain at most {policy.MaxFingerprintStateEntries} entries.";
        var byName = new Dictionary<string, IFingerprint>(StringComparer.Ordinal);
        foreach (var fingerprint in fingerprints)
            byName[NormalizeKey(HandprintName(fingerprint.Handprint))] = fingerprint;
        // Validate everything (keys, caps, support) and decode the
        // generic forms before any fingerprint is mutated, so a
        // crafted dictionary cannot force decoding work or partial
        // restores ahead of a cheap validation failure. A
        // fingerprint's own RestoreState validation can still fail
        // partway through applying; the caller does not execute then.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        long totalLength = 0;
        var pending = new List<(string Key, IFingerprint Fingerprint, string Value,
            IReadOnlyList<FingerprintStateEntry>? Entries)>();
        foreach (var (rawKey, value) in state.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            var key = NormalizeKey(rawKey);
            if (!seen.Add(key))
                return $"fingerprintState contains duplicate entry '{key}'.";
            if (value is null)
                return $"fingerprintState '{key}' must be a string.";
            if (value.Length > policy.MaxFingerprintStateValueLength)
                return $"fingerprintState '{key}' must be at most " +
                    $"{policy.MaxFingerprintStateValueLength} characters.";
            totalLength += value.Length;
            if (totalLength > policy.MaxFingerprintStateTotalLength)
                return $"fingerprintState values must total at most " +
                    $"{policy.MaxFingerprintStateTotalLength} characters.";
            if (!byName.TryGetValue(key, out var fingerprint))
                return $"fingerprintState '{key}' does not match an enabled fingerprint; " +
                    "enable that fingerprint first, or remove the entry.";
            if (fingerprint is IFingerprintStateText)
            {
                pending.Add((key, fingerprint, value, null));
            }
            else if (fingerprint is IFingerprintStateCapture)
            {
                if (!TryDecodeEntries(value,
                        policy.MaxFingerprintStateEntryCount,
                        policy.MaxFingerprintStateValueCount,
                        out var entries, out var decodeError))
                    return $"fingerprintState '{key}' is invalid: {decodeError}.";
                pending.Add((key, fingerprint, value, entries));
            }
            else
            {
                return $"fingerprintState '{key}' cannot be restored: " +
                    "that fingerprint does not support state capture/restore.";
            }
        }
        foreach (var (key, fingerprint, value, entries) in pending)
        {
            try
            {
                if (entries is not null)
                    ((IFingerprintStateCapture)fingerprint).RestoreState(entries);
                else
                    ((IFingerprintStateText)fingerprint).RestoreStateText(value);
            }
            catch (ArgumentException ex)
            {
                return $"fingerprintState '{key}' is invalid: {ex.Message}";
            }
        }
        return null;
    }
}
