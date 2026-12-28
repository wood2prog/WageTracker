using WageTracker.Application.Payroll;
using WageTracker.Domain.Common;
using WageTracker.Domain.TimeOff;

namespace WageTracker.Application.Tests;

public class VacationCarryTests
{
    /// <summary>Two weeks before the pay period with December 31, 2026.</summary>
    private static readonly DateOnly December13 = new(2026, 12, 13);

    private static async Task<(TestApp App, Guid Ada)> StartAsync()
    {
        var app = new TestApp(new DateTime(2027, 1, 4, 9, 0, 0));
        app.CurrentSettings.SetUnusedVacation(UnusedVacation.CarriedOver);
        var ada = await app.AddHourlyAsync(); // 10 days a year
        await app.WorkWeekAsync(ada.Id, 8m, December13);
        return (app, ada.Id);
    }

    private static Task<TimeOff.TimeOffDto> BookAsync(TestApp app, Guid id, DateOnly date) =>
        app.TimeOffService.BookAsync(id, date, app.CurrentSettings.VacationType.Id);

    [Fact]
    public async Task Days_carry_into_the_next_year_and_reopening_takes_them_back()
    {
        var (app, ada) = await StartAsync();
        Assert.Equal(0, (await app.EmployeeService.GetVacationBalanceAsync(ada, 2027)).CarriedIn); // nothing approved yet

        await app.PayrollService.FinalizeAsync(December13);
        await BookAsync(app, ada, new DateOnly(2026, 12, 21));
        Assert.Equal(9, (await app.EmployeeService.GetVacationBalanceAsync(ada, 2027)).CarriedIn); // what is left so far

        await app.PayrollService.FinalizeAsync(December13.AddDays(7));
        var check = Assert.Single(await app.PayrollService.CheckAsync(new DateOnly(2026, 12, 31)), c => c.Kind == PayrollCheckKind.VacationYearEnd);
        Assert.Equal("Ada Lovelace will carry 9 unused vacation days into the new year.", check.Message);

        await app.PayrollService.FinalizeAsync(new DateOnly(2026, 12, 31));
        app.CurrentSettings.SetUnusedVacation(UnusedVacation.Expires); // what was approved stays
        var balance = await app.EmployeeService.GetVacationBalanceAsync(ada, 2027);
        Assert.Equal((9, 19), (balance.CarriedIn, balance.Remaining));

        await app.PayrollService.ReopenAsync(new DateOnly(2026, 12, 31), "Wrong setting");
        Assert.Equal(0, (await app.EmployeeService.GetVacationBalanceAsync(ada, 2027)).CarriedIn);
    }

    [Fact]
    public async Task A_day_already_booked_next_year_cannot_be_used_this_year()
    {
        var (app, ada) = await StartAsync();
        await app.PayrollService.FinalizeAsync(December13);
        for (var i = 0; i < 20; i++)
            await BookAsync(app, ada, new DateOnly(2027, 3, 1).AddDays(i));

        await Assert.ThrowsAsync<DomainException>(() => BookAsync(app, ada, new DateOnly(2027, 5, 3)));
        await Assert.ThrowsAsync<DomainException>(() => BookAsync(app, ada, new DateOnly(2026, 12, 21)));
        Assert.Equal(0, (await app.EmployeeService.GetVacationBalanceAsync(ada, 2026)).Used);
    }
}
