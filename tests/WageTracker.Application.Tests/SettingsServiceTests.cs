using WageTracker.Application.Settings;
using WageTracker.Domain.Common;
using WageTracker.Domain.Payroll;

namespace WageTracker.Application.Tests;

public class SettingsServiceTests
{
    [Fact]
    public async Task First_time_setup_creates_the_default_types()
    {
        var app = new TestApp();
        app.Settings.Current = null;

        Assert.False(await app.SettingsService.IsConfiguredAsync());
        var settings = await app.SettingsService.InitializeAsync(new ScheduleInput(PayFrequency.Monthly), 15);

        Assert.Equal(PayFrequency.Monthly, settings.Frequency);
        Assert.Equal(15, settings.PayoutDayOfMonth);
        Assert.Equal(40m, settings.OvertimeThresholdHours);
        Assert.Equal(["Holiday", "Vacation", "Sick"], settings.TimeOffTypes.Select(t => t.Name));
    }

    [Fact]
    public async Task Setup_can_only_happen_once()
    {
        var app = new TestApp();

        await Assert.ThrowsAsync<DomainException>(() => app.SettingsService.InitializeAsync(new ScheduleInput(PayFrequency.Weekly), 1));
    }

    [Fact]
    public async Task A_two_week_schedule_keeps_its_anchor()
    {
        var app = new TestApp();

        var settings = await app.ChangeScheduleAsync(new ScheduleInput(PayFrequency.BiWeekly, TestApp.Sunday));

        Assert.Equal(PayFrequency.BiWeekly, settings.Frequency);
        Assert.Equal(TestApp.Sunday, settings.BiWeeklyAnchor);
    }

    [Fact]
    public async Task A_two_week_schedule_needs_an_anchor()
    {
        var app = new TestApp();

        await Assert.ThrowsAsync<DomainException>(() => app.ChangeScheduleAsync(new ScheduleInput(PayFrequency.BiWeekly)));
    }

    [Fact]
    public async Task Changes_are_saved_and_returned()
    {
        var app = new TestApp();

        await app.SettingsService.SaveGeneralAsync(General(new ScheduleInput(PayFrequency.Weekly)) with { TimeOffCountsTowardOvertime = false });
        var settings = await app.SettingsService.AddTimeOffTypeAsync("Bereavement", 8m);

        Assert.Equal(37.5m, app.CurrentSettings.OvertimeThresholdHours);
        Assert.False(settings.TimeOffCountsTowardOvertime);
        Assert.Contains(settings.TimeOffTypes, t => t.Name == "Bereavement");
    }

    [Fact]
    public async Task Backups_keep_the_number_of_days_set()
    {
        var app = new TestApp();
        await app.BackupService.BackupAsync();
        await app.PreferencesService.SaveAsync(new AppPreferences(5));

        var result = await app.BackupService.BackupAsync();

        Assert.Equal("backup-2026-09-29.db", result.Path);
        Assert.Equal([AppPreferences.DefaultBackupDays, 5], app.Backup.Calls.Select(c => c.Preferences.BackupDays));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public async Task Days_of_backups_must_be_1_to_365(int days) =>
        await Assert.ThrowsAsync<DomainException>(() => new TestApp().PreferencesService.SaveAsync(new AppPreferences(days)));

    [Fact]
    public async Task The_report_gets_the_company_name_and_logo()
    {
        var app = new TestApp();
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00];
        var settings = await app.SettingsService.SaveGeneralAsync(
            General(new ScheduleInput(PayFrequency.Weekly)) with { CompanyName = "Acme Tools", CompanyLogo = png });

        await app.PayrollService.FinalizeAsync(TestApp.Sunday);

        Assert.Equal("Acme Tools", settings.CompanyName);
        var report = app.Reports.Written.Single();
        Assert.Equal("Acme Tools", report.CompanyName);
        Assert.Equal(png, report.CompanyLogo);
    }

    [Fact]
    public async Task Holidays_are_added_and_listed_on_their_observed_dates()
    {
        var app = new TestApp();
        var holidays = await app.HolidayService.AddAsync("Christmas", new HolidayRuleDto(HolidayRuleKind.FixedDate, 12, Day: 25));
        await app.HolidayService.SetObservedDateAsync(holidays.Single().Id, 2027, new DateOnly(2027, 12, 24));

        var observed = await app.HolidayService.ListObservedAsync(new DateOnly(2026, 1, 1), new DateOnly(2027, 12, 31));

        Assert.Equal([new DateOnly(2026, 12, 25), new DateOnly(2027, 12, 24)], observed.Select(h => h.Date));
        Assert.Equal(HolidayRuleKind.FixedDate, (await app.HolidayService.ListAsync()).Single().Rule.Kind);
    }

