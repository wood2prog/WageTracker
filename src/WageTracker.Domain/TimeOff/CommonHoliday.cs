namespace WageTracker.Domain.TimeOff;

/// <summary>A widely observed US holiday, offered as a starting point for the company's calendar.</summary>
/// <param name="IsUsual">Whether most companies give it as a paid day off.</param>
public sealed record CommonHoliday(string Name, HolidayRule Rule, bool IsUsual)
{
    /// <summary>In calendar order.</summary>
    /// <remarks>
    /// The day after Thanksgiving is left out because no <see cref="HolidayRule"/> gives it: when November starts on a
    /// Friday, it is the fifth Friday, not the fourth.
    /// </remarks>
    public static IReadOnlyList<CommonHoliday> All { get; } =
    [
        new("New Year's Day", HolidayRule.Fixed(1, 1), true),
        new("Martin Luther King Jr. Day", HolidayRule.NthWeekday(1, DayOfWeek.Monday, 3), false),
        new("Presidents' Day", HolidayRule.NthWeekday(2, DayOfWeek.Monday, 3), false),
        new("Memorial Day", HolidayRule.LastWeekday(5, DayOfWeek.Monday), true),
        new("Juneteenth", HolidayRule.Fixed(6, 19), false),
        new("Independence Day", HolidayRule.Fixed(7, 4), true),
        new("Labor Day", HolidayRule.NthWeekday(9, DayOfWeek.Monday, 1), true),
        new("Columbus Day", HolidayRule.NthWeekday(10, DayOfWeek.Monday, 2), false),
        new("Veterans Day", HolidayRule.Fixed(11, 11), false),
        new("Thanksgiving", HolidayRule.NthWeekday(11, DayOfWeek.Thursday, 4), true),
        new("Christmas Eve", HolidayRule.Fixed(12, 24), false),
        new("Christmas Day", HolidayRule.Fixed(12, 25), true),
        new("New Year's Eve", HolidayRule.Fixed(12, 31), false),
    ];

    /// <summary>The holiday's first date on or after <paramref name="from"/>.</summary>
    public DateOnly NextFrom(DateOnly from)
    {
        var date = Rule.DateIn(from.Year);
        return date >= from ? date : Rule.DateIn(from.Year + 1);
    }
}
