using WageTracker.Application.Abstractions;
using System.Globalization;
using WageTracker.Application.Common;
using WageTracker.Application.Settings;
using WageTracker.Domain.Common;
using WageTracker.Domain.Employees;
using WageTracker.Domain.Payroll;

namespace WageTracker.Application.Payroll;

public sealed class PayrollService(
    IEmployeeRepository employees,
    ITimeEntryRepository timeEntries,
    IWeeklyHoursRepository weeklyTotals,
    ITimeOffRepository timeOff,
    IPayrollSettingsRepository settings,
    IPayrollRunRepository runs,
    IPayrollReportWriter reportWriter,
    BackupService backup,
    IClock clock)
{
    /// <summary>A week with more hours than this is pointed out before finalizing.</summary>
    private const decimal UnusualWeekHours = 60m;

    /// <summary>
    /// The payroll for the period containing <paramref name="date"/>: the stored statements if the
    /// period is locked, otherwise a preview calculated from the current data.
    /// </summary>
    public async Task<PayrollRunDto> GetRunAsync(DateOnly date) => (await GetReportAsync(date)).Run;

    /// <summary>
    /// Calculates every employee's statement for the period containing <paramref name="date"/>, writes the report
    /// for the payroll accountant, and locks the period. The period must have ended, and periods are finalized in
    /// order, starting with the first one that has hours. If the report can't be written, the period stays open.
    /// </summary>
    public async Task<FinalizeResult> FinalizeAsync(DateOnly date)
    {
        var current = await settings.RequireAsync();
        if (await LockedRunContainingAsync(date) is { } alreadyLocked)
            throw new DomainException($"Pay period {alreadyLocked.Period} is already locked.");

        var period = current.PeriodContaining(date);
        if (clock.Today <= period.End)
            throw new DomainException($"Pay period {period} has not ended yet.");
        var next = await runs.LockedThroughAsync() is { } lockedThrough
            ? lockedThrough.AddDays(1)
            : await FirstDayWithHoursBeforeAsync(period) is { } firstDay ? current.PeriodContaining(firstDay).Start : period.Start;
        if (next != period.Start)
            throw new DomainException(
                $"Pay periods are finalized in order. Finalize the period starting {next:MMM d, yyyy} first.");

        var run = new PayrollRun(period, current.PayoutDateFor(period));
        run.Lock(await CalculateAllAsync(period, current), clock.Now, current.CompanyName, current.CompanyLogo);
        await backup.BackupAsync();

        var report = await ReportAsync(run);
        var location = await reportWriter.WriteAsync(report);
        await runs.AddAsync(run);
        return new FinalizeResult(report.Run, location);
    }

    /// <summary>
    /// Things worth a second look before finalizing the period containing <paramref name="date"/>, such as missing hours.
    /// None of them stops it from being finalized.
    /// </summary>
    public async Task<IReadOnlyList<string>> CheckAsync(DateOnly date)
    {
        var run = await GetRunAsync(date);
        var staff = (await employees.ListAsync()).ToDictionary(e => e.Id);
        var warnings = new List<string>();

        if (await runs.LockedThroughAsync() is null)
            warnings.Add("This is the first pay period you are finalizing. Hours can't be entered or paid for any earlier one afterward.");
        if (run.Statements.Count == 0)
            warnings.Add("Nobody was employed during this pay period.");

        foreach (var s in run.Statements)
        {
            if (s.HourlyRate == 0)
                warnings.Add($"{s.EmployeeName}'s pay is {Money(0)}.");
            foreach (var week in s.Weeks)
            {
                var weekOf = $"the week of {week.Start.ToString("MMM d", CultureInfo.CurrentCulture)}";
                if (s.CompensationType == CompensationType.Hourly && week.WorkedHours == 0
                    && staff[s.EmployeeId].WeekdaysEmployed(week.Start, week.End) > 0)
                    warnings.Add($"{s.EmployeeName} has no hours worked in {weekOf}"
                        + (week.TimeOffHours > 0 ? $", only {week.TimeOffHours:0.##} hours of time off." : "."));
                if (week.WorkedHours > UnusualWeekHours)
                    warnings.Add($"{s.EmployeeName} worked {week.WorkedHours:0.##} hours in {weekOf}.");
            }
            if (s.VacationDaysPaidOut > 0)
                warnings.Add($"{s.EmployeeName} will be paid {Money(s.VacationPayout)} for {s.VacationDaysPaidOut} unused vacation "
                    + $"{(s.VacationDaysPaidOut == 1 ? "day" : "days")}.");
        }
        return warnings;
    }

    /// <summary>
    /// Opens the latest finalized period again so it can be corrected and finalized once more. What it was finalized
    /// with is noted along with <paramref name="reason"/>.
    /// </summary>
    public async Task<PayrollRunDto> ReopenAsync(DateOnly date, string reason)
    {
        var current = await settings.RequireAsync();
        var run = await LockedRunContainingAsync(date)
            ?? throw new DomainException($"The pay period containing {date:yyyy-MM-dd} has not been finalized yet.");
        if (await runs.LockedThroughAsync() is { } lockedThrough && lockedThrough != run.Period.End)
            throw new DomainException("Only the latest finalized pay period can be reopened, because later ones build on it.");
        if (current.ScheduleEffectiveFrom > run.Period.Start)
            throw new DomainException("The pay schedule was changed after this pay period was finalized, so it can't be reopened.");

        var reopening = run.Reopen(reason, clock.Now);
        await backup.BackupAsync();
        await runs.ReopenAsync(run, reopening);
        return await GetRunAsync(date);
    }

    /// <summary>The first day anyone has hours before <paramref name="period"/>, or null if there are none.</summary>
    private async Task<DateOnly?> FirstDayWithHoursBeforeAsync(PayPeriod period)
    {
        var days = new List<DateOnly>();
        foreach (var employee in await employees.ListAsync())
        {
            days.AddRange((await timeEntries.ListForEmployeeAsync(employee.Id, DateTime.MinValue, period.StartsAt))
                .Select(e => DateOnly.FromDateTime(e.Start)));
            days.AddRange((await weeklyTotals.ListForEmployeeAsync(employee.Id, DateOnly.MinValue, period.Start.AddDays(-1)))
                .Select(w => w.Week.Start));
        }
        return days.Count == 0 ? null : days.Min();
    }

    private static string Money(decimal amount) => amount.ToString("C2", CultureInfo.CurrentCulture);

    /// <summary>Writes the report again for a locked period, for example if the first copy was lost.</summary>
    public async Task<string> ExportReportAsync(DateOnly date)
    {
        var run = await LockedRunContainingAsync(date)
            ?? throw new DomainException($"The pay period containing {date:yyyy-MM-dd} has not been finalized yet.");
        return await reportWriter.WriteAsync(await ReportAsync(run));
    }

    /// <summary>
    /// The payroll for the period containing <paramref name="date"/>, as <see cref="GetRunAsync"/> gives it,
    /// with the company details for a report header: those stored with the run if it is locked, otherwise the current ones.
    /// </summary>
    public async Task<PayrollReport> GetReportAsync(DateOnly date)
    {
        var current = await settings.RequireAsync();
        if (await LockedRunContainingAsync(date) is { } locked)
            return await ReportAsync(locked);

        var period = current.PeriodContaining(date);
        var preview = new PayrollRunDto(period.Start, period.End, period.WeekCount, current.PayoutDateFor(period),
            false, null, ToDtos(await CalculateAllAsync(period, current)));
        return new PayrollReport(preview, current.CompanyName, current.CompanyLogo);
    }

    private async Task<PayrollReport> ReportAsync(PayrollRun run) =>
        new(ToDto(run), run.CompanyName, run.CompanyLogo, (await runs.ListReopeningsAsync(run.Period.Start)).Count);

    private async Task<PayrollRun?> LockedRunContainingAsync(DateOnly date) =>
        (await runs.ListLockedOverlappingAsync(date, date)).SingleOrDefault();

    /// <summary>Statements for everyone employed on at least one day of the period.</summary>
    private async Task<List<PayStatement>> CalculateAllAsync(PayPeriod period, PayrollSettings current)
    {
        var statements = new List<PayStatement>();
        foreach (var employee in (await employees.ListAsync()).Where(e => e.IsEmployedDuring(period.Start, period.End)))
            statements.Add(await CalculateAsync(employee, period, current, await PreviousStatementAsync(employee, period, current)));
        return statements;
    }

    private async Task<PayStatement> CalculateAsync(Employee employee, PayPeriod period, PayrollSettings current, PayStatement? previous)
    {
        var entries = await timeEntries.ListForEmployeeAsync(employee.Id, period.StartsAt, period.EndsAt);
        var totals = await weeklyTotals.ListForEmployeeAsync(employee.Id, period.Start, period.End);
        // From January 1 so the vacation payout can count the days used that year.
        var daysOff = await timeOff.ListForEmployeeAsync(employee.Id, new DateOnly(period.Start.Year, 1, 1), period.End);
        return PayStatement.Calculate(employee, period, current, entries, daysOff, previous, totals);
    }

    /// <summary>
    /// The statement for the period just before, which carries deferred salaried overtime. A locked
    /// period's stored statement is used when there is one; otherwise it is calculated. Its own previous
    /// statement is not needed, because deferred overtime depends only on that period's hours.
    /// </summary>
    private async Task<PayStatement?> PreviousStatementAsync(Employee employee, PayPeriod period, PayrollSettings current)
    {
        var dayBefore = period.Start.AddDays(-1);
        if (await runs.GetEndingOnAsync(dayBefore) is { IsLocked: true } locked)
            return locked.StatementFor(employee.Id);
        if (dayBefore < current.ScheduleEffectiveFrom || !employee.IsEmployedOn(dayBefore))
            return null;

        return await CalculateAsync(employee, current.PeriodContaining(dayBefore), current, previous: null);
    }

    private static PayrollRunDto ToDto(PayrollRun run) =>
        new(run.Period.Start, run.Period.End, run.Period.WeekCount, run.PayoutDate, run.IsLocked, run.LockedAt,
            ToDtos(run.Statements));

    private static List<PayStatementDto> ToDtos(IEnumerable<PayStatement> statements) =>
        statements.Select(PayStatementDto.From).OrderBy(s => s.EmployeeName).ToList();
}
