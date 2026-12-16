namespace Esolang.Funge.Fingerprints.Mode;

public class ModeFingerprintTests
{
    sealed class BasicContext : IFungeExecutionContext
    {
        readonly Stack<int> _stack = new();
        public bool Reflected { get; private set; }
        public void Push(int value) => _stack.Push(value);
        public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
        public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
        public void Reflect() => Reflected = true;
    }

    sealed class ModeContext : IFungeExecutionContext, IFungeModeContext
    {
        readonly Stack<int> _stack = new();
        public bool Reflected { get; private set; }
        public bool HoverMode { get; set; }
        public bool InvertMode { get; set; }
        public bool QueueMode { get; set; }
        public bool SwitchMode { get; set; }
        public void Push(int value) => _stack.Push(value);
        public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
        public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
        public void Reflect() => Reflected = true;
    }

    [Test]
    public async Task Handprint_MatchesStandardModeValue()
    {
        var fp = new ModeFingerprint();
        await Assert.That(fp.Handprint).IsEqualTo(0x4D4F4445);
        await Assert.That(fp.Instructions.Keys).IsEquivalentTo(['H', 'I', 'Q', 'S']);
    }

    [Test]
    public async Task Instructions_ToggleEachModeIndependently()
    {
        var fp = new ModeFingerprint();
        var ctx = new ModeContext();

        await fp.Instructions['H'].Handler(ctx);
        await Assert.That(ctx.HoverMode).IsTrue();
        await Assert.That(ctx.InvertMode).IsFalse();
        await Assert.That(ctx.QueueMode).IsFalse();
        await Assert.That(ctx.SwitchMode).IsFalse();
        await Assert.That(ctx.Reflected).IsFalse();

        await fp.Instructions['I'].Handler(ctx);
        await fp.Instructions['Q'].Handler(ctx);
        await fp.Instructions['S'].Handler(ctx);
        await Assert.That(ctx.HoverMode).IsTrue();
        await Assert.That(ctx.InvertMode).IsTrue();
        await Assert.That(ctx.QueueMode).IsTrue();
        await Assert.That(ctx.SwitchMode).IsTrue();

        await fp.Instructions['H'].Handler(ctx);
        await fp.Instructions['I'].Handler(ctx);
        await fp.Instructions['Q'].Handler(ctx);
        await fp.Instructions['S'].Handler(ctx);
        await Assert.That(ctx.HoverMode).IsFalse();
        await Assert.That(ctx.InvertMode).IsFalse();
        await Assert.That(ctx.QueueMode).IsFalse();
        await Assert.That(ctx.SwitchMode).IsFalse();
    }

    [Test]
    [Arguments('H')]
    [Arguments('I')]
    [Arguments('Q')]
    [Arguments('S')]
    public async Task Instructions_ReflectWhenModeContextUnavailable(char letter)
    {
        var fp = new ModeFingerprint();
        var ctx = new BasicContext();

        await fp.Instructions[letter].Handler(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    static async Task AssertDescriptor(
        IFingerprint fingerprint,
        char letter,
        FingerprintEffects effects,
        params FingerprintOperandKind[] operands)
    {
        var descriptor = fingerprint.Instructions[letter].Descriptor;
        await Assert.That(descriptor.IsUnknown).IsFalse();
        await Assert.That(descriptor.Effects).IsEqualTo(effects);
        await Assert.That(string.Join(",", descriptor.Operands.Select(static o => o.Kind)))
            .IsEqualTo(string.Join(",", operands));
    }

    [Test]
    public async Task Descriptors_DeclareModeEffectAndNoOperands()
    {
        var fp = new ModeFingerprint();
        foreach (var letter in "HIQS")
            await AssertDescriptor(fp, letter,
                FingerprintEffects.Mode | FingerprintEffects.MayReflect);
    }
}
