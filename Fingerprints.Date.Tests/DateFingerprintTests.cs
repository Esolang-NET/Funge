using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;
namespace Esolang.Funge.Fingerprints.Date;

sealed class TestContext : IFungeExecutionContext
{
    readonly Stack<int> _stack = new();

    public bool Reflected { get; set; }

    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
}

public class DateFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(DateFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        Assert.NotNull(instr);
        return instr;
    }

    static void PushDate(TestContext ctx, int year, int month, int day)
    {
        ctx.Push(year);
        ctx.Push(month);
        ctx.Push(day);
    }

    static async Task AssertDate(TestContext ctx, int year, int month, int day)
    {
        await Assert.That(ctx.Pop()).IsEqualTo(day);
        await Assert.That(ctx.Pop()).IsEqualTo(month);
        await Assert.That(ctx.Pop()).IsEqualTo(year);
    }

    [Test]
    public async Task Handprint_IsCorrect()
        => await Assert.That(new DateFingerprint().Handprint).IsEqualTo(0x44415445);

    [Test]
    public async Task Instruction_A_AddsDays()
    {
        var fp = new DateFingerprint();
        var ctx = new TestContext();
        PushDate(ctx, 2024, 2, 27);
        ctx.Push(3);

        await (await Instruction(fp, 'A'))(ctx);

        await AssertDate(ctx, 2024, 3, 1);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_C_ConvertsJulianDayToCalendarDate()
    {
        var fp = new DateFingerprint();
        var ctx = new TestContext();
        ctx.Push(2451545);

        await (await Instruction(fp, 'C'))(ctx);

        await AssertDate(ctx, 2000, 1, 1);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_D_ComputesDaysBetweenDates()
    {
        var fp = new DateFingerprint();
        var ctx = new TestContext();
        PushDate(ctx, 2024, 2, 28);
        PushDate(ctx, 2024, 3, 1);

        await (await Instruction(fp, 'D'))(ctx);

        await Assert.That(ctx.Pop()).IsEqualTo(2);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_J_ConvertsCalendarDateToJulianDay()
    {
        var fp = new DateFingerprint();
        var ctx = new TestContext();
        PushDate(ctx, 2000, 1, 1);

        await (await Instruction(fp, 'J'))(ctx);

        await Assert.That(ctx.Pop()).IsEqualTo(2451545);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_T_ConvertsZeroBasedDayOfYearToDate()
    {
        var fp = new DateFingerprint();
        var ctx = new TestContext();
        ctx.Push(2024);
        ctx.Push(59);

        await (await Instruction(fp, 'T'))(ctx);

        await AssertDate(ctx, 2024, 2, 29);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_W_PushesMondayBasedDayOfWeek()
    {
        var fp = new DateFingerprint();
        var ctx = new TestContext();
        PushDate(ctx, 2024, 6, 3);

        await (await Instruction(fp, 'W'))(ctx);

        await Assert.That(ctx.Pop()).IsEqualTo(0);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_Y_PushesZeroBasedDayOfYear()
    {
        var fp = new DateFingerprint();
        var ctx = new TestContext();
        PushDate(ctx, 2024, 12, 31);

        await (await Instruction(fp, 'Y'))(ctx);

        await Assert.That(ctx.Pop()).IsEqualTo(365);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task InvalidDate_Reflects()
    {
        var fp = new DateFingerprint();
        var ctx = new TestContext();
        PushDate(ctx, 2024, 2, 30);

        await (await Instruction(fp, 'J'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task InvalidDayOfYear_Reflects()
    {
        var fp = new DateFingerprint();
        var ctx = new TestContext();
        ctx.Push(2023);
        ctx.Push(365);

        await (await Instruction(fp, 'T'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_A_InvalidDate_Reflects()
    {
        var fp = new DateFingerprint();
        var ctx = new TestContext();
        PushDate(ctx, 2024, 13, 1);
        ctx.Push(1);

        await (await Instruction(fp, 'A'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_A_ResultOutOfRange_Reflects()
    {
        var fp = new DateFingerprint();
        var ctx = new TestContext();
        PushDate(ctx, 9999, 12, 31);
        ctx.Push(int.MaxValue);

        await (await Instruction(fp, 'A'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    public async Task Instruction_C_InvalidJulianDay_Reflects(int julianDay)
    {
        var fp = new DateFingerprint();
        var ctx = new TestContext();
        ctx.Push(julianDay);

        await (await Instruction(fp, 'C'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_D_InvalidSecondDate_Reflects()
    {
        var fp = new DateFingerprint();
        var ctx = new TestContext();
        PushDate(ctx, 2024, 1, 1);
        PushDate(ctx, 2024, 2, 30);

        await (await Instruction(fp, 'D'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_D_InvalidFirstDate_Reflects()
    {
        var fp = new DateFingerprint();
        var ctx = new TestContext();
        PushDate(ctx, 0, 1, 1);
        PushDate(ctx, 2024, 1, 1);

        await (await Instruction(fp, 'D'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    [Arguments('W')]
    [Arguments('Y')]
    public async Task InvalidDate_ReflectsForWeekAndYearDay(char instruction)
    {
        var fp = new DateFingerprint();
        var ctx = new TestContext();
        PushDate(ctx, 2023, 2, 29);

        await (await Instruction(fp, instruction))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    [Arguments(0)]
    [Arguments(10000)]
    public async Task Instruction_T_InvalidYear_Reflects(int year)
    {
        var fp = new DateFingerprint();
        var ctx = new TestContext();
        ctx.Push(year);
        ctx.Push(0);

        await (await Instruction(fp, 'T'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

}
