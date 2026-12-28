using WageTracker.Domain.TimeOff;
using WageTracker.Domain.TimeTracking;

namespace WageTracker.Domain.Payroll;

/// <summary>What an employee's pay for one period is figured from. Every part is required, so a new one can't be forgotten.</summary>
/// <param name="Entries">The employee's time entries that overlap the period.</param>
/// <param name="WeeklyTotals">The employee's weekly totals, for weeks whose hours were entered as one total.</param>
/// <param name="TimeOff">
/// The employee's time off from January 1 of the period's first year through the end of the period, so the year-end vacation
/// payout can count the days used.
/// </param>
/// <param name="Previous">
/// The employee's statement for the period just before this one, or null if there is none. Salaried overtime it deferred is
/// paid in this period.
/// </param>
/// <param name="VacationDaysCarriedIn">Vacation days the employee brought into the year the period starts in.</param>
public sealed record PayInputs(
    IReadOnlyList<TimeEntry> Entries,
    IReadOnlyList<WeeklyHours> WeeklyTotals,
    IReadOnlyList<CompensatedTimeOff> TimeOff,
    PayStatement? Previous,
    int VacationDaysCarriedIn);
