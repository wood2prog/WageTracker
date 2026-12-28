using WageTracker.Application.Abstractions;
using WageTracker.Application.Common;
using WageTracker.Application.TimeOff;
using WageTracker.Domain.Common;
using WageTracker.Domain.Employees;
using WageTracker.Domain.Payroll;

namespace WageTracker.Application.Employees;

public sealed class EmployeeService(
    IEmployeeRepository employees,
    ITimeEntryRepository timeEntries,
    IWeeklyHoursRepository weeklyTotals,
    ITimeOffRepository timeOff,
    IPayrollSettingsRepository settings,
    IPayrollRunRepository runs,
    IClock clock)
{
    private const int MaxPayStarts = 14;

    public async Task<IReadOnlyList<EmployeeDto>> ListAsync() =>
        (await employees.ListAsync())
            .OrderBy(e => e.LastName).ThenBy(e => e.FirstName)
            .Select(EmployeeDto.From)
            .ToList();

    public async Task<EmployeeDto> GetAsync(Guid id) => EmployeeDto.From(await employees.RequireAsync(id));

    public async Task<EmployeeDto> CreateAsync(EmployeeInput input)
    {
        var employee = Employee.Hire(
            input.FirstName,
            input.LastName,
            input.BirthDate,
            input.HireDate,
            input.EndDate,
            input.ToPayTerms(),
            input.VacationDaysPermitted,
            input.TimeRecording);
        if (input.EndDate is { } lastDay)
            EnsureCanBeSettled(lastDay, await runs.LockedThroughAsync());
        await employees.AddAsync(employee);
        return EmployeeDto.From(employee);
    }

    public async Task<EmployeeDto> UpdateAsync(Guid id, EmployeeInput input)
    {
        var employee = await employees.RequireAsync(id);
        await EnsureDatesCanChangeAsync(employee, input.HireDate, input.EndDate);
        var terms = input.ToPayTerms();
        var payStartsOn = terms == employee.PayTerms ? (DateOnly?)null : await RequirePayStartAsync(employee, input, terms);

        employee.Rename(input.FirstName, input.LastName);
        employee.ChangeEmploymentDates(input.HireDate, input.EndDate);
        employee.ChangeBirthDate(input.BirthDate);
        if (payStartsOn is { } start)
            employee.ChangePayTerms(terms, start);
        employee.SetVacationDaysPermitted(input.VacationDaysPermitted);
        employee.ChangeTimeRecording(input.TimeRecording);
        await employees.UpdateAsync(employee);
        return EmployeeDto.From(employee);
    }

    /// <summary>
    /// Deletes an employee added by mistake. Anyone with hours, days off, or finalized pay is refused, since those records
    /// have to stay; someone who has left gets a last day instead.
    /// </summary>
    public async Task DeleteAsync(Guid id)
    {
        var employee = await employees.RequireAsync(id);
        if (await runs.HasStatementForAsync(id))
            throw new DomainException(
                $"{employee.FullName} is in an approved pay period, so their record has to be kept. " +
                "If they have left, edit them and set their last day.");
        if (await HasTimeAsync(id, DateOnly.MinValue, DateOnly.MaxValue))
            throw new DomainException(
                $"{employee.FullName} has hours or days off. If they have left, edit them and set their last day. " +
                "If they were added by mistake, remove the hours and days off first.");
        await employees.RemoveAsync(id);
    }

    /// <summary>The days a change to the employee's pay can start, for the user to choose from.</summary>
    public async Task<PayStartsDto> ListPayStartsAsync(Guid id)
    {
        var employee = await employees.RequireAsync(id);
        var current = await settings.RequireAsync();
        var lockedThrough = await runs.LockedThroughAsync();

        var thisPeriod = current.PeriodContaining(clock.Today);
        var starts = new List<DateOnly>();
        var period = current.PeriodContaining(thisPeriod.End.AddDays(1));
        while (starts.Count < MaxPayStarts)
        {
            starts.Add(period.Start);
            var dayBefore = period.Start.AddDays(-1);
            if (dayBefore <= lockedThrough || dayBefore < current.ScheduleEffectiveFrom || dayBefore < employee.HireDate)
                break;
            period = current.PeriodContaining(dayBefore);
        }
        // Always offer correcting pay that was entered wrong from the start.
        if (lockedThrough is null && employee.HireDate < starts[^1])
            starts.Add(employee.HireDate);
        return new PayStartsDto(starts, starts.Contains(thisPeriod.Start) ? thisPeriod.Start : starts[0]);
    }

    /// <summary>
    /// Refuses employment dates that would leave something unpaid. A leaver's unused vacation and deferred overtime are paid
    /// in the period with their last day, so that period can't be finalized already, and time outside their employment isn't paid.
    /// </summary>
    private async Task EnsureDatesCanChangeAsync(Employee employee, DateOnly hireDate, DateOnly? endDate)
    {
        var lockedThrough = await runs.LockedThroughAsync();
        if (endDate != employee.EndDate)
        {
            if (employee.EndDate <= lockedThrough)
                throw new DomainException(
                    $"{employee.FullName}'s last day is in an approved pay period, and their final pay was figured from it. " +
                    "If they have come back, add them again with their new hire date.");
            if (endDate is { } lastDay)
            {
                EnsureCanBeSettled(lastDay, lockedThrough);
                if (await HasTimeAsync(employee.Id, lastDay.AddDays(1), DateOnly.MaxValue))
                    throw new DomainException(
                        $"{employee.FullName} has hours or days off after {lastDay:MMM d, yyyy}, which would not be paid. " +
                        "Remove them first, or choose a later last day.");
            }
        }
        if (hireDate > employee.HireDate
            && await HasTimeAsync(employee.Id, lockedThrough?.AddDays(1) ?? DateOnly.MinValue, hireDate.AddDays(-1)))
            throw new DomainException(
                $"{employee.FullName} has hours or days off before {hireDate:MMM d, yyyy}, which would not be paid. " +
                "Remove them first, or choose an earlier hire date.");
    }

    private static void EnsureCanBeSettled(DateOnly lastDay, DateOnly? lockedThrough)
    {
        if (lastDay <= lockedThrough)
            throw new DomainException(
                $"The pay period with {lastDay:MMM d, yyyy} is already approved, so final pay such as unused vacation could not be paid. " +
                "Reopen that period under Past pay periods if it is the latest one, " +
                $"or choose a last day of {lockedThrough.Value.AddDays(1):MMM d, yyyy} or later.");
    }

    /// <summary>Whether the employee has hours or days off dated from <paramref name="from"/> through <paramref name="to"/>.</summary>
    private async Task<bool> HasTimeAsync(Guid id, DateOnly from, DateOnly to)
    {
        if (to < from)
            return false;
        var end = to == DateOnly.MaxValue ? DateTime.MaxValue : to.AddDays(1).ToDateTime(TimeOnly.MinValue);
        return (await timeEntries.ListForEmployeeAsync(id, from.ToDateTime(TimeOnly.MinValue), end)).Count > 0
            || (await weeklyTotals.ListForEmployeeAsync(id, from, to)).Any(w => w.Week.End <= to)
            || (await timeOff.ListForEmployeeAsync(id, from, to)).Count > 0;
    }

    /// <summary>The day the pay change in <paramref name="input"/> starts, after checking that it can.</summary>
    private async Task<DateOnly> RequirePayStartAsync(Employee employee, EmployeeInput input, PayTerms terms)
    {
        var current = await settings.RequireAsync();
        var start = input.PayStartsOn ?? current.PeriodContaining(clock.Today).Start;
        if (await runs.LockedThroughAsync() is { } lockedThrough && start <= lockedThrough)
            throw new DomainException(
                $"The pay period with {start:MMM d, yyyy} is already approved. The new pay can start {lockedThrough.AddDays(1):MMM d, yyyy} or later.");
        if (start > input.HireDate && current.PeriodContaining(start) is var period && period.Start != start)
            throw new DomainException(
                $"New pay starts with a pay period. Choose {period.Start:MMM d, yyyy} or {period.End.AddDays(1):MMM d, yyyy}.");
        if (terms.EmploymentType != EmploymentType.FullTime
            && (await timeOff.ListForEmployeeAsync(employee.Id, start, DateOnly.MaxValue)).Count > 0)
            throw new DomainException(
                $"{employee.FullName} has days off booked on or after {start:MMM d, yyyy}. Part-time employees don't get paid time off, so cancel them first.");
        return start;
    }

    /// <summary>Sets the employee's own hours for a time-off type, or clears it when <paramref name="hoursPerDay"/> is null.</summary>
    public async Task<EmployeeDto> SetTimeOffHoursAsync(Guid employeeId, Guid timeOffTypeId, decimal? hoursPerDay)
    {
        var employee = await employees.RequireAsync(employeeId);
        var type = (await settings.RequireAsync()).GetTimeOffType(timeOffTypeId);

        if (hoursPerDay is { } hours)
            employee.TimeOffHours.Set(type.Id, hours);
        else
            employee.TimeOffHours.Clear(type.Id);

        await employees.UpdateAsync(employee);
        return EmployeeDto.From(employee);
    }

    public async Task<VacationBalanceDto> GetVacationBalanceAsync(Guid employeeId, int year)
    {
        var employee = await employees.RequireAsync(employeeId);
        var current = await settings.RequireAsync();
        var days = await timeOff.ListForEmployeeAsync(employeeId, new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));
        return VacationBalanceDto.From(employeeId, employee.VacationBalance(year, current.VacationType, days,
            await runs.DaysCarriedIntoAsync(year, employee, current, timeOff)));
    }
}
