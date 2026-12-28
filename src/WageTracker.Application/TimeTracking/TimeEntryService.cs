using WageTracker.Application.Abstractions;
using WageTracker.Application.Common;
using WageTracker.Domain.Calendar;
using WageTracker.Domain.Common;
using WageTracker.Domain.Employees;
using WageTracker.Domain.TimeTracking;

namespace WageTracker.Application.TimeTracking;

/// <summary>Hours worked, entered as time entries each day or as one total per week, depending on the employee.</summary>
public sealed class TimeEntryService(
    ITimeEntryRepository entries,
    IWeeklyHoursRepository weeklyTotals,
    IEmployeeRepository employees,
    ITimeOffRepository timeOff,
    IPayrollSettingsRepository settings,
    IPayrollRunRepository runs,
    IClock clock)
{
    /// <summary>The employee's entries that overlap <paramref name="from"/> through <paramref name="to"/>, oldest first.</summary>
    public async Task<IReadOnlyList<TimeEntryDto>> ListAsync(Guid employeeId, DateOnly from, DateOnly to) =>
        (await entries.ListForEmployeeAsync(employeeId, from.ToDateTime(TimeOnly.MinValue), to.AddDays(1).ToDateTime(TimeOnly.MinValue)))
            .OrderBy(e => e.Start)
            .Select(TimeEntryDto.From)
            .ToList();

    /// <summary>
    /// Hours the employee worked from <paramref name="from"/> through <paramref name="to"/>. An entry that crosses either
    /// edge counts only its part inside. A weekly total counts when its week starts within the dates.
    /// </summary>
    public async Task<decimal> HoursWorkedAsync(Guid employeeId, DateOnly from, DateOnly to)
    {
        var start = from.ToDateTime(TimeOnly.MinValue);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
        return (await entries.ListForEmployeeAsync(employeeId, start, end)).Sum(e => e.HoursWithin(start, end))
            + (await weeklyTotals.ListForEmployeeAsync(employeeId, from, to)).Sum(w => w.Hours);
    }

    /// <summary>The employee's total for the week starting <paramref name="weekStart"/>, or null if none was entered.</summary>
    public async Task<WeeklyHoursDto?> GetWeeklyHoursAsync(Guid employeeId, DateOnly weekStart) =>
        await weeklyTotals.GetAsync(employeeId, new WorkWeek(weekStart).Start) is { } total ? WeeklyHoursDto.From(total) : null;

    /// <summary>Enters the employee's total for the week starting <paramref name="weekStart"/>, replacing any earlier total.</summary>
    public async Task<WeeklyHoursDto> SetWeeklyHoursAsync(Guid employeeId, DateOnly weekStart, decimal hours)
    {
        var week = new WorkWeek(weekStart);
        var employee = await employees.RequireAsync(employeeId);
        await runs.EnsureCanBePaidAsync(week.StartsAt, week.EndsAt);

        var entriesInWeek = await entries.ListForEmployeeAsync(employeeId, week.StartsAt, week.EndsAt);
        var total = WeeklyHours.Record(employee, week, hours, entriesInWeek, clock.Today);

        await weeklyTotals.SaveAsync(total);
        return WeeklyHoursDto.From(total);
    }

    public async Task ClearWeeklyHoursAsync(Guid employeeId, DateOnly weekStart)
    {
        var week = new WorkWeek(weekStart);
        await runs.EnsureCanChangeAsync(week.StartsAt, week.EndsAt);
        await weeklyTotals.RemoveAsync(employeeId, week.Start);
    }

    /// <param name="breakMinutes">Unpaid break time during the entry.</param>
    public async Task<TimeEntryDto> RecordAsync(Guid employeeId, DateTime start, DateTime end, int breakMinutes = 0)
    {
        var employee = await employees.RequireAsync(employeeId);
        await runs.EnsureCanBePaidAsync(start, end);

        var neighbors = await entries.ListForEmployeeAsync(employeeId, start, end);
        var entry = TimeEntry.Record(employee, start, end, breakMinutes, neighbors, await WeeklyTotalsAroundAsync(employeeId, start, end), clock.Now);

        await entries.AddAsync(entry);
        return TimeEntryDto.From(entry);
    }

    public async Task<TimeEntryDto> RescheduleAsync(Guid id, DateTime start, DateTime end, int breakMinutes = 0)
    {
        var entry = await RequireAsync(id);
        var employee = await employees.RequireAsync(entry.EmployeeId);
        await runs.EnsureCanChangeAsync(entry.Start, entry.End);
        await runs.EnsureCanBePaidAsync(start, end);

        var neighbors = await entries.ListForEmployeeAsync(entry.EmployeeId, start, end);
        entry.Reschedule(employee, start, end, breakMinutes, neighbors, await WeeklyTotalsAroundAsync(entry.EmployeeId, start, end), clock.Now);

        await entries.UpdateAsync(entry);
        return TimeEntryDto.From(entry);
    }

    public async Task DeleteAsync(Guid id)
    {
        var entry = await RequireAsync(id);
        await runs.EnsureCanChangeAsync(entry.Start, entry.End);
        await entries.RemoveAsync(id);
    }

    /// <summary>The days of a week with the employee's shifts, for entering a whole week at once.</summary>
    public async Task<IReadOnlyList<ShiftDayDto>> ListDaysAsync(Guid employeeId, DateOnly weekStart)
    {
        var week = new WorkWeek(weekStart);
        var employee = await employees.RequireAsync(employeeId);
        var shifts = await ListAsync(employeeId, week.Start, week.End);
        var isLocked = (await runs.ListLockedPeriodsAsync(week.Start, week.End)).Count > 0;
        var daysOff = await DaysOffAsync(employee, week);

        var days = new List<ShiftDayDto>();
        // A shift from the Saturday before that ran past midnight counts partly toward this week, but is changed in its own.
        if (shifts.Where(s => s.Start < week.StartsAt).ToList() is { Count: > 0 } earlier)
            days.Add(new ShiftDayDto(week.Start.AddDays(-1), CanAdd: false, CanChange: false, "started last week", earlier));
        for (var i = 0; i < 7; i++)
        {
            var date = week.Start.AddDays(i);
            var canAdd = !isLocked && employee.TimeRecording == TimeRecording.Daily && date <= clock.Today && employee.IsEmployedOn(date);
            days.Add(new ShiftDayDto(date, canAdd, !isLocked,
                employee.IsEmployedOn(date) ? daysOff.GetValueOrDefault(date) : "not employed",
                shifts.Where(s => DateOnly.FromDateTime(s.Start) == date).ToList()));
        }
        return days;
    }

    /// <summary>
    /// A start and end to suggest for the employee's next shift in the week: the same times as their latest shift, on the first
    /// workday with none. One that would end later than now ends now instead, since a shift can't end in the future.
    /// </summary>
    public async Task<ShiftSuggestionDto> SuggestAsync(Guid employeeId, DateOnly weekStart)
    {
        var week = new WorkWeek(weekStart);
        var employee = await employees.RequireAsync(employeeId);
        if (week.Start > clock.Today)
            throw new DomainException("This week hasn't started yet, so there are no shifts to enter.");

        var all = await entries.ListForEmployeeAsync(employeeId, week.StartsAt.AddMonths(-3), week.EndsAt);
        var latest = all.MaxBy(e => e.Start);
        var (time, length, breakMinutes) = latest is null
            ? (new TimeOnly(8, 0), TimeSpan.FromHours(8), 0)
            : (TimeOnly.FromDateTime(latest.Start), latest.End - latest.Start, latest.BreakMinutes);
        var daysOff = await DaysOffAsync(employee, week);

        foreach (var day in new[] { 1, 2, 3, 4, 5, 6, 0 }.Select(i => week.Start.AddDays(i)))
        {
            var start = day.ToDateTime(time);
            if (start >= clock.Now || !employee.IsEmployedOn(day) || daysOff.ContainsKey(day)
                || all.Any(e => e.Start < start + length && day.ToDateTime(TimeOnly.MinValue) < e.End))
                continue;
            if (start + length <= clock.Now)
                return new ShiftSuggestionDto(start, start + length, breakMinutes);
            var now = clock.Now;
            var end = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute / 15 * 15, 0);
            if (end > start)
                return new ShiftSuggestionDto(start, end, 0);
        }

        // Every day has something, so suggest a second shift after the last one.
        var after = all.Where(e => e.Start >= week.StartsAt).Select(e => e.End).DefaultIfEmpty(week.StartsAt.Add(time.ToTimeSpan())).Max();
        return new ShiftSuggestionDto(after, after.AddHours(1), 0);
    }

    /// <summary>
    /// Copies the hours from the week before into a week that has none. Shifts on days off, on company holidays, that would end in
    /// the future, or that break another rule are left out, and the result says so.
    /// </summary>
    public async Task<CopiedWeekDto> CopyPreviousWeekAsync(Guid employeeId, DateOnly weekStart)
    {
        var week = new WorkWeek(weekStart);
        var employee = await employees.RequireAsync(employeeId);
        await runs.EnsureCanBePaidAsync(week.StartsAt, week.EndsAt);
        if (await HoursWorkedAsync(employeeId, week.Start, week.End) > 0)
            throw new DomainException($"{employee.FullName} already has hours for the week of {week}.");
        return await CopyAsync(employee, week)
            ?? throw new DomainException($"{employee.FullName} has no hours for the week before to copy.");
    }

    /// <summary>
    /// Copies the week before for everyone who has no hours yet in a week, as <see cref="CopyPreviousWeekAsync"/> does. People with
    /// nothing to copy are left out of the result.
    /// </summary>
    public async Task<IReadOnlyList<CopiedWeekDto>> CopyPreviousWeekForEveryoneAsync(DateOnly weekStart)
    {
        var week = new WorkWeek(weekStart);
        await runs.EnsureCanBePaidAsync(week.StartsAt, week.EndsAt);

        var copied = new List<CopiedWeekDto>();
        foreach (var employee in (await employees.ListAsync()).Where(e => e.IsEmployedDuring(week.Start, week.End)))
        {
            if (await HoursWorkedAsync(employee.Id, week.Start, week.End) == 0 && await CopyAsync(employee, week) is { } result)
                copied.Add(result);
        }
        return copied.OrderBy(c => c.EmployeeName).ToList();
    }

    /// <returns>Null if there was nothing to copy.</returns>
    private async Task<CopiedWeekDto?> CopyAsync(Employee employee, WorkWeek week)
    {
        var before = week.Previous();
        if (employee.TimeRecording == TimeRecording.Weekly)
        {
            if (await weeklyTotals.GetAsync(employee.Id, before.Start) is not { } total)
                return null;
            try
            {
                return new CopiedWeekDto(employee.FullName, (await SetWeeklyHoursAsync(employee.Id, week.Start, total.Hours)).Hours, []);
            }
            catch (DomainException ex)
            {
                return new CopiedWeekDto(employee.FullName, 0, [ex.Message]);
            }
        }

        var shifts = (await entries.ListForEmployeeAsync(employee.Id, before.StartsAt, before.EndsAt))
            .Where(e => e.Start >= before.StartsAt).OrderBy(e => e.Start).ToList();
        if (shifts.Count == 0)
            return null;

        var daysOff = await DaysOffAsync(employee, week);
        var (hours, skipped) = (0m, new List<string>());
        foreach (var shift in shifts)
        {
            var (start, end) = (shift.Start.AddDays(7), shift.End.AddDays(7));
            if (end > clock.Now)
                skipped.Add($"{start:ddd, MMM d}: not worked yet");
            else if (daysOff.TryGetValue(DateOnly.FromDateTime(start), out var reason))
                skipped.Add($"{start:ddd, MMM d}: {reason}");
            else
            {
                try
                {
                    hours += (await RecordAsync(employee.Id, start, end, shift.BreakMinutes)).Hours;
                }
                catch (DomainException ex)
                {
                    skipped.Add($"{start:ddd, MMM d}: {ex.Message}");
                }
            }
        }
        return new CopiedWeekDto(employee.FullName, hours, skipped);
    }

    /// <summary>What keeps the employee from working on days of the week: a day off, or a company holiday they are paid for.</summary>
    private async Task<Dictionary<DateOnly, string>> DaysOffAsync(Employee employee, WorkWeek week)
    {
        var current = await settings.RequireAsync();
        var days = (await timeOff.ListForEmployeeAsync(employee.Id, week.Start, week.End))
            .ToDictionary(t => t.Date, t => current.GetTimeOffType(t.TimeOffTypeId).Name);
        if (employee.AsOf(week.Start).GetsCompensatedTimeOff)
        {
            foreach (var holiday in current.Holidays.Between(week.Start, week.End))
                days.TryAdd(holiday.Date, holiday.Name);
        }
        return days;
    }

    /// <summary>The employee's weekly totals for the weeks that [start, end) touches.</summary>
    private async Task<IReadOnlyList<WeeklyHours>> WeeklyTotalsAroundAsync(Guid employeeId, DateTime start, DateTime end) =>
        end <= start
            ? []
            : await weeklyTotals.ListForEmployeeAsync(employeeId, WorkWeek.Containing(start).Start, WorkWeek.Containing(end.AddTicks(-1)).Start);

    private async Task<TimeEntry> RequireAsync(Guid id) =>
        await entries.GetAsync(id) ?? throw new NotFoundException("That shift no longer exists.");
}
