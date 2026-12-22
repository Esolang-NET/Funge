using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;
namespace Esolang.Funge.Fingerprints.Time;

sealed class TestContext : IFungeExecutionContext, IFungeInstructionPointerContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public int InstructionPointerId { get; set; }
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
}

sealed class CoreOnlyContext : IFungeExecutionContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
}

public class TimeFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(TimeFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        return instr.Handler;
    }

    [Test]
    public async Task Handprint_IsCorrect()
        => await Assert.That(new TimeFingerprint().Handprint).IsEqualTo(0x54494D45);

    [Test]
    public async Task D_PushesDayOfMonth()
    {
        var fp = new TimeFingerprint();
        var ctx = new TestContext();
        var before = DateTime.Now.Day;
        await (await Instruction(fp, 'D'))(ctx);
        var after = DateTime.Now.Day;

        await Assert.That(ctx.Pop())
            .IsGreaterThanOrEqualTo(Math.Min(before, after))
            .And.IsLessThanOrEqualTo(Math.Max(before, after));
    }

    [Test]
    public async Task F_PushesZeroBasedDayOfYear()
    {
        var fp = new TimeFingerprint();
        var ctx = new TestContext();
        var before = DateTime.Now.DayOfYear - 1;
        await (await Instruction(fp, 'F'))(ctx);
        var after = DateTime.Now.DayOfYear - 1;

        await Assert.That(ctx.Pop())
            .IsGreaterThanOrEqualTo(Math.Min(before, after))
            .And.IsLessThanOrEqualTo(Math.Max(before, after));
    }

    [Test]
    public async Task G_And_L_SwitchBetweenGmtAndLocalMode()
    {
        var fp = new TimeFingerprint();
        var ctx = new TestContext { InstructionPointerId = 1 };

        await (await Instruction(fp, 'G'))(ctx);
        var utcYear = DateTime.UtcNow.Year;
        await (await Instruction(fp, 'Y'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(utcYear);

        await (await Instruction(fp, 'L'))(ctx);
        var localYear = DateTime.Now.Year;
        await (await Instruction(fp, 'Y'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(localYear);
    }

    [Test]
    public async Task GmtMode_IsScopedPerInstructionPointer_AndCopiedOnClone()
    {
        var fp = new TimeFingerprint();
        var parent = new TestContext { InstructionPointerId = 1 };
        var child = new TestContext { InstructionPointerId = 2 };

        await (await Instruction(fp, 'G'))(parent);
        fp.OnInstructionPointerCloned(1, 2);
        fp.OnInstructionPointerTerminated(1);

        var utcYear = DateTime.UtcNow.Year;
        await (await Instruction(fp, 'Y'))(child);
        await Assert.That(child.Pop()).IsEqualTo(utcYear);

        await (await Instruction(fp, 'L'))(child);
        var localYear = DateTime.Now.Year;
        await (await Instruction(fp, 'Y'))(child);
        await Assert.That(child.Pop()).IsEqualTo(localYear);
    }

    [Test]
    public async Task H_PushesHour()
    {
        var fp = new TimeFingerprint();
        var ctx = new TestContext();
        var before = DateTime.Now.Hour;
        await (await Instruction(fp, 'H'))(ctx);
        var after = DateTime.Now.Hour;

        await Assert.That(ctx.Pop())
            .IsGreaterThanOrEqualTo(Math.Min(before, after))
            .And.IsLessThanOrEqualTo(Math.Max(before, after));
    }

    [Test]
    public async Task M_PushesMinute()
    {
        var fp = new TimeFingerprint();
        var ctx = new TestContext();
        var before = DateTime.Now.Minute;
        await (await Instruction(fp, 'M'))(ctx);
        var after = DateTime.Now.Minute;

        await Assert.That(ctx.Pop())
            .IsGreaterThanOrEqualTo(Math.Min(before, after))
            .And.IsLessThanOrEqualTo(Math.Max(before, after));
    }

    [Test]
    public async Task O_PushesMonth()
    {
        var fp = new TimeFingerprint();
        var ctx = new TestContext();
        var before = DateTime.Now.Month;
        await (await Instruction(fp, 'O'))(ctx);
        var after = DateTime.Now.Month;

        await Assert.That(ctx.Pop())
            .IsGreaterThanOrEqualTo(Math.Min(before, after))
            .And.IsLessThanOrEqualTo(Math.Max(before, after));
    }

    [Test]
    public async Task S_PushesSecond()
    {
        var fp = new TimeFingerprint();
        var ctx = new TestContext();
        var before = DateTime.Now.Second;
        await (await Instruction(fp, 'S'))(ctx);
        var after = DateTime.Now.Second;

        await Assert.That(ctx.Pop())
            .IsGreaterThanOrEqualTo(Math.Min(before, after))
            .And.IsLessThanOrEqualTo(Math.Max(before, after));
    }

    [Test]
    public async Task W_PushesSundayBasedDayOfWeek()
    {
        var fp = new TimeFingerprint();
        var ctx = new TestContext();

        await (await Instruction(fp, 'W'))(ctx);

        await Assert.That(ctx.Pop()).IsEqualTo((int)DateTime.Now.DayOfWeek + 1);
    }

    [Test]
    public async Task Y_PushesYear()
    {
        var fp = new TimeFingerprint();
        var ctx = new TestContext();
        await (await Instruction(fp, 'Y'))(ctx);
        await Assert.That(ctx.Pop()).IsEqualTo(DateTime.Now.Year);
    }

    [Test]
    [Arguments('G')]
    [Arguments('L')]
    public async Task ModeSwitchWithoutIpContext_Reflects(char instruction)
    {
        var fp = new TimeFingerprint();
        var ctx = new CoreOnlyContext();

        await (await Instruction(fp, instruction))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    [Arguments('D')]
    [Arguments('F')]
    [Arguments('H')]
    [Arguments('M')]
    [Arguments('O')]
    [Arguments('S')]
    [Arguments('W')]
    [Arguments('Y')]
    public async Task GetterWithoutIpContext_ReflectsWithoutPushing(char instruction)
    {
        // The GMT/local mode is per instruction pointer, so without
        // an instruction-pointer context the getter cannot know
        // which clock to read: like G/L, it reflects and pushes
        // nothing (the sentinel stays on top).
        var fp = new TimeFingerprint();
        var ctx = new CoreOnlyContext();
        ctx.Push(-1);

        await (await Instruction(fp, instruction))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
        await Assert.That(ctx.Pop()).IsEqualTo(-1);
    }

    [Test]
    public async Task Descriptors_DeclareOperandsAndEffects()
    {
        var fp = new TimeFingerprint();
        (char Letter, FingerprintEffects Effects)[] expected =
        [
            ('D', FingerprintEffects.Clock | FingerprintEffects.MayReflect),
            ('F', FingerprintEffects.Clock | FingerprintEffects.MayReflect),
            ('G', FingerprintEffects.Mode | FingerprintEffects.MayReflect),
            ('H', FingerprintEffects.Clock | FingerprintEffects.MayReflect),
            ('L', FingerprintEffects.Mode | FingerprintEffects.MayReflect),
            ('M', FingerprintEffects.Clock | FingerprintEffects.MayReflect),
            ('O', FingerprintEffects.Clock | FingerprintEffects.MayReflect),
            ('S', FingerprintEffects.Clock | FingerprintEffects.MayReflect),
            ('W', FingerprintEffects.Clock | FingerprintEffects.MayReflect),
            ('Y', FingerprintEffects.Clock | FingerprintEffects.MayReflect),
        ];

        await Assert.That(fp.Instructions.Count).IsEqualTo(expected.Length);
        foreach (var (letter, effects) in expected)
        {
            var descriptor = fp.Instructions[letter].Descriptor;
            await Assert.That(descriptor.IsUnknown).IsFalse();
            await Assert.That(descriptor.Operands.Count).IsEqualTo(0);
            await Assert.That(descriptor.Effects).IsEqualTo(effects);
        }
    }


    [Test]
    public async Task StateCapture_RoundTripsFlags()
    {
        var fp = new TimeFingerprint();
        fp.RestoreState(
            [new FingerprintStateEntry(1, [1]), new FingerprintStateEntry(2, [0])]);
        await Assert.That(fp.TryCaptureState(out var entries)).IsTrue();
        await Assert.That(entries.Count).IsEqualTo(2);
        await Assert.That(entries[0].Values).IsEquivalentTo([1L]);
        await Assert.That(entries[1].Values).IsEquivalentTo([0L]);
    }

    [Test]
    public async Task StateCapture_InvalidEntries_Throw()
    {
        var fp = new TimeFingerprint();
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => Task.Run(() => fp.RestoreState(null!)));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(-1, [1])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(1, [])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(1, [2])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [new FingerprintStateEntry(1, [1]), new FingerprintStateEntry(1, [0])])));
    }

}
