using WageTracker.Application.Abstractions;
using WageTracker.Application.Common;
using WageTracker.Domain.Common;
using WageTracker.Domain.Payroll;

namespace WageTracker.Application.Settings;

/// <summary>The settings page: pay schedule, payout day, overtime, and time-off types. Every change returns the updated settings.</summary>
public sealed class SettingsService(IPayrollSettingsRepository settings, IPayrollRunRepository runs, IImageValidator images)
{
    public async Task<bool> IsConfiguredAsync() => await settings.GetAsync() is not null;

    public async Task<PayrollSettingsDto> GetAsync() => PayrollSettingsDto.From(await settings.RequireAsync());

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
    /// change takes effect after the last locked pay period.
    /// </summary>
    public async Task<PayrollSettingsDto> SaveGeneralAsync(GeneralSettingsInput input)
    {
        EnsureReadable(input.CompanyLogo);
        var current = await settings.RequireAsync();
        if (current.Schedule.Frequency != input.Schedule.Frequency || current.Schedule.Anchor != ScheduleAnchor(input.Schedule))
            current.ChangeSchedule(input.Schedule.ToSchedule(), (await runs.GetLatestLockedAsync())?.Period.End.AddDays(1));
        input.ApplyTo(current);
        await settings.SaveAsync(current);
        return PayrollSettingsDto.From(current);
    }

    /// <summary>The new schedule takes effect the day after the last locked pay period, so locked periods keep their dates.</summary>
    public async Task<PayrollSettingsDto> ChangeScheduleAsync(ScheduleInput schedule)
    {
        var effectiveFrom = (await runs.GetLatestLockedAsync())?.Period.End.AddDays(1);
        return await ChangeAsync(s => s.ChangeSchedule(schedule.ToSchedule(), effectiveFrom));
    }

    public Task<PayrollSettingsDto> SetPayoutDayOfMonthAsync(int day) =>
        ChangeAsync(s => s.SetPayoutDayOfMonth(day));

    public Task<PayrollSettingsDto> SetOvertimeThresholdHoursAsync(decimal hours) =>
        ChangeAsync(s => s.SetOvertimeThresholdHours(hours));

    public Task<PayrollSettingsDto> SetTimeOffCountsTowardOvertimeAsync(bool counts) =>
        ChangeAsync(s => s.TimeOffCountsTowardOvertime = counts);

    /// <param name="name">Blank clears the name.</param>
    public Task<PayrollSettingsDto> SetCompanyNameAsync(string? name) =>
        ChangeAsync(s => s.SetCompanyName(name));

    /// <param name="image">The contents of a PNG or JPEG file of at most 2 MB, or null to remove the logo.</param>
    public Task<PayrollSettingsDto> SetCompanyLogoAsync(byte[]? image) =>
        ChangeAsync(s =>
        {
            EnsureReadable(image);
            s.SetCompanyLogo(image);
        });

    public Task<PayrollSettingsDto> SetBackupsToKeepAsync(int count) =>
        ChangeAsync(s => s.SetBackupsToKeep(count));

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

    /// <summary>Refuses a damaged logo when it is chosen, because it could not be put on a report.</summary>
    private void EnsureReadable(byte[]? logo)
    {
        if (logo is not null && !images.IsReadable(logo))
            throw new DomainException("The logo can't be read. Choose a different PNG or JPEG image, or remove the logo.");
    }

    private static DateOnly? ScheduleAnchor(ScheduleInput schedule) =>
        schedule.Frequency == PayFrequency.BiWeekly ? schedule.BiWeeklyAnchor : null;

    private async Task<PayrollSettingsDto> ChangeAsync(Action<PayrollSettings> change) =>
        PayrollSettingsDto.From(await settings.ChangeAsync(change));
}
