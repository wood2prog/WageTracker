using WageTracker.Domain.Employees;
using WageTracker.Domain.TimeTracking;

namespace WageTracker.Application.TimeTracking;

/// <param name="BreakMinutes">Unpaid break time, already taken off the hours.</param>
public sealed record TimeEntryDto(Guid Id, Guid EmployeeId, DateTime Start, DateTime End, int BreakMinutes, decimal Hours)
{
    internal static TimeEntryDto From(TimeEntry e) => new(e.Id, e.EmployeeId, e.Start, e.End, e.BreakMinutes, e.Hours);
}

/// <param name="WeekStart">The Sunday the week starts on.</param>
public sealed record WeeklyHoursDto(Guid EmployeeId, DateOnly WeekStart, decimal Hours)
{
    internal static WeeklyHoursDto From(WeeklyHours w) => new(w.EmployeeId, w.Week.Start, w.Hours);
}

/// <summary>One day of a week and the shifts that started on it.</summary>
/// <param name="CanAdd">Whether a shift can be entered for the day.</param>
/// <param name="CanChange">Whether the shifts there can be changed.</param>
/// <param name="Note">Why the person may not have worked, such as a holiday, or null.</param>
public sealed record ShiftDayDto(DateOnly Date, bool CanAdd, bool CanChange, string? Note, IReadOnlyList<TimeEntryDto> Shifts);

public sealed record ShiftSuggestionDto(DateTime Start, DateTime End, int BreakMinutes);

/// <param name="Hours">The hours that were copied.</param>
/// <param name="Skipped">What was left out and why, such as "Fri, Dec 25: Christmas Day".</param>
public sealed record CopiedWeekDto(string EmployeeName, decimal Hours, IReadOnlyList<string> Skipped);

/// <summary>One person's hours for each week of a pay period.</summary>
/// <param name="NeedsHours">False for a salary without overtime, whose pay doesn't depend on the hours worked.</param>
/// <param name="GetsTimeOff">Whether the person gets paid holidays and days off.</param>
/// <param name="DaysOff">Booked days off and company holidays that also count, in date order.</param>
public sealed record TeamMemberHoursDto(
    Guid EmployeeId, string Name, TimeRecording TimeRecording, bool NeedsHours, bool GetsTimeOff,
    IReadOnlyList<TeamWeekDto> Weeks, IReadOnlyList<CountedDayDto> DaysOff);

/// <param name="Hours">Hours worked that week, from time entries or the weekly total.</param>
/// <param name="CanEnterTotal">Whether a weekly total can be typed in for the week.</param>
/// <param name="CanAddTime">Whether the week has started, the person was employed in it, and it isn't finalized.</param>
public sealed record TeamWeekDto(DateOnly Start, DateOnly End, decimal Hours, bool CanEnterTotal, bool CanAddTime);

/// <param name="Name">The holiday or time-off type.</param>
public sealed record CountedDayDto(DateOnly Date, string Name, decimal Hours);
