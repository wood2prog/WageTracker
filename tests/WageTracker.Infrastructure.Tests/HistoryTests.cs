using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using WageTracker.Application;
using WageTracker.Application.Abstractions;
using WageTracker.Application.Employees;
using WageTracker.Application.History;
using WageTracker.Application.Payroll;
using WageTracker.Application.Settings;
using WageTracker.Application.TimeOff;
using WageTracker.Application.TimeTracking;
using WageTracker.Domain.Employees;
using WageTracker.Domain.Payroll;
using WageTracker.Domain.TimeOff;
using WageTracker.Infrastructure.Persistence;

namespace WageTracker.Infrastructure.Tests;

/// <summary>Changes made through the real services end up in the history.</summary>
public sealed class HistoryTests : IDisposable
{
    private static readonly DateTime Monday8 = new(2026, 9, 7, 8, 0, 0);

    private readonly TempDatabase _db = new();
    private readonly ServiceProvider _services;

    public HistoryTests() => _services = new ServiceCollection()
        .AddWageTrackerApplication()
        .AddWageTrackerInfrastructure(o =>
        {
            o.DatabasePath = _db.Options.DatabasePath;
            o.ReportsFolder = _db.Options.ReportsFolder;
            o.BackupsFolder = _db.Options.BackupsFolder;
        })
        .AddSingleton<IClock>(new FixedClock())
        .AddSingleton<ICurrentUser>(new Tester())
        .BuildServiceProvider();

    public void Dispose()
    {
        _services.Dispose();
        _db.Dispose();
    }

    private T Get<T>() where T : notnull => _services.GetRequiredService<T>();

    private async Task<List<(string About, string What, string? Before, string? After)>> LatestAsync(int count) =>
        (await Get<HistoryService>().ListAsync()).Take(count).Reverse().Select(c => (c.About, c.What, c.Before, c.After)).ToList();

    private static EmployeeInput Ada(decimal rate) => new("Ada", "Lovelace", null, new DateOnly(2020, 1, 1), null,
        EmploymentType.FullTime, CompensationType.Hourly, rate, false, 50m, 10);

    [Fact]
    public async Task Hours_pay_and_payroll_leave_a_trace_with_before_and_after()
    {
        await Get<SettingsService>().InitializeAsync(new ScheduleInput(PayFrequency.Weekly), 10);
        var ada = await Get<EmployeeService>().CreateAsync(Ada(20m));

        await Get<EmployeeService>().UpdateAsync(ada.Id, Ada(25m) with { PayStartsOn = new DateOnly(2026, 9, 6) });
        var pay = (await Get<HistoryService>().ListAsync()).First(c => c.What == "Pay");
        Assert.Equal(("Tester", "Ada Lovelace", new FixedClock().Now), (pay.User, pay.About, pay.At));
        Assert.Equal("Full-time, $20.00 an hour, overtime at 1.5 times the rate", pay.Before);
        Assert.Equal("Full-time, $25.00 an hour, overtime at 1.5 times the rate, from Sep 6, 2026", pay.After);

        var shift = await Get<TimeEntryService>().RecordAsync(ada.Id, Monday8, Monday8.AddHours(8));
        await Get<TimeEntryService>().RescheduleAsync(shift.Id, Monday8, Monday8.AddHours(9), 30);
        await Get<TimeEntryService>().DeleteAsync(shift.Id);
        const string first = "Sep 7, 2026, 8:00 AM to 4:00 PM", second = "Sep 7, 2026, 8:00 AM to 5:00 PM, 30-minute unpaid break";
        Assert.Equal(
            [("Ada Lovelace", "Shift", null, first), ("Ada Lovelace", "Shift", first, second), ("Ada Lovelace", "Shift", second, null)],
            await LatestAsync(3));

        var settings = await Get<SettingsService>().GetAsync();
        await Get<TimeOffService>().BookAsync(ada.Id, new DateOnly(2026, 9, 8), settings.TimeOffTypes.Single(t => t.Name == "Sick").Id);
        await Get<PayrollService>().FinalizeAsync(new DateOnly(2026, 9, 6));
        await Get<PayrollService>().SetSentAsync(new DateOnly(2026, 9, 6), true);
        await Get<PayrollService>().ReopenAsync(new DateOnly(2026, 9, 6), "Forgot Friday");
        const string run = "Sep 6 – Sep 12, 2026, $200.00 before taxes for 1 person";
        Assert.Equal(
            [
                ("Ada Lovelace", "Day off", null, "Sep 8, 2026, Sick"),
                ("Payroll", "Pay period approved", null, run),
                ("Payroll", "Report for Sep 6 – Sep 12, 2026", "Not sent", "Sent to the accountant"),
                ("Payroll", "Pay period reopened", run, "Reason: Forgot Friday"),
            ],
            await LatestAsync(4));
    }

    [Fact]
    public async Task Only_the_settings_that_changed_are_recorded()
    {
        var service = Get<SettingsService>();
        await service.InitializeAsync(new ScheduleInput(PayFrequency.Weekly), 10);
        await service.SaveGeneralAsync(new GeneralSettingsInput(new ScheduleInput(PayFrequency.Weekly), 15, 40m, null, true,
            UnusedVacation.CarriedOver, "Acme Tools", null));

        Assert.Equal(
            [
                ("Settings", "Payday, day of the month", "10", "15"),
                ("Settings", "Vacation left at year end", "Is paid out", "Carries over"),
                ("Settings", "Company name", null, "Acme Tools"),
            ],
            await LatestAsync(3));
        Assert.Equal("Company name", Assert.Single(await Get<HistoryService>().ListAsync(" acme ")).What);
        Assert.Empty(await Get<HistoryService>().ListAsync("100%"));
    }

    [Theory]
    [InlineData("UPDATE change_log SET after = 'something else'")]
    [InlineData("DELETE FROM change_log")]
    public async Task The_history_cannot_be_edited(string sql)
    {
        await Get<PreferencesService>().SaveAsync(new AppPreferences(30));

        await using var connection = await _db.Factory.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());
        Assert.Equal([("Settings", "Days of backups to keep", "10", "30")], await LatestAsync(1));
    }

    private sealed class FixedClock : IClock
    {
        public DateTime Now => new(2026, 9, 29, 17, 0, 0);
    }

    private sealed class Tester : ICurrentUser
    {
        public string Name => "Tester";
    }
}
