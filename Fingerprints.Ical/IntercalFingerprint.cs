namespace Esolang.Funge.Fingerprints.Ical;

/// <summary>
/// Provides the standard Funge-98 <c>ICAL</c> fingerprint (handprint <c>0x4943414C</c>).
/// </summary>
public sealed partial class IntercalFingerprint(string? name = null) : IFingerprint, IFungeInstructionPointerLifecycle, IFingerprintStateCapture
{
    readonly Dictionary<int, Stack<(int X, int Y, int Z)>> _addressStacks = [];
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"ICAL"</c>.
    /// </summary>
    public const string NAME = "ICAL";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    static int DetermineWidth(int value)
        => unchecked((uint)value) <= 0xFFFF ? 16 : 32;

    static int RotateRight(int value, int bitWidth)
    {
        var u = unchecked((uint)value);
        return bitWidth == 16
            ? unchecked((int)(ushort)(u >> 1 & 0x7FFFu | (u & 1u) << 15))
            : unchecked((int)(u >> 1 | (u & 1u) << 31));
    }

    [FingerprintInstruction('A', Description = "Unary AND: a & ror(a,1) with bit-width determined by value magnitude")]
    static int UnaryAnd(int a) => a & RotateRight(a, DetermineWidth(a));

    [FingerprintInstruction('F', Effects = FingerprintEffects.IpControl | FingerprintEffects.MayReflect,
        Description = "FORGET n: discard n entries from address stack; reflect if n<0")]
    void Forget(int n, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeInstructionPointerContext ip)
        {
            // The capability check preceded the pop before migration;
            // restore the operand so reflecting leaves the stack unchanged.
            ctx.Push(n);
            ctx.Reflect();
            return;
        }

        if (n < 0)
        {
            ctx.Reflect();
            return;
        }

