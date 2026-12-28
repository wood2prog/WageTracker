using WageTracker.Application.Abstractions;
using WageTracker.Application.Common;
using WageTracker.Domain.Common;
using WageTracker.Domain.Company;
using WageTracker.Domain.Payroll;

namespace WageTracker.Application.Settings;

/// <summary>The settings page: pay schedule, payout day, overtime, and time-off types. Every change returns the updated settings.</summary>
public sealed class SettingsService(IPayrollSettingsRepository settings, ICompanyProfileRepository company, IPayrollRunRepository runs, IImageValidator images)
{
    public async Task<bool> IsConfiguredAsync() => await settings.GetAsync() is not null;

    public async Task<PayrollSettingsDto> GetAsync() => PayrollSettingsDto.From(await settings.RequireAsync());

    public async Task<GeneralSettingsDto> GetGeneralAsync() => General(await settings.RequireAsync(), await company.GetAsync());

    /// <summary>The pay period with <paramref name="date"/> and its payday, under settings that aren't saved yet.</summary>
    public static PeriodPreviewDto PreviewPeriod(ScheduleInput schedule, int payoutDayOfMonth, DateOnly date)
    {
        var preview = PayrollSettings.CreateDefault(schedule.ToSchedule(), payoutDayOfMonth);
        var period = preview.PeriodContaining(date);
        return new PeriodPreviewDto(period.Start, period.End, preview.PayoutDateFor(period));
    }

    /// <summary>
    /// First-time setup, with the default Holiday, Vacation, and Sick types. Everything is saved at once, so a bad value
    /// leaves payroll not set up.
    /// </summary>
    public async Task<PayrollSettingsDto> InitializeAsync(ScheduleInput schedule, int payoutDayOfMonth, IReadOnlyList<HolidayInput>? holidays = null)
    {
        if (await settings.GetAsync() is not null)
            throw new DomainException("Payroll settings are already set up.");
        var created = PayrollSettings.CreateDefault(schedule.ToSchedule(), payoutDayOfMonth);
        foreach (var holiday in holidays ?? [])
            created.Holidays.Add(holiday.Name, holiday.Rule.ToRule());
        await settings.SaveAsync(created);
        return PayrollSettingsDto.From(created);
    }

    /// <summary>
    /// Saves the whole general page at once. The schedule is changed only if it differs from the current one, since a
    /// change takes effect after the last locked pay period. Everything is checked before anything is saved.
    /// </summary>
    public async Task<GeneralSettingsDto> SaveGeneralAsync(GeneralSettingsInput input)
    {
        var profile = new CompanyProfile(input.CompanyName, input.CompanyLogo);
        if (profile.Logo is { } logo && !images.IsReadable(logo))
            throw new DomainException("The logo can't be read. Choose a different PNG or JPEG image, or remove the logo.");
        var current = await settings.RequireAsync();
        if (current.Schedule.Frequency != input.Schedule.Frequency || current.Schedule.Anchor != ScheduleAnchor(input.Schedule))
            current.ChangeSchedule(input.Schedule.ToSchedule(), (await runs.LockedThroughAsync())?.AddDays(1));
        input.ApplyTo(current);
        await settings.SaveAsync(current);
        await company.SaveAsync(profile);
        return General(current, profile);
    }

    public Task<PayrollSettingsDto> AddTimeOffTypeAsync(string name, decimal defaultHoursPerDay) =>
        ChangeAsync(s => s.AddTimeOffType(name, defaultHoursPerDay));

    public Task<PayrollSettingsDto> RenameTimeOffTypeAsync(Guid id, string name) =>
        ChangeAsync(s => s.RenameTimeOffType(id, name));

    public Task<PayrollSettingsDto> SetTimeOffTypeHoursAsync(Guid id, decimal defaultHoursPerDay) =>
        ChangeAsync(s => s.SetTimeOffTypeHours(id, defaultHoursPerDay));

    public Task<PayrollSettingsDto> ArchiveTimeOffTypeAsync(Guid id) =>
        ChangeAsync(s => s.ArchiveTimeOffType(id));

    public Task<PayrollSettingsDto> RestoreTimeOffTypeAsync(Guid id) =>
        ChangeAsync(s => s.RestoreTimeOffType(id));

    private static GeneralSettingsDto General(PayrollSettings payroll, CompanyProfile profile) =>
        new(PayrollSettingsDto.From(payroll), profile.Name, profile.Logo);

    private static DateOnly? ScheduleAnchor(ScheduleInput schedule) =>
        schedule.Frequency == PayFrequency.BiWeekly ? schedule.BiWeeklyAnchor : null;

    private async Task<PayrollSettingsDto> ChangeAsync(Action<PayrollSettings> change) =>
        PayrollSettingsDto.From(await settings.ChangeAsync(change));
}
