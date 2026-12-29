using System.Globalization;
using WageTracker.Application.Settings;
using WageTracker.Domain.Company;
using WageTracker.Domain.Employees;
using WageTracker.Domain.Payroll;
using WageTracker.Domain.TimeOff;
using WageTracker.Domain.TimeTracking;

namespace WageTracker.Application.History;

/// <summary>Puts records into words for the change history.</summary>
internal static class Descriptions
{
    public static IReadOnlyList<Part> Parts(Employee e, PayrollSettings? settings) =>
    [
        new("Name", e.FullName),
        new("Birth date", e.BirthDate is { } birth ? Date(birth) : null),
        new("First day", Date(e.HireDate)),
        new("Last day", e.EndDate is { } end ? Date(end) : null),
        new("Pay", Pay(e.PayTerms) + (e.PastPayTerms.Count > 0 ? $", from {Date(e.PastPayTerms[^1].Through.AddDays(1))}" : "")),
        new("Earlier pay", e.PastPayTerms.Count == 0 ? null
            : string.Join("; ", e.PastPayTerms.Select(p => $"{Pay(p.Terms)}, through {Date(p.Through)}"))),
        new("Vacation days a year", e.VacationDaysPermitted.ToString(CultureInfo.CurrentCulture)),
        new("Hours entered as", e.TimeRecording == TimeRecording.Weekly ? "Weekly totals" : "Shifts"),
        .. e.TimeOffHours.Entries.Select(t => new Part($"hours {t.Key}",
            $"Hours for a day of {settings?.TimeOffTypes.FirstOrDefault(x => x.Id == t.Key)?.Name.ToLower(CultureInfo.CurrentCulture) ?? "time off"}",
            Number(t.Value))),
    ];

    public static IReadOnlyList<Part> Parts(PayrollSettings? s) => s is null ? [] :
    [
        new("How often people are paid", s.Schedule.Frequency switch
        {
            PayFrequency.Weekly => "Every week",
            PayFrequency.BiWeekly => $"Every two weeks, counted from {Date(s.Schedule.Anchor!.Value)}",
            _ => "Once a month",
        } + (s.ScheduleEffectiveFrom is { } from ? $", since {Date(from)}" : "")),
        new("Payday, day of the month", s.PayoutDayOfMonth.ToString(CultureInfo.CurrentCulture)),
        new("Hours in a week before overtime", Number(s.OvertimeThresholdHours)),
        new("Hours in a day before overtime", s.DailyOvertimeThresholdHours is { } daily ? Number(daily) : null),
        new("Paid time off counts toward overtime", s.TimeOffCountsTowardOvertime ? "Yes" : "No"),
        new("Vacation left at year end", s.UnusedVacation switch
        {
            UnusedVacation.PaidOut => "Is paid out",
            UnusedVacation.CarriedOver => "Carries over",
            _ => "Is lost",
        }),
        .. s.TimeOffTypes.Select(t => new Part($"type {t.Id}", "Time-off type",
            $"{t.Name}, {Number(t.DefaultHoursPerDay)} hours a day{(t.IsArchived ? ", not used" : "")}")),
        .. s.Holidays.Holidays.Select(h => new Part($"holiday {h.Id}", "Holiday", $"{h.Name}, {Rule(h.Rule)}"
            + string.Concat(h.ObservedDates.OrderBy(o => o.Key).Select(o => $"; {o.Key} on {Date(o.Value)}")))),
    ];

    public static IReadOnlyList<Part> Parts(CompanyProfile c) =>
        [new("Company name", c.Name), new("Company logo", c.Logo is { } logo ? $"An image, {Fingerprint(logo)}" : null)];

    public static IReadOnlyList<Part> Parts(AppPreferences p) =>
    [
        new("Days of backups to keep", p.BackupDays.ToString(CultureInfo.CurrentCulture)),
        new("Backups folder", p.BackupsFolder ?? "The usual one"),
        new("Second backups folder", p.SecondBackupsFolder),
        new("Asks about weeks over", $"{p.LongWeekHours} hours"),
        new("Password asked for after", p.LockAfterMinutes == 0 ? "Never" : $"{p.LockAfterMinutes} minutes without use"),
    ];

    public static string Text(TimeEntry e) =>
        $"{Date(DateOnly.FromDateTime(e.Start))}, {Time(e.Start)} to {Time(e.End)}"
        + (e.End.Date > e.Start.Date ? $" on {Date(DateOnly.FromDateTime(e.End))}" : "")
        + (e.BreakMinutes > 0 ? $", {e.BreakMinutes}-minute unpaid break" : "");

    public static string Text(PayrollRun r) =>
        $"{r.Period}, {r.Statements.Sum(s => s.GrossPay).ToString("C2", CultureInfo.CurrentCulture)} before taxes for {r.Statements.Count} "
        + (r.Statements.Count == 1 ? "person" : "people");

    public static string Date(DateOnly date) => date.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);

    public static string Number(decimal value) => value.ToString("0.##", CultureInfo.CurrentCulture);

    private static string Time(DateTime time) => time.ToString("h:mm tt", CultureInfo.InvariantCulture);

    private static string Pay(PayTerms t) =>
        $"{(t.EmploymentType == EmploymentType.FullTime ? "Full-time" : "Part-time")}, "
        + $"{t.Compensation.Amount.ToString("C2", CultureInfo.CurrentCulture)} {(t.Compensation.Type == CompensationType.Hourly ? "an hour" : "a year")}, "
        + (t.Compensation.OvertimeEligible ? $"overtime at {Number(1 + t.OvertimePercentage / 100)} times the rate" : "no overtime");

    private static string Rule(HolidayRule rule)
    {
        var format = CultureInfo.CurrentCulture.DateTimeFormat;
        return rule switch
        {
            FixedDateRule r => $"every {format.GetMonthName(r.Month)} {r.Day}",
            NthWeekdayRule r => $"{format.GetDayName(r.DayOfWeek)} number {r.Occurrence} of {format.GetMonthName(r.Month)}",
            LastWeekdayRule r => $"last {format.GetDayName(r.DayOfWeek)} of {format.GetMonthName(r.Month)}",
            _ => rule.ToString() ?? "",
        };
    }

    /// <summary>Tells one image from another without keeping it.</summary>
    private static string Fingerprint(byte[] image) =>
        $"{Math.Max(1, image.Length / 1024)} KB, ID {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(image))[..6]}";
}
