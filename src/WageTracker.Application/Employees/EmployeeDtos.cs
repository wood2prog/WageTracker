using WageTracker.Domain.Employees;
using WageTracker.Domain.TimeOff;

namespace WageTracker.Application.Employees;

/// <param name="BirthDate">Optional.</param>
/// <param name="EndDate">The last day worked, or null while still employed.</param>
/// <param name="CompensationAmount">The hourly rate, or the annual salary.</param>
/// <param name="SalariedOvertimeEligible">Ignored for hourly employees, who always earn overtime.</param>
/// <param name="TimeRecording">Whether hours are entered each day or as one total per week.</param>
/// <param name="PayStartsOn">
/// When editing, the first day a change to full-time or part-time, pay, or overtime applies: the start of a pay period that isn't
/// finalized, or the hire date or earlier to replace the old pay entirely. Null means the current pay period.
/// </param>
public sealed record EmployeeInput(
    string FirstName,
    string LastName,
    DateOnly? BirthDate,
    DateOnly HireDate,
    DateOnly? EndDate,
    EmploymentType EmploymentType,
    CompensationType CompensationType,
    decimal CompensationAmount,
    bool SalariedOvertimeEligible,
    decimal OvertimePercentage,
    int VacationDaysPermitted,
    TimeRecording TimeRecording = TimeRecording.Daily,
    DateOnly? PayStartsOn = null)
{
    internal PayTerms ToPayTerms() => new(EmploymentType, ToCompensation(), OvertimePercentage);

    internal Compensation ToCompensation() => CompensationType == CompensationType.Salary
        ? Compensation.Salary(CompensationAmount, SalariedOvertimeEligible)
        : Compensation.Hourly(CompensationAmount);
}

/// <summary>When a pay change can start.</summary>
/// <param name="Starts">Latest first: the next pay period, the current one, and earlier ones that aren't finalized.</param>
/// <param name="Default">The current pay period, so a change doesn't alter pay for hours already worked in earlier ones.</param>
public sealed record PayStartsDto(IReadOnlyList<DateOnly> Starts, DateOnly Default);

/// <param name="GetsTimeOff">Whether the employee gets paid holidays and days off.</param>
/// <param name="PayStartsOn">The first day the pay shown applies, or null if it always has. It can be in the future.</param>
/// <param name="TimeOffHoursOverrides">The employee's own hours per day, keyed by time-off type ID.</param>
public sealed record EmployeeDto(
    Guid Id,
    string FirstName,
    string LastName,
    string FullName,
    DateOnly? BirthDate,
    DateOnly HireDate,
    DateOnly? EndDate,
    EmploymentType EmploymentType,
    CompensationType CompensationType,
    decimal CompensationAmount,
    bool OvertimeEligible,
    decimal OvertimePercentage,
    int VacationDaysPermitted,
    TimeRecording TimeRecording,
    bool GetsTimeOff,
    DateOnly? PayStartsOn,
    IReadOnlyDictionary<Guid, decimal> TimeOffHoursOverrides)
{
    internal static EmployeeDto From(Employee e) => new(
        e.Id,
        e.FirstName,
        e.LastName,
        e.FullName,
        e.BirthDate,
        e.HireDate,
        e.EndDate,
        e.EmploymentType,
        e.Compensation.Type,
        e.Compensation.Amount,
        e.Compensation.OvertimeEligible,
        e.OvertimePercentage,
        e.VacationDaysPermitted,
        e.TimeRecording,
        e.GetsCompensatedTimeOff,
        e.PastPayTerms.Count == 0 ? null : e.PastPayTerms[^1].Through.AddDays(1),
        new Dictionary<Guid, decimal>(e.TimeOffHours.Entries));
}

/// <param name="CarriedIn">Days left from the year before, on top of the permitted ones.</param>
public sealed record VacationBalanceDto(Guid EmployeeId, int Year, int Permitted, int Used, int Remaining, int CarriedIn)
{
    internal static VacationBalanceDto From(Guid employeeId, VacationBalance b) =>
        new(employeeId, b.Year, b.Permitted, b.Used, b.Remaining, b.CarriedIn);
}