    [Fact]
    public async Task First_time_setup_saves_the_chosen_holidays()
    {
        var app = new TestApp();
        app.Settings.Current = null;
        var chosen = HolidayService.ListCommon(new DateOnly(2026, 12, 28)).Where(h => h.IsUsual).ToList();

        await app.SettingsService.InitializeAsync(new ScheduleInput(PayFrequency.Weekly), 10,
            chosen.Select(h => new HolidayInput(h.Name, h.Rule)).ToList());

        Assert.Equal(["New Year's Day", "Memorial Day", "Independence Day", "Labor Day", "Thanksgiving", "Christmas Day"],
            (await app.HolidayService.ListAsync()).Select(h => h.Name));
        Assert.Equal(new DateOnly(2027, 1, 1), chosen[0].NextDate);
        Assert.Equal(new DateOnly(2027, 12, 25), chosen[^1].NextDate);
        Assert.Equal(1, app.Settings.SaveCount);
    }

    [Fact]
    public async Task A_bad_value_in_first_time_setup_saves_nothing()
    {
        var app = new TestApp();
        app.Settings.Current = null;
        var christmas = new HolidayInput("Christmas", new HolidayRuleDto(HolidayRuleKind.FixedDate, 12, Day: 25));

        await Assert.ThrowsAsync<DomainException>(() =>
            app.SettingsService.InitializeAsync(new ScheduleInput(PayFrequency.Weekly), 10, [christmas, christmas]));

        Assert.False(await app.SettingsService.IsConfiguredAsync());
    }

    [Fact]
    public void A_schedule_can_be_previewed_before_it_is_saved()
    {
        var monthly = SettingsService.PreviewPeriod(new ScheduleInput(PayFrequency.Monthly), 1, new DateOnly(2026, 9, 15));
        var twoWeeks = SettingsService.PreviewPeriod(new ScheduleInput(PayFrequency.BiWeekly, new DateOnly(2026, 12, 20)), 10, new DateOnly(2026, 12, 28));

        Assert.Equal(new PeriodPreviewDto(new DateOnly(2026, 9, 6), new DateOnly(2026, 10, 3), new DateOnly(2026, 11, 1)), monthly);
        Assert.Equal(new PeriodPreviewDto(new DateOnly(2026, 12, 20), new DateOnly(2027, 1, 2), new DateOnly(2027, 1, 10)), twoWeeks);
    }

    [Fact]
    public async Task A_bad_general_value_saves_nothing()
    {
        var app = new TestApp();

        await Assert.ThrowsAsync<DomainException>(() =>
            app.SettingsService.SaveGeneralAsync(General(new ScheduleInput(PayFrequency.Monthly)) with { CompanyName = new string('x', 101) }));

        Assert.Equal(0, app.Settings.SaveCount);
    }

    [Fact]
    public async Task Saving_the_general_page_keeps_an_unchanged_schedule()
    {
        var app = new TestApp();
        app.CurrentSettings.ChangeSchedule(PayPeriodSchedule.Weekly(), TestApp.Sunday);

        var settings = await app.SettingsService.SaveGeneralAsync(General(new ScheduleInput(PayFrequency.Weekly)));

        Assert.Equal(TestApp.Sunday, settings.Payroll.ScheduleEffectiveFrom);
        Assert.Equal(37.5m, settings.Payroll.OvertimeThresholdHours);
    }

    [Fact]
    public async Task A_changed_schedule_takes_effect_after_the_last_locked_period()
    {
        var app = new TestApp();
        await app.PayrollService.FinalizeAsync(TestApp.Sunday);

        var settings = await app.SettingsService.SaveGeneralAsync(General(new ScheduleInput(PayFrequency.BiWeekly, TestApp.Sunday.AddDays(7))));

        Assert.Equal(PayFrequency.BiWeekly, settings.Payroll.Frequency);
        Assert.Equal(TestApp.Sunday.AddDays(7), settings.Payroll.ScheduleEffectiveFrom);
    }

    [Fact]
    public async Task Holidays_are_listed_with_their_date_for_a_year()
    {
        var app = new TestApp();
        var holidays = await app.HolidayService.AddAsync("Christmas", new HolidayRuleDto(HolidayRuleKind.FixedDate, 12, Day: 25));
        await app.HolidayService.SetObservedDateAsync(holidays.Single().Id, 2027, new DateOnly(2027, 12, 24));

        Assert.Equal(new DateOnly(2026, 12, 25), (await app.HolidayService.ListForYearAsync(2026)).Single().Date);
        Assert.Equal(new DateOnly(2027, 12, 24), (await app.HolidayService.ListForYearAsync(2027)).Single().Date);
    }

    private static GeneralSettingsInput General(ScheduleInput schedule) =>
        new(schedule, PayoutDayOfMonth: 10, OvertimeThresholdHours: 37.5m, DailyOvertimeThresholdHours: null, TimeOffCountsTowardOvertime: true, Domain.TimeOff.UnusedVacation.PaidOut,
            CompanyName: null, CompanyLogo: null);
}
