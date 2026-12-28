using WageTracker.Application.Abstractions;
using WageTracker.Application.Common;
using WageTracker.Domain.Employees;
using WageTracker.Domain.Payroll;
using WageTracker.Domain.TimeOff;

namespace WageTracker.Application.TimeOff;

internal static class VacationCarry
{
    /// <summary>
    /// The vacation days an employee brings into <paramref name="year"/>. They are stored on their statement for the pay period
    /// with the December 31 before. While that period is still open, they are what is left so far. Before the first approved
    /// period nothing is carried, since the days used then may not have been entered.
    /// </summary>
    public static async Task<int> DaysCarriedIntoAsync(
        this IPayrollRunRepository runs, int year, Employee employee, PayrollSettings settings, ITimeOffRepository timeOff)
    {
        var yearEnd = new DateOnly(year - 1, 12, 31);
        if (await runs.LockedThroughAsync() is not { } lockedThrough || !employee.IsEmployedOn(yearEnd))
            return 0;
        if (yearEnd <= lockedThrough)
            return (await runs.GetContainingAsync(yearEnd))?.StatementFor(employee.Id)?.VacationDaysCarriedOver ?? 0;

        var period = settings.PeriodContaining(yearEnd);
        if (settings.UnusedVacation != UnusedVacation.CarriedOver || !employee.AsOf(period.Start).GetsCompensatedTimeOff
            || (employee.EndDate is { } lastDay && period.Contains(lastDay)))
            return 0;
        var daysOff = await timeOff.ListForEmployeeAsync(employee.Id, new DateOnly(year - 1, 1, 1), yearEnd);
        return employee.VacationBalance(year - 1, settings.VacationType, daysOff,
            await runs.DaysCarriedIntoAsync(year - 1, employee, settings, timeOff)).Remaining;
    }
}
