using WageTracker.Application.Abstractions;
using WageTracker.Application.Common;
using WageTracker.Application.Settings;
using WageTracker.Domain.Common;
using WageTracker.Domain.Employees;
using WageTracker.Domain.Payroll;
using WageTracker.Domain.TimeOff;

namespace WageTracker.Application.TimeOff;

/// <param name="Hours">What the day is worth for this employee under the current settings.</param>
public sealed record TimeOffDto(Guid Id, Guid EmployeeId, DateOnly Date, Guid TimeOffTypeId, string TypeName, decimal Hours)
{
    internal static TimeOffDto From(CompensatedTimeOff t, Employee employee, PayrollSettings settings)
    {
        var type = settings.GetTimeOffType(t.TimeOffTypeId);
        return new(t.Id, t.EmployeeId, t.Date, type.Id, type.Name, employee.ResolveTimeOffHours(type));
    }
}

public sealed class TimeOffService(
    ITimeOffRepository timeOff,
    IEmployeeRepository employees,
    IPayrollSettingsRepository settings,
    IPayrollRunRepository runs)
{
    /// <summary>The employee's booked days off from <paramref name="from"/> through <paramref name="to"/>. Company holidays are listed by <see cref="Settings.HolidayService"/>.</summary>
    public async Task<IReadOnlyList<TimeOffDto>> ListAsync(Guid employeeId, DateOnly from, DateOnly to)
    {
        var employee = await employees.RequireAsync(employeeId);
        var current = await settings.RequireAsync();
        return (await timeOff.ListForEmployeeAsync(employeeId, from, to))
            .OrderBy(t => t.Date)
            .Select(t => TimeOffDto.From(t, employee, current))
            .ToList();
    }

    /// <summary>
    /// The types the employee can book on some day from <paramref name="from"/> through <paramref name="to"/>. There are none if
    /// they don't get paid time off then. Holidays come from the company calendar, so that type is never booked.
    /// </summary>
    public async Task<IReadOnlyList<TimeOffTypeDto>> ListBookableTypesAsync(Guid employeeId, DateOnly from, DateOnly to)
    {
        var employee = await employees.RequireAsync(employeeId);
        if (!employee.AsOf(from).GetsCompensatedTimeOff && !employee.AsOf(to).GetsCompensatedTimeOff)
            return [];
        return (await settings.RequireAsync()).TimeOffTypes
            .Where(t => t is { IsHoliday: false, IsArchived: false })
            .Select(TimeOffTypeDto.From)
            .ToList();
    }

    public async Task<TimeOffDto> BookAsync(Guid employeeId, DateOnly date, Guid timeOffTypeId)
    {
        var employee = await employees.RequireAsync(employeeId);
        var current = await settings.RequireAsync();
        await runs.EnsureCanChangeAsync(date);

        var sameYear = await timeOff.ListForEmployeeAsync(employeeId, new DateOnly(date.Year, 1, 1), new DateOnly(date.Year, 12, 31));
        var carriedIn = await runs.DaysCarriedIntoAsync(date.Year, employee, current, timeOff);
        var booked = employee.BookTimeOff(date, current.GetTimeOffType(timeOffTypeId), sameYear, current.Holidays, carriedIn);
        await EnsureNextYearIsCoveredAsync(employee, current, booked);

        await timeOff.AddAsync(booked);
        return TimeOffDto.From(booked, employee, current);
    }

    /// <summary>Refuses a vacation day that was going to be carried over and is already booked next year.</summary>
    private async Task EnsureNextYearIsCoveredAsync(Employee employee, PayrollSettings current, CompensatedTimeOff booked)
    {
        var nextYear = booked.Date.Year + 1;
        if (booked.TimeOffTypeId != current.VacationType.Id || current.UnusedVacation != UnusedVacation.CarriedOver)
            return;
        var carried = await runs.DaysCarriedIntoAsync(nextYear, employee, current, timeOff);
        var nextYearsDays = await timeOff.ListForEmployeeAsync(employee.Id, new DateOnly(nextYear, 1, 1), new DateOnly(nextYear, 12, 31));
        if (carried > 0 && employee.VacationBalance(nextYear, current.VacationType, nextYearsDays, carried).Remaining == 0)
            throw new DomainException($"{employee.FullName} has already booked every vacation day they can carry into {nextYear}. " +
                "Cancel one of those first.");
    }

    public async Task CancelAsync(Guid id)
    {
        var day = await timeOff.GetAsync(id) ?? throw new NotFoundException("That day off no longer exists.");
        await runs.EnsureCanChangeAsync(day.Date);
        await timeOff.RemoveAsync(id);
    }
}
