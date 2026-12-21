namespace Esolang.Funge.Fingerprints.Date;

/// <summary>
/// Provides the standard Funge-98 <c>DATE</c> fingerprint (handprint <c>0x44415445</c>).
/// </summary>
public sealed partial class DateFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"DATE"</c>.
    /// </summary>
    public const string NAME = "DATE";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    // A date is three cells: year (lower), month, day (upper), so the pop
    // order is day, month, year.
    [FingerprintInstruction('A', Effects = FingerprintEffects.MayReflect, Description = "Add a day offset to a calendar date.")]
    static void AddDays(int days, int day, int month, int year, IFungeExecutionContext ctx)
    {
        if (!IsValidDate(year, month, day))
        {
            ctx.Reflect();
            return;
        }

        var julianDay = ToJulianDayNumber(year, month, day);
        var resultingJulianDay = (long)julianDay + days;
        if (!TryPushDateFromJulianDay(ctx, resultingJulianDay))
            ctx.Reflect();
    }

    [FingerprintInstruction('C', Effects = FingerprintEffects.MayReflect, Description = "Convert a Julian day number to a calendar date.")]
    static void JulianDayToCalendarDate(int julianDay, IFungeExecutionContext ctx)
    {
        if (!TryPushDateFromJulianDay(ctx, julianDay))
            ctx.Reflect();
    }

    [FingerprintInstruction('D', Effects = FingerprintEffects.MayReflect, Description = "Push the number of days between two calendar dates.")]
    static void DaysBetweenDates(
        int day2, int month2, int year2,
        int day1, int month1, int year1,
        IFungeExecutionContext ctx)
    {
        if (!IsValidDate(year2, month2, day2))
        {
            // The pre-migration handler validated the first date popped
            // before popping the second date, so push the second date
            // back before reflecting to preserve the stack.
            PushDate(ctx, year1, month1, day1);
            ctx.Reflect();
            return;
        }

        if (!IsValidDate(year1, month1, day1))
        {
            ctx.Reflect();
            return;
        }

        ctx.Push(ToJulianDayNumber(year2, month2, day2) - ToJulianDayNumber(year1, month1, day1));
    }

    [FingerprintInstruction('J', Effects = FingerprintEffects.MayReflect, Description = "Convert a calendar date to a Julian day number.")]
    static void CalendarDateToJulianDay(int day, int month, int year, IFungeExecutionContext ctx)
    {
        if (!IsValidDate(year, month, day))
        {
            ctx.Reflect();
            return;
        }

        ctx.Push(ToJulianDayNumber(year, month, day));
    }

    [FingerprintInstruction('T', Effects = FingerprintEffects.MayReflect, Description = "Convert (year, day-of-year) to (year, month, day).")]
    static void YearDayOfYearToDate(int dayOfYear, int year, IFungeExecutionContext ctx)
    {
        if (!TryCreateDateFromDayOfYear(year, dayOfYear, out var month, out var day))
        {
            ctx.Reflect();
            return;
        }

        PushDate(ctx, year, month, day);
    }

    [FingerprintInstruction('W', Effects = FingerprintEffects.MayReflect, Description = "Push the day of week (0 = Monday).")]
    static void DayOfWeek(int day, int month, int year, IFungeExecutionContext ctx)
    {
        if (!IsValidDate(year, month, day))
        {
            ctx.Reflect();
            return;
        }

        var date = new DateTime(year, month, day, 12, 0, 0, DateTimeKind.Unspecified);
        ctx.Push(((int)date.DayOfWeek + 6) % 7);
    }

    [FingerprintInstruction('Y', Effects = FingerprintEffects.MayReflect, Description = "Push the zero-based day of year.")]
    static void DayOfYear(int day, int month, int year, IFungeExecutionContext ctx)
    {
        if (!IsValidDate(year, month, day))
        {
            ctx.Reflect();
            return;
        }

        var date = new DateTime(year, month, day, 12, 0, 0, DateTimeKind.Unspecified);
        ctx.Push(date.DayOfYear - 1);
    }

    static void PushDate(IFungeExecutionContext ctx, int year, int month, int day)
    {
        ctx.Push(year);
        ctx.Push(month);
        ctx.Push(day);
    }

    static bool TryPushDateFromJulianDay(IFungeExecutionContext ctx, long julianDay)
    {
        if (!TryFromJulianDayNumber(julianDay, out var year, out var month, out var day))
            return false;

        PushDate(ctx, year, month, day);
        return true;
    }

    static bool IsValidDate(int year, int month, int day)
    {
        if (year is < 1 or > 9999 || month is < 1 or > 12)
            return false;

        var daysInMonth = DateTime.DaysInMonth(year, month);
        return day >= 1 && day <= daysInMonth;
    }

    static bool TryCreateDateFromDayOfYear(int year, int dayOfYear, out int month, out int day)
    {
        month = 0;
        day = 0;

        if (year is < 1 or > 9999)
            return false;

        var daysInYear = DateTime.IsLeapYear(year) ? 366 : 365;
        if (dayOfYear < 0 || dayOfYear >= daysInYear)
            return false;

        var date = new DateTime(year, 1, 1, 12, 0, 0, DateTimeKind.Unspecified).AddDays(dayOfYear);
        month = date.Month;
        day = date.Day;
        return true;
    }

    static int ToJulianDayNumber(int year, int month, int day)
    {
        var a = (14 - month) / 12;
        var y = year + 4800 - a;
        var m = month + 12 * a - 3;
        return day + (153 * m + 2) / 5 + 365 * y + y / 4 - y / 100 + y / 400 - 32045;
    }

    static bool TryFromJulianDayNumber(long julianDay, out int year, out int month, out int day)
    {
        year = 0;
        month = 0;
        day = 0;

        if (julianDay is <= 0 or > int.MaxValue)
            return false;

        var l = julianDay + 68569;
        var n = 4 * l / 146097;
        l -= (146097 * n + 3) / 4;
        var i = 4000 * (l + 1) / 1461001;
        l = l - 1461 * i / 4 + 31;
        var j = 80 * l / 2447;
        day = (int)(l - 2447 * j / 80);
        l = j / 11;
        month = (int)(j + 2 - 12 * l);
        year = (int)(100 * (n - 49) + i + l);

        return IsValidDate(year, month, day) && ToJulianDayNumber(year, month, day) == (int)julianDay;
    }
}
