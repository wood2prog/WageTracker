using WageTracker.Application.Abstractions;
using WageTracker.Application.Common;
using WageTracker.Domain.Calendar;
using WageTracker.Domain.Employees;
using WageTracker.Domain.Payroll;

namespace WageTracker.Application.TimeTracking;

/// <summary>The whole team's hours for a pay period, to enter on one screen.</summary>
public sealed class TeamHoursService(
    IEmployeeRepository employees,
    ITimeEntryRepository entries,
    IWeeklyHoursRepository weeklyTotals,
    ITimeOffRepository timeOff,
    IPayrollSettingsRepository settings,
    IPayrollRunRepository runs,
    IClock clock)
{
    /// <summary>Everyone employed during the pay period containing <paramref name="date"/>, by name.</summary>
    public async Task<IReadOnlyList<TeamMemberHoursDto>> ListAsync(DateOnly date)
    {
        var current = await settings.RequireAsync();
        var locked = (await runs.ListLockedPeriodsAsync(date, date)).SingleOrDefault();
        var period = locked ?? current.PeriodContaining(date);

        var team = new List<TeamMemberHoursDto>();
        foreach (var employee in (await employees.ListAsync()).Where(e => e.IsEmployedDuring(period.Start, period.End)))
            team.Add(await MemberAsync(employee.AsOf(period.Start), period, current, isLocked: locked is not null));
        return team.OrderBy(m => m.Name).ToList();
    }

    private async Task<TeamMemberHoursDto> MemberAsync(Employee employee, PayPeriod period, PayrollSettings current, bool isLocked)
    {
        var worked = await entries.ListForEmployeeAsync(employee.Id, period.StartsAt, period.EndsAt);
        var totals = await weeklyTotals.ListForEmployeeAsync(employee.Id, period.Start, period.End);
        var weeks = period.Weeks.Select(week =>
        {
            var inWeek = worked.Where(e => e.Start < week.EndsAt && week.StartsAt < e.End).ToList();
            var canAddTime = !isLocked && week.Start <= clock.Today && employee.IsEmployedDuring(week.Start, week.End);
            return new TeamWeekDto(week.Start, week.End,
                inWeek.Sum(e => e.HoursWithin(week.StartsAt, week.EndsAt)) + totals.Where(t => t.Week == week).Sum(t => t.Hours),
                canAddTime && employee.TimeRecording == TimeRecording.Weekly && inWeek.Count == 0,
                canAddTime);
        }).ToList();

        var daysOff = (await timeOff.ListForEmployeeAsync(employee.Id, period.Start, period.End))
            .Select(t => (t.Date, Type: current.GetTimeOffType(t.TimeOffTypeId)))
            .Select(t => new CountedDayDto(t.Date, t.Type.Name, employee.ResolveTimeOffHours(t.Type)))
            .ToList();
        if (employee.GetsCompensatedTimeOff)
        {
            // Two holidays observed on the same day are credited once.
            daysOff.AddRange(current.Holidays.Between(period.Start, period.End)
                .Where(h => employee.IsEmployedOn(h.Date))
                .DistinctBy(h => h.Date)
                .Select(h => new CountedDayDto(h.Date, h.Name, employee.ResolveTimeOffHours(current.HolidayType))));
        }

        return new TeamMemberHoursDto(employee.Id, employee.FullName, employee.TimeRecording,
            employee.Compensation.OvertimeEligible, employee.GetsCompensatedTimeOff, weeks, daysOff.OrderBy(d => d.Date).ToList());
    }
}
