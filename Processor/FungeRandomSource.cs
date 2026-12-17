namespace Esolang.Funge.Processor;

// Random source whose state is a seed plus a count of raw 32-bit draws,
// so a suspended execution can be serialized and restored by reseeding
// and replaying (skipping) that many draws. Every random value the
// runtime hands out is derived from raw draws of exactly four bytes:
// NextUInt32 consumes one or more draws (rejection sampling), and
// NextSingle consumes one draw. Reseeding resets the count.
sealed class FungeRandomSource : IFungeRandomContext
{
    readonly Lock _sync = new();
    Random _random;
    uint _seed;
    long _draws;

    public FungeRandomSource()
    {
        _seed = NewSeed();
        _random = new Random(unchecked((int)_seed));
    }

    // The seed of the current sequence and how many raw draws have been
    // consumed from it, for state capture.
    public (uint Seed, long Draws) CaptureState()
    {
        using (_sync.EnterScope())
            return (_seed, _draws);
    }

    // Restores a captured seed/draw count by reseeding and replaying
    // the draws. Replay reads in large chunks: the byte sequence of a
    // seeded Random does not depend on the chunk size, and the
    // cancellation token is checked between chunks so a host timeout
    // bounds a long replay.
    public void RestoreState(uint seed, long draws, CancellationToken cancellationToken)
    {
        using (_sync.EnterScope())
        {
            _seed = seed;
            _draws = draws;
            _random = new Random(unchecked((int)seed));
            var buffer = new byte[65_536];
            var remainingBytes = draws * 4;
            while (remainingBytes > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var chunk = (int)Math.Min(remainingBytes, buffer.Length);
                _random.NextBytes(buffer.AsSpan(0, chunk));
                remainingBytes -= chunk;
            }
        }
    }

    public uint NextUInt32(uint exclusiveUpperBound)
    {
        ArgumentOutOfRangeException.ThrowIfZero(exclusiveUpperBound);

        using (_sync.EnterScope())
        {
            var limit = uint.MaxValue - uint.MaxValue % exclusiveUpperBound;
            while (true)
            {
                var candidate = NextRawUInt32();
                if (candidate < limit)
                    return candidate % exclusiveUpperBound;
            }
        }
    }

    public float NextSingle()
    {
        using (_sync.EnterScope())
            // One raw draw, top 24 bits scaled into [0, 1), so the
            // consumption count alone determines the sequence.
            return (NextRawUInt32() >> 8) * (1.0f / 16_777_216.0f);
    }

    public void Reseed(uint seed)
    {
        using (_sync.EnterScope())
        {
            _seed = seed;
            _draws = 0;
            _random = new Random(unchecked((int)seed));
        }
    }

    public void Reseed()
    {
        using (_sync.EnterScope())
        {
            _seed = NewSeed();
            _draws = 0;
            _random = new Random(unchecked((int)_seed));
        }
    }

    static uint NewSeed() => unchecked((uint)Random.Shared.Next());

    uint NextRawUInt32()
    {
        _draws++;
        var bytes = new byte[4];
        _random.NextBytes(bytes);
        return BitConverter.ToUInt32(bytes, 0);
    }
}