        var stack = GetStack(ip.InstructionPointerId);
        for (var i = 0; i < n && stack.Count > 0; i++)
            stack.Pop();
    }

    [FingerprintInstruction('I', Description = "Mingle(a,b): interleave bits; result bit 2k+1=a bit k, bit 2k=b bit k")]
    static int Mingle(int b, int a)
    {
        // Mingle(a, b): result bit 2k+1 = a bit k, bit 2k = b bit k
        var result = 0;
        for (var k = 0; k < 16; k++)
        {
            if ((a & (1 << k)) != 0)
                result |= 1 << (2 * k + 1);
            if ((b & (1 << k)) != 0)
                result |= 1 << (2 * k);
        }

        return result;
    }

    [FingerprintInstruction('N', Effects = FingerprintEffects.IpControl | FingerprintEffects.MayReflect,
        Description = "NEXT: push position, jump to target; reflect if stack>=79 or no IFungePositionContext/VectorContext")]
    void Next(VectorOperand target, IFungeExecutionContext ctx)
    {
        // The generated adapter has already verified the vector capability
        // (reflecting without popping when it is missing) and popped the
        // target. The remaining checks preceded the pop before migration,
        // so restore the target when reflecting to leave the stack unchanged.
        if (ctx is not IFungePositionContext pos
            || ctx is not IFungeInstructionPointerContext ip
            || GetStack(ip.InstructionPointerId).Count >= 79)
        {
            ((IFungeVectorContext)ctx).PushVector(target.X, target.Y, target.Z);
            ctx.Reflect();
            return;
        }

        var stack = GetStack(ip.InstructionPointerId);
        stack.Push(pos.Position);
        pos.Position = (target.X, target.Y, target.Z);
    }

    [FingerprintInstruction('O', Description = "Unary OR: a | ror(a,1)")]
    static int UnaryOr(int a) => a | RotateRight(a, DetermineWidth(a));

    [FingerprintInstruction('R', Effects = FingerprintEffects.IpControl | FingerprintEffects.MayReflect,
        Description = "RESUME n: pop n entries from address stack, set position to last; reflect if n<0")]
    void Resume(int n, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungePositionContext pos
            || ctx is not IFungeInstructionPointerContext ip)
        {
            // The capability checks preceded the pop before migration;
            // restore the operand so reflecting leaves the stack unchanged.
            ctx.Push(n);
            ctx.Reflect();
            return;
        }

        if (n < 0)
        {
            ctx.Reflect();
            return;
        }

        var stack = GetStack(ip.InstructionPointerId);
        var last = pos.Position;
        var popped = 0;
        while (popped < n && stack.Count > 0)
        {
            last = stack.Pop();
            popped++;
        }

        if (popped > 0)
            pos.Position = last;
    }

    [FingerprintInstruction('S', Description = "Select(a,b): collect bits of a where b's bit is set, right-justified")]
    static int Select(int b, int a)
    {
        // Select(a, b): collect bits of a where b's bit is set, right-justified
        var result = 0;
        var pos = 0;
        for (var k = 0; k < 32; k++)
        {
            if ((b & (1 << k)) != 0)
            {
                if ((a & (1 << k)) != 0)
                    result |= 1 << pos;
                pos++;
            }
        }

        return result;
    }

    [FingerprintInstruction('X', Description = "Unary XOR: a ^ ror(a,1)")]
    static int UnaryXor(int a) => a ^ RotateRight(a, DetermineWidth(a));

    Stack<(int X, int Y, int Z)> GetStack(int id)
    {
        if (!_addressStacks.TryGetValue(id, out var stack))
        {
            stack = new Stack<(int X, int Y, int Z)>();
            _addressStacks[id] = stack;
        }

        return stack;
    }

    /// <inheritdoc/>
    public void OnInstructionPointerCloned(int parentInstructionPointerId, int childInstructionPointerId)
    {
        if (_addressStacks.TryGetValue(parentInstructionPointerId, out var parentStack))
        {
            var childStack = new Stack<(int X, int Y, int Z)>(new Stack<(int X, int Y, int Z)>(parentStack));
            _addressStacks[childInstructionPointerId] = childStack;
        }
    }

    /// <inheritdoc/>
    public void OnInstructionPointerTerminated(int instructionPointerId)
        => _addressStacks.Remove(instructionPointerId);

    // One entry per instruction pointer: key is the IP ID, values are
    // the address stack flattened bottom-first as x, y, z triples.
    /// <inheritdoc/>
    public bool TryCaptureState(out IReadOnlyList<FingerprintStateEntry> entries)
    {
        entries = [.. _addressStacks
            .OrderBy(static pair => pair.Key)
            .Select(static pair => new FingerprintStateEntry(
                pair.Key,
                pair.Value.Reverse().SelectMany(static v => new long[] { v.X, v.Y, v.Z })))];
        return true;
    }

    /// <inheritdoc/>
    public void RestoreState(IReadOnlyList<FingerprintStateEntry> entries)
    {
        if (entries is null)
            throw new ArgumentNullException(nameof(entries));
        var stacks = new Dictionary<int, Stack<(int X, int Y, int Z)>>();
        foreach (var entry in entries)
        {
            if (entry.Key is < 0 or > int.MaxValue
                || entry.Values.Count % 3 != 0
                || entry.Values.Any(static v => v is < int.MinValue or > int.MaxValue)
                || stacks.ContainsKey((int)entry.Key))
                throw new ArgumentException("Invalid ICAL state entry.", nameof(entries));
            var stack = new Stack<(int X, int Y, int Z)>();
            for (var i = 0; i < entry.Values.Count; i += 3)
                stack.Push(((int)entry.Values[i], (int)entry.Values[i + 1], (int)entry.Values[i + 2]));
            stacks[(int)entry.Key] = stack;
        }
        _addressStacks.Clear();
        foreach (var pair in stacks)
            _addressStacks[pair.Key] = pair.Value;
    }
}
