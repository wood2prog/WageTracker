using System.Globalization;
using WageTracker.Application.Abstractions;
using WageTracker.Application.Common;
using WageTracker.Application.Settings;
using WageTracker.Application.TimeOff;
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
    ICompanyProfileRepository company,
    IPayrollRunRepository runs,
    ICheckAnswerRepository answers,
    IPayrollReportWriter reportWriter,
    IAppPreferencesRepository preferences,
    BackupService backup,
    IClock clock)
{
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
        if (await runs.GetContainingAsync(date) is { } alreadyLocked)
            throw new DomainException($"Pay period {alreadyLocked.Period} is already approved.");

        var period = current.PeriodContaining(date);
        if (clock.Today <= period.End)
            throw new DomainException($"Pay period {period} isn't over yet.");
        var next = await runs.LockedThroughAsync() is { } lockedThrough
            ? lockedThrough.AddDays(1)
            : await FirstDayWithHoursBeforeAsync(period.StartsAt) is { } firstDay ? current.PeriodContaining(firstDay).Start : period.Start;
        if (next != period.Start)
            throw new DomainException(
                $"Pay periods are approved in order. Approve the one starting {next:MMM d, yyyy} first.");

        var profile = await company.GetAsync();
        var run = PayrollRun.Lock(period, current.PayoutDateFor(period), await CalculateAllAsync(period, current), clock.Now,
            profile.Name, profile.Logo);
        await backup.BackupAsync();

        var report = await ReportAsync(run);
        var location = await reportWriter.WriteAsync(report);
        await runs.AddAsync(run);
        return new FinalizeResult(report.Run, location);
    }

    /// <summary>
    /// Things worth a second look before finalizing the period containing <paramref name="date"/>, such as missing hours.
    /// None of them stops it from being finalized. Missing hours are only pointed out once the week is over.
    /// </summary>
    public async Task<IReadOnlyList<PayrollCheckDto>> CheckAsync(DateOnly date)
    {
        var run = await GetRunAsync(date);
        return run.IsLocked ? [] : await CheckAsync(run);
    }

    private async Task<IReadOnlyList<PayrollCheckDto>> CheckAsync(PayrollRunDto run)
    {
        var staff = (await employees.ListAsync()).ToDictionary(e => e.Id);
        var answered = await answers.ListAsync(run.Start);
        var dailyThreshold = (await settings.RequireAsync()).DailyOvertimeThresholdHours;
        var longWeek = (await preferences.GetAsync()).LongWeekHours;
        var checks = new List<PayrollCheckDto>();

        if (await runs.LockedThroughAsync() is null)
            Add(PayrollCheckKind.FirstPeriod,
                "This is the first pay period in WageTracker. Hours can't be entered or paid for any earlier one afterward.");
        if (run.Statements.Count == 0)
            Add(PayrollCheckKind.NobodyEmployed, "Nobody was employed during this pay period.");

        foreach (var s in run.Statements)
        {
            if (s.HourlyRate == 0)
                Add(PayrollCheckKind.ZeroPay, $"{s.EmployeeName}'s pay is {Money(0)}.", s);
            if (s.CompensatedOvertimeHours > 0 && s.OvertimeMultiplier < 1 + PayTerms.UsualLeastOvertimePercentage / 100)
                Add(PayrollCheckKind.LowOvertimeRate, $"{s.EmployeeName}'s overtime is paid at {s.OvertimeMultiplier:0.##} times the regular rate, "
                    + "which is less than time and a half.", s, figure: s.OvertimeMultiplier);
            if (dailyThreshold is { } daily && staff[s.EmployeeId].AsOf(run.Start).Compensation.OvertimeEligible
                && (await weeklyTotals.ListForEmployeeAsync(s.EmployeeId, run.Start, run.End)).Where(w => w.Hours > daily).ToList() is { Count: > 0 } totals)
                Add(PayrollCheckKind.DailyOvertimeUnknown, $"{s.EmployeeName}'s hours are weekly totals, so overtime for days over {daily:0.##} hours "
                    + "isn't included.", s, figure: totals.Sum(w => w.Hours));
            foreach (var week in s.Weeks)
            {
                var weekOf = $"the week of {week.Start.ToString("MMM d", CultureInfo.CurrentCulture)}";
                if (s.CompensationType == CompensationType.Hourly && week.WorkedHours == 0 && week.End < clock.Today
                    && staff[s.EmployeeId].WeekdaysEmployed(week.Start, week.End) > 0)
                    Add(PayrollCheckKind.NoHours, $"{s.EmployeeName} has no hours worked in {weekOf}"
                        + (week.TimeOffHours > 0 ? $", only {week.TimeOffHours:0.##} hours of time off." : "."), s, week, week.TimeOffHours);
                if (week.WorkedHours > longWeek)
                    Add(PayrollCheckKind.LongWeek, $"{s.EmployeeName} worked {week.WorkedHours:0.##} hours in {weekOf}.", s, week, week.WorkedHours);
            }
            if (s.VacationDaysPaidOut > 0)
                Add(PayrollCheckKind.VacationPayout, $"{s.EmployeeName} will be paid {Money(s.VacationPayout)} for {s.VacationDaysPaidOut} unused vacation "
                    + $"{(s.VacationDaysPaidOut == 1 ? "day" : "days")}.", s, figure: s.VacationPayout);
            if (s.VacationDaysCarriedOver > 0)
                Add(PayrollCheckKind.VacationYearEnd,
                    $"{s.EmployeeName} will carry {Days(s.VacationDaysCarriedOver)} into the new year.", s, figure: s.VacationDaysCarriedOver);
            if (s.VacationDaysExpired > 0)
                Add(PayrollCheckKind.VacationYearEnd,
                    $"{s.EmployeeName} will lose {Days(s.VacationDaysExpired)} at the end of the year.", s, figure: s.VacationDaysExpired);
        }
        return checks;

        static string Days(int days) => $"{days} unused vacation {(days == 1 ? "day" : "days")}";

        void Add(PayrollCheckKind kind, string message, PayStatementDto? about = null, WeekDto? week = null, decimal figure = 0)
        {
            var key = string.Create(CultureInfo.InvariantCulture,
                $"{kind}|{about?.EmployeeId}|{week?.Start:yyyy-MM-dd}|{figure:0.##}");
            checks.Add(new PayrollCheckDto(key, kind, message, about?.EmployeeId, week?.Start, answered.Contains(key)));
        }
    }

    /// <summary>Notes that the user looked at a check from <see cref="CheckAsync(DateOnly)"/> and says it is fine, or takes that back.</summary>
    public async Task AnswerCheckAsync(DateOnly date, string checkKey, bool isFine)
    {
        var run = await GetRunAsync(date);
        if (run.IsLocked)
            throw new DomainException("This pay period is already approved.");
        if (!isFine)
            await answers.RemoveAsync(run.Start, checkKey);
        else if ((await CheckAsync(run)).Any(c => c.Key == checkKey))
            await answers.AddAsync(run.Start, checkKey, clock.Now);
        else
            throw new DomainException("The hours or pay changed since this was checked. Look at it again.");
    }

    /// <summary>
    /// The pay period to work on now. That is the earliest finalized one that hasn't been sent; if there is none, the one
    /// after the latest finalized; and if nothing is finalized, the first one with hours. With no hours either, payroll starts
    /// with the latest period that has ended, or the current one if nobody was employed before it.
    /// </summary>
    /// <param name="startWith">
    /// A day in the period to start with instead. Used only while there are no hours and nothing is finalized.
    /// </param>
    /// <param name="sendLater">Leaves finalized periods that haven't been sent for later.</param>
    public async Task<PayrollPathDto> GetPathAsync(DateOnly? startWith = null, bool sendLater = false)
    {
        var current = await settings.RequireAsync();
        var unsent = await runs.GetOldestUnsentAsync();
        if (unsent is not null && !sendLater)
            return new PayrollPathDto(ToDto(unsent), HasEnded: true, unsent.Period.End.AddDays(1), [],
                await WhyNotReopenAsync(unsent, current) is null, OtherStart: null, Unsent: null);

        var (day, otherStart) = await NextDayToPayAsync(current, startWith);
        var run = await GetRunAsync(day);
        return new PayrollPathDto(run, run.End < clock.Today, run.End.AddDays(1), await CheckAsync(run), CanReopen: false, otherStart,
            unsent is null ? null : new PeriodDto(unsent.Period.Start, unsent.Period.End));
    }

    /// <summary>A day in the next period to finalize, and one in the other period to offer if payroll could start with either.</summary>
    private async Task<(DateOnly Day, DateOnly? OtherStart)> NextDayToPayAsync(PayrollSettings current, DateOnly? startWith)
    {
        if (await runs.LockedThroughAsync() is { } lockedThrough)
            return (lockedThrough.AddDays(1), null);

        var thisPeriod = current.PeriodContaining(clock.Today);
        if (await FirstDayWithHoursBeforeAsync(thisPeriod.EndsAt) is { } firstDay)
            return (firstDay, null);

        var last = current.PeriodContaining(thisPeriod.Start.AddDays(-1));
        if (!(await employees.ListAsync()).Any(e => e.IsEmployedDuring(last.Start, last.End)))
            return (thisPeriod.Start, null);
        return startWith is { } chosen && thisPeriod.Contains(chosen) ? (thisPeriod.Start, last.Start) : (last.Start, thisPeriod.Start);
    }

    /// <summary>The first day of the latest finalized period, or null if nothing is finalized yet.</summary>
    public async Task<DateOnly?> LatestFinalizedAsync() => (await runs.GetLatestLockedPeriodAsync())?.Start;

    /// <summary>Notes that the finalized period's report was sent to the payroll accountant, or that it wasn't after all.</summary>
    public async Task SetSentAsync(DateOnly date, bool sent)
    {
        var run = await RequireLockedAsync(date);
        run.SetSent(sent ? clock.Now : null);
        await runs.SaveSentAsync(run);
    }

    /// <summary>Where the finalized period's report is. It is written again if it was moved or deleted.</summary>
    public async Task<string> LocateReportAsync(DateOnly date)
    {
        var report = await ReportAsync(await RequireLockedAsync(date));
        return await reportWriter.FindAsync(report) ?? await reportWriter.WriteAsync(report);
    }

    /// <summary>
    /// Opens the latest finalized period again so it can be corrected and finalized once more. What it was finalized
    /// with is noted along with <paramref name="reason"/>.
    /// </summary>
    public async Task<PayrollRunDto> ReopenAsync(DateOnly date, string reason)
    {
        var current = await settings.RequireAsync();
        var run = await RequireLockedAsync(date);
        if (await WhyNotReopenAsync(run, current) is { } problem)
            throw new DomainException(problem);

        var reopening = run.Reopen(reason, clock.Now);
        await backup.BackupAsync();
        await runs.ReopenAsync(run, reopening);
        return await GetRunAsync(date);
    }

    private async Task<string?> WhyNotReopenAsync(PayrollRun run, PayrollSettings current)
    {
        if (await runs.LockedThroughAsync() is { } lockedThrough && lockedThrough != run.Period.End)
            return "Only the latest approved pay period can be reopened, because later ones build on it.";
        if (current.ScheduleEffectiveFrom > run.Period.Start)
            return "The pay schedule was changed after this pay period was approved, so it can't be reopened.";
        return null;
    }

    /// <summary>The first day anyone has hours before <paramref name="end"/>, a Sunday 00:00, or null if there are none.</summary>
    private async Task<DateOnly?> FirstDayWithHoursBeforeAsync(DateTime end)
    {
        var days = new List<DateOnly>();
        foreach (var employee in await employees.ListAsync())
        {
            days.AddRange((await timeEntries.ListForEmployeeAsync(employee.Id, DateTime.MinValue, end))
                .Select(e => DateOnly.FromDateTime(e.Start)));
            days.AddRange((await weeklyTotals.ListForEmployeeAsync(employee.Id, DateOnly.MinValue, DateOnly.FromDateTime(end).AddDays(-1)))
                .Select(w => w.Week.Start));
        }
        return days.Count == 0 ? null : days.Min();
    }

    private static string Money(decimal amount) => amount.ToString("C2", CultureInfo.CurrentCulture);

    /// <summary>Writes the report again for a locked period, for example if the first copy was lost.</summary>
    public async Task<string> ExportReportAsync(DateOnly date)
    {
        return await reportWriter.WriteAsync(await ReportAsync(await RequireLockedAsync(date)));
    }

    /// <summary>
    /// The payroll for the period containing <paramref name="date"/>, as <see cref="GetRunAsync"/> gives it,
    /// with the company details for a report header: those stored with the run if it is locked, otherwise the current ones.
    /// </summary>
    public async Task<PayrollReport> GetReportAsync(DateOnly date)
    {
        var current = await settings.RequireAsync();
        if (await runs.GetContainingAsync(date) is { } locked)
            return await ReportAsync(locked);

        var period = current.PeriodContaining(date);
        var preview = new PayrollRunDto(period.Start, period.End, period.WeekCount, current.PayoutDateFor(period),
            false, null, ToDtos(await CalculateAllAsync(period, current)));
        var profile = await company.GetAsync();
        return new PayrollReport(preview, profile.Name, profile.Logo);
    }

    private async Task<PayrollReport> ReportAsync(PayrollRun run) =>
        new(ToDto(run), run.CompanyName, run.CompanyLogo, (await runs.ListReopeningsAsync(run.Period.Start)).Count);

    private async Task<PayrollRun> RequireLockedAsync(DateOnly date) =>
        await runs.GetContainingAsync(date)
            ?? throw new DomainException($"The pay period with {date:MMM d, yyyy} hasn't been approved yet.");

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
        var carriedIn = await runs.DaysCarriedIntoAsync(period.Start.Year, employee, current, timeOff);
        return PayStatement.Calculate(employee, period, current, new PayInputs(entries, totals, daysOff, previous, carriedIn));
    }

    /// <summary>
    /// The statement for the period just before, which carries deferred salaried overtime. A locked
    /// period's stored statement is used when there is one; otherwise it is calculated. Its own previous
    /// statement is not needed, because deferred overtime depends only on that period's hours.
    /// </summary>
    private async Task<PayStatement?> PreviousStatementAsync(Employee employee, PayPeriod period, PayrollSettings current)
    {
        var dayBefore = period.Start.AddDays(-1);
        if (await runs.GetEndingOnAsync(dayBefore) is { } locked)
            return locked.StatementFor(employee.Id);
        if (dayBefore < current.ScheduleEffectiveFrom || !employee.IsEmployedOn(dayBefore))
            return null;

        return await CalculateAsync(employee, current.PeriodContaining(dayBefore), current, previous: null);
    }

    private static PayrollRunDto ToDto(PayrollRun run) =>
        new(run.Period.Start, run.Period.End, run.Period.WeekCount, run.PayoutDate, true, run.LockedAt,
            ToDtos(run.Statements), run.SentAt);

    private static List<PayStatementDto> ToDtos(IEnumerable<PayStatement> statements) =>
        statements.Select(PayStatementDto.From).OrderBy(s => s.EmployeeName).ToList();
}
