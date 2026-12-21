namespace Esolang.Funge.Fingerprints.Refc;

/// <summary>
/// Provides the standard Funge-98 <c>REFC</c> fingerprint (handprint <c>0x52454643</c>).
/// </summary>
public sealed partial class ReferencedCellsFingerprint(string? name = null) : IFingerprint, IFingerprintStateCapture
{
    readonly Dictionary<int, (int X, int Y, int Z)> _table = [];
    int _nextRef;
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"REFC"</c>.
    /// </summary>
    public const string NAME = "REFC";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    // The adapter reflects with the stack untouched when no vector context
    // is available, so R never runs without one.
    [FingerprintInstruction('R', Effects = FingerprintEffects.MayReflect, Description = "Pop vector, store in global table, push new reference integer")]
    int Remember(VectorOperand vector)
    {
        var refId = _nextRef++;
        _table[refId] = (vector.X, vector.Y, vector.Z);
        return refId;
    }

    [FingerprintInstruction('D', Effects = FingerprintEffects.MayReflect, Description = "Pop reference integer, push stored vector; reflect if invalid")]
    void Dereference(int refId, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeVectorContext vector)
        {
            // Push the operand back so the reflect leaves the stack untouched.
            ctx.Push(refId);
            ctx.Reflect();
            return;
        }

        if (!_table.TryGetValue(refId, out var v))
        {
            ctx.Reflect();
            return;
        }

        vector.PushVector(v.X, v.Y, v.Z);
    }

    // One entry per reference (key is the reference ID, values are the
    // x, y, z cell), plus a key -1 entry holding the next reference ID
    // so restored references never collide with new ones.
    /// <inheritdoc/>
    public bool TryCaptureState(out IReadOnlyList<FingerprintStateEntry> entries)
    {
        entries =
        [
            new FingerprintStateEntry(-1, [_nextRef]),
            .. _table
                .OrderBy(static pair => pair.Key)
                .Select(static pair => new FingerprintStateEntry(
                    pair.Key, [pair.Value.X, pair.Value.Y, pair.Value.Z])),
        ];
        return true;
    }

    /// <inheritdoc/>
    public void RestoreState(IReadOnlyList<FingerprintStateEntry> entries)
    {
        if (entries is null)
            throw new ArgumentNullException(nameof(entries));
        var table = new Dictionary<int, (int X, int Y, int Z)>();
        int? nextRef = null;
        foreach (var entry in entries)
        {
            if (entry.Key == -1)
            {
                if (nextRef is not null
                    || entry.Values.Count != 1
                    || entry.Values[0] is < 0 or > int.MaxValue)
                    throw new ArgumentException("Invalid REFC state entry.", nameof(entries));
                nextRef = (int)entry.Values[0];
                continue;
            }
            if (entry.Key is < 0 or > int.MaxValue
                || entry.Values.Count != 3
                || entry.Values.Any(static v => v is < int.MinValue or > int.MaxValue)
                || table.ContainsKey((int)entry.Key))
                throw new ArgumentException("Invalid REFC state entry.", nameof(entries));
            table[(int)entry.Key] =
                ((int)entry.Values[0], (int)entry.Values[1], (int)entry.Values[2]);
        }
        if (nextRef is null || table.Keys.Any(id => id >= nextRef.Value))
            throw new ArgumentException("Invalid REFC state entry.", nameof(entries));
        _table.Clear();
        foreach (var pair in table)
            _table[pair.Key] = pair.Value;
        _nextRef = nextRef.Value;
    }
}
