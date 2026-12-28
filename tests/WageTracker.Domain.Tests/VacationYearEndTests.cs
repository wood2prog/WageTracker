using WageTracker.Domain.Common;
using WageTracker.Domain.Employees;
using WageTracker.Domain.Payroll;
using WageTracker.Domain.TimeOff;
using static WageTracker.Domain.Tests.TestData;

namespace WageTracker.Domain.Tests;

public class VacationYearEndTests
{
    /// <summary>Sunday, December 27, 2026 through Saturday, January 2, 2027.</summary>
    private static readonly PayPeriod LastPeriod = Settings().PeriodContaining(new DateOnly(2026, 12, 31));

    private static PayStatement Close(Employee employee, UnusedVacation choice, int carriedIn = 0, int used = 3)
    {
        var settings = Settings();
        settings.SetUnusedVacation(choice);
        var daysOff = Enumerable.Range(1, used).Select(m => DayOff(employee, new DateOnly(2026, m, 10), settings.VacationType)).ToList();
        return PayStatement.Calculate(employee, LastPeriod, settings, new PayInputs([], [], daysOff, null, carriedIn));
    }

    [Theory]
    [InlineData(UnusedVacation.PaidOut, 9, 0, 0)]
    [InlineData(UnusedVacation.CarriedOver, 0, 9, 0)]
    [InlineData(UnusedVacation.Expires, 0, 0, 9)]
    public void Days_left_follow_the_setting(UnusedVacation choice, int paid, int carried, int expired)
    {
        var statement = Close(Hourly(vacationDays: 10), choice, carriedIn: 2);

        Assert.Equal((paid, carried, expired),
            (statement.VacationDaysPaidOut, statement.VacationDaysCarriedOver, statement.VacationDaysExpired));
    }

    [Theory]
    [InlineData(UnusedVacation.PaidOut)]
    [InlineData(UnusedVacation.CarriedOver)]
    [InlineData(UnusedVacation.Expires)]
    public void Someone_who_leaves_on_December_31_is_paid_for_every_day(UnusedVacation choice)
    {
        var statement = Close(Hourly(vacationDays: 10, ended: new DateOnly(2026, 12, 31)), choice);

        Assert.Equal((7, 0, 0), (statement.VacationDaysPaidOut, statement.VacationDaysCarriedOver, statement.VacationDaysExpired));
    }

    [Theory]
    [InlineData(UnusedVacation.PaidOut, 17, 0)]
    [InlineData(UnusedVacation.CarriedOver, 17, 0)]
    [InlineData(UnusedVacation.Expires, 10, 7)]
    public void Someone_who_leaves_just_after_new_year_is_paid_for_the_new_years_days_too(UnusedVacation choice, int paid, int expired)
    {
        var statement = Close(Hourly(vacationDays: 10, ended: new DateOnly(2027, 1, 1)), choice);

        Assert.Equal((paid, 0, expired), (statement.VacationDaysPaidOut, statement.VacationDaysCarriedOver, statement.VacationDaysExpired));
    }

    [Fact]
    public void Days_carried_in_can_be_booked()
    {
        var settings = Settings();
        var employee = Hourly(vacationDays: 1);
        var first = employee.BookTimeOff(new DateOnly(2026, 3, 2), settings.VacationType, [], settings.Holidays);

        Assert.Throws<DomainException>(() => employee.BookTimeOff(new DateOnly(2026, 3, 3), settings.VacationType, [first], settings.Holidays));
        employee.BookTimeOff(new DateOnly(2026, 3, 3), settings.VacationType, [first], settings.Holidays, vacationCarriedIn: 1);
    }
}
