using WageTracker.Domain.Employees;
using WageTracker.Domain.Payroll;

namespace WageTracker.Application.Payroll;

/// <param name="CompensatedRegularHours">The hours the base pay covers; for salary, the hours the week's salary covers.</param>
/// <param name="CompensatedOvertimeHours">Overtime hours that earn overtime pay, whenever it is paid.</param>
public sealed record WeekDto(
    DateOnly Start, DateOnly End, decimal WorkedHours, decimal TimeOffHours, decimal RegularHours, decimal OvertimeHours,
    decimal CompensatedRegularHours, decimal CompensatedOvertimeHours)
{
    /// <summary>All hours paid for the week: for salary, the hours the salary covers rather than the hours recorded.</summary>
    public decimal TotalHours => CompensatedRegularHours + CompensatedOvertimeHours;

    internal static WeekDto From(WeekSummary w, PayStatement s) =>
        new(w.Week.Start, w.Week.End, w.WorkedHours, w.TimeOffHours, w.RegularHours, w.OvertimeHours,
            w.CompensatedRegularHours, s.CompensatedOvertimeHoursIn(w));
}

/// <param name="OvertimePay">Overtime paid in this period, including salaried overtime carried from the previous one.</param>
/// <param name="DeferredOvertimePay">Salaried overtime earned in this period and paid in the next.</param>
/// <param name="CompensatedRegularHours">The hours the base pay covers; for salary, the equivalent at the hourly rate.</param>
/// <param name="CompensatedOvertimeHours">Overtime hours that earn overtime pay, whenever it is paid.</param>
public sealed record PayStatementDto(
    Guid EmployeeId,
    string EmployeeName,
    CompensationType CompensationType,
    decimal HourlyRate,
    decimal OvertimeMultiplier,
    decimal WorkedHours,
    decimal TimeOffHours,
    decimal OvertimeHours,
    decimal CompensatedRegularHours,
    decimal CompensatedOvertimeHours,
    decimal BasePay,
    decimal OvertimePay,
    decimal DeferredOvertimePay,
    int VacationDaysPaidOut,
    decimal VacationPayout,
    decimal GrossPay,
    int VacationDaysCarriedOver,
    int VacationDaysExpired,
    IReadOnlyList<WeekDto> Weeks)
{
    /// <summary>All hours paid for: for salary, the hours the salary covers rather than the hours recorded.</summary>
    public decimal CompensatedHours => CompensatedRegularHours + CompensatedOvertimeHours;

    internal static PayStatementDto From(PayStatement s) => new(
        s.EmployeeId,
        s.EmployeeName,
        s.CompensationType,
        s.HourlyRate,
        s.OvertimeMultiplier,
        s.WorkedHours,
        s.TimeOffHours,
        s.OvertimeHours,
        s.CompensatedRegularHours,
        s.CompensatedOvertimeHours,
        s.BasePay,
        s.OvertimePay,
        s.DeferredOvertimePay,
        s.VacationDaysPaidOut,
        s.VacationPayout,
        s.GrossPay,
        s.VacationDaysCarriedOver,
        s.VacationDaysExpired,
        s.Weeks.Select(w => WeekDto.From(w, s)).ToList());
}

/// <summary>A pay period's payroll. While it is open, the statements are a live preview; once locked, they are the stored snapshot.</summary>
public sealed record PayrollRunDto(
    DateOnly Start,
    DateOnly End,
    int WeekCount,
    DateOnly PayoutDate,
    bool IsLocked,
    DateTime? LockedAt,
    IReadOnlyList<PayStatementDto> Statements,
    DateTime? SentAt = null)
{
    public decimal TotalGrossPay => Statements.Sum(s => s.GrossPay);
}

public enum PayrollCheckKind
{
    /// <summary>Nothing has been finalized yet, so this period decides where payroll starts.</summary>
    FirstPeriod,
    NobodyEmployed,
    ZeroPay,

    /// <summary>Overtime is paid at less than time and a half.</summary>
    LowOvertimeRate,

    /// <summary>Overtime is paid by the day, but these hours were entered as weekly totals, which don't show the days.</summary>
    DailyOvertimeUnknown,
    NoHours,
    LongWeek,
    VacationPayout,

    /// <summary>Unused vacation is carried over or lost at the end of the year.</summary>
    VacationYearEnd,
}

/// <summary>Something worth a second look before a pay period is finalized.</summary>
/// <param name="Key">
/// Identifies the check within its period. It includes the figures the check is about, so an answered check comes back
/// if they change.
/// </param>
/// <param name="EmployeeId">Whom the check is about, or null for the whole period.</param>
/// <param name="WeekStart">The Sunday of the week it is about, or null for the whole period.</param>
/// <param name="IsAnswered">True once the user has said it is fine.</param>
public sealed record PayrollCheckDto(
    string Key, PayrollCheckKind Kind, string Message, Guid? EmployeeId, DateOnly? WeekStart, bool IsAnswered);

/// <summary>Where payroll stands: the period to work on now and what is left to do for it.</summary>
/// <param name="HasEnded">Whether the period is over. It can't be finalized before that.</param>
/// <param name="ReadyOn">The first day the period can be finalized.</param>
/// <param name="Checks">What to look at before finalizing. Empty once the period is finalized.</param>
/// <param name="CanReopen">Whether the period is finalized and can still be opened again.</param>
/// <param name="OtherStart">
/// Before any hours are entered or periods finalized, a day in the other period payroll could start with. Otherwise null.
/// </param>
/// <param name="Unsent">A finalized period that was put off and still has to be sent, or null.</param>
public sealed record PayrollPathDto(
    PayrollRunDto Run,
    bool HasEnded,
    DateOnly ReadyOn,
    IReadOnlyList<PayrollCheckDto> Checks,
    bool CanReopen,
    DateOnly? OtherStart,
    PeriodDto? Unsent)
{
    public bool ChecksAreDone => Checks.All(c => c.IsAnswered);
}

public sealed record PeriodDto(DateOnly Start, DateOnly End);

/// <summary>What goes into the payroll accountant's report.</summary>
/// <param name="CompanyLogo">A PNG or JPEG image, or null.</param>
/// <param name="CorrectionNumber">How many earlier reports for the period this one replaces, because it was reopened.</param>
public sealed record PayrollReport(PayrollRunDto Run, string? CompanyName, byte[]? CompanyLogo, int CorrectionNumber = 0);

/// <param name="ReportLocation">Where the payroll accountant's report was written.</param>
public sealed record FinalizeResult(PayrollRunDto Run, string ReportLocation);
