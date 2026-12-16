namespace Esolang.Funge.Fingerprints.Refc;

/// <summary>
/// Provides the standard Funge-98 <c>REFC</c> fingerprint (handprint <c>0x52454643</c>).
/// </summary>
public sealed partial class ReferencedCellsFingerprint(string? name = null) : IFingerprint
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
    [FingerprintInstruction('R', Effects = FingerprintEffects.MayReflect)]
    int Remember(VectorOperand vector)
    {
        var refId = _nextRef++;
        _table[refId] = (vector.X, vector.Y, vector.Z);
        return refId;
    }

    [FingerprintInstruction('D', Effects = FingerprintEffects.MayReflect)]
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
}
