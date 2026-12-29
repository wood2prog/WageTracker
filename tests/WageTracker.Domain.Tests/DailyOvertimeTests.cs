using WageTracker.Domain.Common;
using WageTracker.Domain.Employees;
using WageTracker.Domain.Payroll;
using WageTracker.Domain.TimeTracking;
using static WageTracker.Domain.Tests.TestData;

namespace WageTracker.Domain.Tests;

public class DailyOvertimeTests
{
    private static PayStatement Calculate(Employee employee, decimal? daily, IReadOnlyList<TimeEntry> entries,
        IReadOnlyList<WeeklyHours>? totals = null)
    {
        var settings = Settings();
        settings.SetDailyOvertimeThresholdHours(daily);
        return PayStatement.Calculate(employee, settings.Schedule.PeriodContaining(Sunday), settings, new PayInputs(entries, totals ?? [], [], null, 0));
    }

    /// <summary>Shifts on Monday, Tuesday, and so on, of the given hours.</summary>
    private static List<TimeEntry> Days(Employee e, params int[] hours) => hours.Select((h, i) => Shift(e, Sunday.AddDays(i + 1), h)).ToList();

    [Fact]
    public void It_is_off_unless_it_is_set()
    {
        Assert.Null(Settings().DailyOvertimeThresholdHours);
        var ada = Hourly();
        Assert.Equal(0m, Calculate(ada, null, Days(ada, 12, 12)).OvertimeHours);
    }

    [Fact]
    public void Long_days_earn_overtime_in_a_short_week()
    {
        var ada = Hourly();

        var statement = Calculate(ada, 8m, Days(ada, 12, 10, 6)); // 4 + 2 over

        Assert.Equal(6m, statement.OvertimeHours);
        Assert.Equal(22m * 20m, statement.BasePay);
        Assert.Equal(6m * 30m, statement.OvertimePay);
    }

    [Theory]
    [InlineData(new[] { 10, 10, 10, 10, 10 }, 10)] // 10 by the day and 10 by the week are the same hours
    [InlineData(new[] { 12, 12, 8, 8, 8 }, 8)] // 8 by the day leave 40 regular
    [InlineData(new[] { 12, 4, 12, 4, 12 }, 12)] // 12 by the day, 4 by the week
    [InlineData(new[] { 9, 8, 8, 8, 8, 8 }, 9)] // 1 by the day, 9 by the week
    public void No_hour_is_overtime_twice(int[] days, int overtime)
    {
        var ada = Hourly();

        Assert.Equal(overtime, Calculate(ada, 8m, Days(ada, days)).OvertimeHours);
    }

    [Fact]
    public void Two_shifts_in_a_day_count_together_and_a_night_shift_is_split_at_midnight()
    {
        var ada = Hourly();

        Assert.Equal(2m, Calculate(ada, 8m, [Shift(ada, Sunday.AddDays(1), 5m, 6), Shift(ada, Sunday.AddDays(1), 5m, 14)]).OvertimeHours);
        Assert.Equal(0m, Calculate(ada, 8m, [Shift(ada, Sunday.AddDays(1), 12m, 18)]).OvertimeHours);
    }

    [Fact]
    public void Weekly_totals_and_days_off_have_no_long_days()
    {
        var ada = Hourly();

        Assert.Equal(0m, Calculate(ada, 8m, [], [new WeeklyHours(ada.Id, new(Sunday), 36m)]).OvertimeHours);
        var settings = Settings();
        settings.SetDailyOvertimeThresholdHours(8m);
        var off = DayOff(ada, Sunday.AddDays(3), settings.VacationType); // 10 hours
        Assert.Equal(0m, PayStatement.Calculate(ada, settings.Schedule.PeriodContaining(Sunday), settings, new PayInputs([], [], [off], null, 0)).OvertimeHours);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(24)]
    [InlineData(8.123)]
    public void The_hours_must_make_sense(double hours) =>
        Assert.Throws<DomainException>(() => Settings().SetDailyOvertimeThresholdHours((decimal)hours));
}
