using WageTracker.Application.Employees;
using WageTracker.Application.Settings;
using WageTracker.Domain.Common;
using WageTracker.Domain.Employees;
using static WageTracker.Application.Tests.TestApp;

namespace WageTracker.Application.Tests;

/// <summary>Guards against paying the wrong amount, or not at all. Today is Tuesday, September 29, 2026.</summary>
public class PaySafetyTests
{
    private static readonly DateOnly ThisPeriod = Sunday.AddDays(21);

    private static EmployeeInput Input(EmployeeDto e) => new(
        e.FirstName, e.LastName, e.BirthDate, e.HireDate, e.EndDate, e.EmploymentType, e.CompensationType, e.CompensationAmount,
        e.OvertimeEligible, e.OvertimePercentage, e.VacationDaysPermitted, e.TimeRecording);

    private static Employee SavedWithoutPay() =>
        new("Ada", "Lovelace", null, new DateOnly(2020, 1, 1), EmploymentType.FullTime, Compensation.Hourly(0m), 50m, 10);

    private static async Task<decimal> GrossAsync(TestApp app, DateOnly date) =>
        (await app.PayrollService.GetRunAsync(date)).Statements.Single().GrossPay;

    // Adding and deleting

    [Fact]
    public async Task Pay_of_zero_is_refused_when_adding_or_changing_pay()
    {
        var app = new TestApp();
        await Assert.ThrowsAsync<DomainException>(() => app.AddHourlyAsync(rate: 0m));
        await Assert.ThrowsAsync<DomainException>(() => app.AddSalariedAsync(annual: 0m));
        Assert.Empty(app.Employees.Items);

        var ada = await app.AddHourlyAsync();
        await Assert.ThrowsAsync<DomainException>(() =>
            app.EmployeeService.UpdateAsync(ada.Id, Input(ada) with { CompensationAmount = 0m }));
        Assert.Equal(20m, (await app.EmployeeService.GetAsync(ada.Id)).CompensationAmount);
    }

    [Fact]
    public async Task Someone_already_saved_with_no_pay_can_still_be_edited()
    {
        var app = new TestApp();
        var saved = SavedWithoutPay();
        await app.Employees.AddAsync(saved);

        var input = Input(await app.EmployeeService.GetAsync(saved.Id));
        await app.EmployeeService.UpdateAsync(saved.Id, input with { LastName = "King" });
        await app.EmployeeService.UpdateAsync(saved.Id, input with { CompensationAmount = 20m });

        Assert.Equal(20m, saved.Compensation.Amount);
    }

    [Fact]
    public async Task The_birth_date_is_optional_but_must_be_before_the_hire_date()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync();

        Assert.Null((await app.EmployeeService.UpdateAsync(ada.Id, Input(ada) with { BirthDate = null })).BirthDate);
        await Assert.ThrowsAsync<DomainException>(() =>
            app.EmployeeService.UpdateAsync(ada.Id, Input(ada) with { BirthDate = ada.HireDate }));
        await Assert.ThrowsAsync<DomainException>(() =>
            app.EmployeeService.CreateAsync(Input(ada) with { BirthDate = ada.HireDate }));
    }

    [Fact]
    public async Task Only_someone_with_nothing_recorded_can_be_deleted()
    {
        var app = new TestApp();
        var mistake = await app.AddHourlyAsync();
        await app.EmployeeService.DeleteAsync(mistake.Id);
        Assert.Empty(app.Employees.Items);

        var daily = await app.AddHourlyAsync();
        await app.WorkWeekAsync(daily.Id, 8m);
        var weekly = await app.AddHourlyAsync(recording: TimeRecording.Weekly);
        await app.TimeEntryService.SetWeeklyHoursAsync(weekly.Id, Sunday, 40m);
        var away = await app.AddHourlyAsync();
        await app.TimeOffService.BookAsync(away.Id, Sunday.AddDays(2), app.CurrentSettings.VacationType.Id);

        foreach (var id in new[] { daily.Id, weekly.Id, away.Id })
            await Assert.ThrowsAsync<DomainException>(() => app.EmployeeService.DeleteAsync(id));
        Assert.Equal(3, app.Employees.Items.Count);
    }

    [Fact]
    public async Task Someone_paid_in_a_finalized_period_cannot_be_deleted_even_without_hours()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync();
        await app.WorkWeekAsync(ada.Id, 8m);
        var grace = await app.AddSalariedAsync();
        await app.PayrollService.FinalizeAsync(Sunday);

        await Assert.ThrowsAsync<DomainException>(() => app.EmployeeService.DeleteAsync(grace.Id));

        await app.PayrollService.ReopenAsync(Sunday, "Grace was added by mistake");
        await app.EmployeeService.DeleteAsync(grace.Id);
        Assert.Equal(ada.Id, Assert.Single(app.Employees.Items).Key);
    }

    // Last day and hire date

    [Fact]
    public async Task A_last_day_in_a_finalized_period_is_refused_so_final_pay_is_not_lost()
    {
        var app = new TestApp();
        var grace = await app.AddSalariedAsync();
        await app.WorkWeekAsync(grace.Id, 9m);
        await app.PayrollService.FinalizeAsync(Sunday);

        await Assert.ThrowsAsync<DomainException>(() =>
            app.EmployeeService.UpdateAsync(grace.Id, Input(grace) with { EndDate = Sunday.AddDays(5) }));
        Assert.Null((await app.EmployeeService.GetAsync(grace.Id)).EndDate);

        // Reopening the period allows it, and settles everything: 1000 salary, 187.50 overtime, 15 days × 10 h × $25.
        await app.PayrollService.ReopenAsync(Sunday, "Grace left on Friday");
        await app.EmployeeService.UpdateAsync(grace.Id, Input(grace) with { EndDate = Sunday.AddDays(5) });
        Assert.Equal(1000m + 187.50m + 3750m, await GrossAsync(app, Sunday));
    }

    [Fact]
    public async Task A_last_day_that_was_already_settled_cannot_be_changed()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync();
        await app.EmployeeService.UpdateAsync(ada.Id, Input(ada) with { EndDate = Sunday.AddDays(5) });
        await app.PayrollService.FinalizeAsync(Sunday);

        await Assert.ThrowsAsync<DomainException>(() => app.EmployeeService.UpdateAsync(ada.Id, Input(ada)));
        await app.EmployeeService.UpdateAsync(ada.Id, Input(ada) with { EndDate = Sunday.AddDays(5), LastName = "King" });
    }

    [Fact]
    public async Task Employment_dates_cannot_leave_recorded_time_unpaid()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync();
        await app.WorkWeekAsync(ada.Id, 8m); // Monday through Friday

        await Assert.ThrowsAsync<DomainException>(() =>
            app.EmployeeService.UpdateAsync(ada.Id, Input(ada) with { EndDate = Sunday.AddDays(4) }));
        await Assert.ThrowsAsync<DomainException>(() =>
            app.EmployeeService.UpdateAsync(ada.Id, Input(ada) with { HireDate = Sunday.AddDays(2) }));

        await app.EmployeeService.UpdateAsync(ada.Id, Input(ada) with { HireDate = Sunday.AddDays(1), EndDate = Sunday.AddDays(5) });
    }

    [Fact]
    public async Task A_weekly_total_for_the_week_of_the_last_day_does_not_block_it()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync(recording: TimeRecording.Weekly);
        await app.TimeEntryService.SetWeeklyHoursAsync(ada.Id, Sunday, 30m);

        await app.EmployeeService.UpdateAsync(ada.Id, Input(ada) with { EndDate = Sunday.AddDays(4) });
        await Assert.ThrowsAsync<DomainException>(() =>
            app.EmployeeService.UpdateAsync(ada.Id, Input(ada) with { EndDate = Sunday.AddDays(-1) }));
    }

    // Finalizing order

    [Fact]
    public async Task The_first_period_finalized_is_the_first_one_with_hours()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync();
        await app.WorkWeekAsync(ada.Id, 8m);
        await app.WorkWeekAsync(ada.Id, 8m, Sunday.AddDays(7));

        var error = await Assert.ThrowsAsync<DomainException>(() => app.PayrollService.FinalizeAsync(Sunday.AddDays(7)));
        Assert.Contains("Sep 6, 2026", error.Message);

        await app.PayrollService.FinalizeAsync(Sunday);
        await app.PayrollService.FinalizeAsync(Sunday.AddDays(7));
    }

    [Fact]
    public async Task Weekly_totals_count_as_hours_for_the_first_period()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync(recording: TimeRecording.Weekly);
        await app.TimeEntryService.SetWeeklyHoursAsync(ada.Id, Sunday, 30m);

        await Assert.ThrowsAsync<DomainException>(() => app.PayrollService.FinalizeAsync(Sunday.AddDays(7)));
    }

    [Fact]
    public async Task Hours_cannot_be_added_before_the_first_finalized_period()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync();
        var bob = await app.AddHourlyAsync(recording: TimeRecording.Weekly);
        await app.PayrollService.FinalizeAsync(Sunday);

        await Assert.ThrowsAsync<DomainException>(() => app.WorkWeekAsync(ada.Id, 8m, Sunday.AddDays(-7)));
        await Assert.ThrowsAsync<DomainException>(() => app.TimeEntryService.SetWeeklyHoursAsync(bob.Id, Sunday.AddDays(-7), 30m));
        await app.WorkWeekAsync(ada.Id, 8m, Sunday.AddDays(7));
    }

    // Checks and reopening

    [Fact]
    public async Task Checking_a_period_points_out_missing_hours_zero_pay_and_long_weeks()
    {
        var app = new TestApp();
        var ada = SavedWithoutPay(); // no longer allowed, but earlier versions saved it
        await app.Employees.AddAsync(ada);
        await app.WorkWeekAsync(ada.Id, 13m);
        await app.PayrollService.FinalizeAsync(Sunday);

        var next = await app.PayrollService.CheckAsync(Sunday.AddDays(7));
        await app.PayrollService.ReopenAsync(Sunday, "Look again");
        var first = await app.PayrollService.CheckAsync(Sunday);

        Assert.Equal(["Ada Lovelace's pay is $0.00.", "Ada Lovelace has no hours worked in the week of Sep 13."], next.Select(c => c.Message));
        Assert.Contains("Ada Lovelace worked 65 hours in the week of Sep 6.", first.Select(c => c.Message));
        Assert.Contains(first, c => c.Message.StartsWith("This is the first pay period"));
    }

    [Fact]
    public async Task Checking_a_period_points_out_a_vacation_payout_but_not_a_salary_without_hours()
    {
        var app = new TestApp(now: new DateTime(2027, 1, 4, 9, 0, 0));
        await app.AddSalariedAsync();
        await app.PayrollService.FinalizeAsync(new DateOnly(2026, 12, 20));

        Assert.Equal(["Grace Hopper will be paid $3,750.00 for 15 unused vacation days."],
            (await app.PayrollService.CheckAsync(new DateOnly(2026, 12, 31))).Select(c => c.Message));
    }

    [Fact]
    public async Task A_reopened_period_can_be_corrected_and_finalized_again()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync(20m);
        await app.PayrollService.FinalizeAsync(Sunday);

        var reopened = await app.PayrollService.ReopenAsync(Sunday, "  Forgot Ada's hours ");
        await app.WorkWeekAsync(ada.Id, 8m);
        var again = await app.PayrollService.FinalizeAsync(Sunday);

        Assert.False(reopened.IsLocked);
        Assert.Equal(800m, again.Run.TotalGrossPay);
        Assert.Equal([0, 1], app.Reports.Written.Select(r => r.CorrectionNumber));
        var record = Assert.Single(app.Runs.Reopenings);
        Assert.Equal(("Forgot Ada's hours", 0m, app.Clock.Now), (record.Reason, record.GrossPay, record.ReopenedAt));
    }

    [Fact]
    public async Task Only_the_latest_finalized_period_can_be_reopened_and_only_with_a_reason()
    {
        var app = new TestApp();
        await app.PayrollService.FinalizeAsync(Sunday);
        await app.PayrollService.FinalizeAsync(Sunday.AddDays(7));

        await Assert.ThrowsAsync<DomainException>(() => app.PayrollService.ReopenAsync(Sunday, "Why not"));
        await Assert.ThrowsAsync<DomainException>(() => app.PayrollService.ReopenAsync(Sunday.AddDays(7), " "));
        await Assert.ThrowsAsync<DomainException>(() => app.PayrollService.ReopenAsync(Sunday.AddDays(14), "Not finalized"));
        Assert.Equal(2, app.Runs.Items.Count);
    }

    [Fact]
    public async Task A_period_finalized_under_an_earlier_schedule_cannot_be_reopened()
    {
        var app = new TestApp();
        await app.PayrollService.FinalizeAsync(Sunday);
        await app.SettingsService.ChangeScheduleAsync(new ScheduleInput(Domain.Payroll.PayFrequency.Monthly));

        await Assert.ThrowsAsync<DomainException>(() => app.PayrollService.ReopenAsync(Sunday, "Too late"));
    }

    // Pay changes

    [Fact]
    public async Task A_raise_does_not_change_pay_for_earlier_weeks()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync(20m);
        await app.WorkWeekAsync(ada.Id, 8m, ThisPeriod.AddDays(-7));

        var updated = await app.EmployeeService.UpdateAsync(ada.Id, Input(ada) with { CompensationAmount = 25m });

        Assert.Equal(800m, await GrossAsync(app, ThisPeriod.AddDays(-7)));
        Assert.Equal(25m, (await app.PayrollService.GetRunAsync(ThisPeriod)).Statements.Single().HourlyRate);
        Assert.Equal(ThisPeriod, updated.PayStartsOn);
    }

    [Fact]
    public async Task A_raise_can_start_in_an_earlier_open_period_or_correct_the_pay_since_hiring()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync(20m);
        await app.WorkWeekAsync(ada.Id, 8m);
        await app.WorkWeekAsync(ada.Id, 8m, Sunday.AddDays(7));

        await app.EmployeeService.UpdateAsync(ada.Id, Input(ada) with { CompensationAmount = 25m, PayStartsOn = Sunday.AddDays(7) });
        Assert.Equal((800m, 1000m), (await GrossAsync(app, Sunday), await GrossAsync(app, Sunday.AddDays(7))));

        await app.EmployeeService.UpdateAsync(ada.Id, Input(ada) with { CompensationAmount = 30m, PayStartsOn = ada.HireDate });
        Assert.Equal((1200m, 1200m), (await GrossAsync(app, Sunday), await GrossAsync(app, Sunday.AddDays(7))));
    }

    [Fact]
    public async Task New_pay_starts_with_a_pay_period_that_is_not_finalized()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync(20m);
        await app.PayrollService.FinalizeAsync(Sunday);
        var raise = Input(ada) with { CompensationAmount = 25m };

        await Assert.ThrowsAsync<DomainException>(() => app.EmployeeService.UpdateAsync(ada.Id, raise with { PayStartsOn = Sunday }));
        await Assert.ThrowsAsync<DomainException>(() => app.EmployeeService.UpdateAsync(ada.Id, raise with { PayStartsOn = Sunday.AddDays(9) }));

        var starts = await app.EmployeeService.ListPayStartsAsync(ada.Id);
        Assert.Equal([ThisPeriod.AddDays(7), ThisPeriod, ThisPeriod.AddDays(-7), Sunday.AddDays(7)], starts.Starts);
        Assert.Equal(ThisPeriod, starts.Default);
    }

    [Fact]
    public async Task Pay_starts_include_the_hire_date_until_a_period_is_finalized()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync();

        Assert.Equal(ada.HireDate, (await app.EmployeeService.ListPayStartsAsync(ada.Id)).Starts[^1]);
    }

    [Fact]
    public async Task Saving_an_employee_without_a_pay_change_keeps_the_pay_history()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync(20m);
        var raised = await app.EmployeeService.UpdateAsync(ada.Id, Input(ada) with { CompensationAmount = 25m });

        var renamed = await app.EmployeeService.UpdateAsync(ada.Id, Input(raised) with { LastName = "King", PayStartsOn = Sunday });

        Assert.Equal(ThisPeriod, renamed.PayStartsOn);
    }

    [Fact]
    public async Task Changing_to_part_time_needs_later_days_off_cancelled_first()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync();
        var sick = app.CurrentSettings.TimeOffTypes.Single(t => t.Name == "Sick").Id;
        await app.TimeOffService.BookAsync(ada.Id, ThisPeriod.AddDays(-5), sick);
        var day = await app.TimeOffService.BookAsync(ada.Id, ThisPeriod.AddDays(3), sick);
        var partTime = Input(ada) with { EmploymentType = EmploymentType.PartTime };

        await Assert.ThrowsAsync<DomainException>(() => app.EmployeeService.UpdateAsync(ada.Id, partTime));
        await app.TimeOffService.CancelAsync(day.Id);
        await app.EmployeeService.UpdateAsync(ada.Id, partTime);

        Assert.Equal(160m, await GrossAsync(app, ThisPeriod.AddDays(-7))); // the earlier sick day is still paid
        await Assert.ThrowsAsync<DomainException>(() => app.TimeOffService.BookAsync(ada.Id, ThisPeriod.AddDays(3), sick));
    }

    // Reports, logos, and backups

    [Fact]
    public async Task A_period_stays_open_if_its_report_cannot_be_written()
    {
        var app = new TestApp();
        await app.AddHourlyAsync();
        app.Reports.Failure = new IOException("The file is open in another program.");

        await Assert.ThrowsAsync<IOException>(() => app.PayrollService.FinalizeAsync(Sunday));
        Assert.Empty(app.Runs.Items);

        app.Reports.Failure = null;
        Assert.True((await app.PayrollService.FinalizeAsync(Sunday)).Run.IsLocked);
    }

    [Fact]
    public async Task A_damaged_logo_is_refused_when_it_is_chosen()
    {
        var app = new TestApp();
        byte[] damaged = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0xBA];
        var general = new GeneralSettingsInput(new ScheduleInput(Domain.Payroll.PayFrequency.Weekly), 10, 40m, true, null, damaged, 10);

        await Assert.ThrowsAsync<DomainException>(() => app.SettingsService.SaveGeneralAsync(general));
        await Assert.ThrowsAsync<DomainException>(() => app.SettingsService.SetCompanyLogoAsync(damaged));
        Assert.Equal(0, app.Settings.SaveCount);
    }

    [Fact]
    public async Task The_database_is_backed_up_before_finalizing_and_reopening()
    {
        var app = new TestApp();
        await app.PayrollService.FinalizeAsync(Sunday);
        Assert.Single(app.Backup.Calls);

        await app.PayrollService.ReopenAsync(Sunday, "Correct it");
        Assert.Equal(2, app.Backup.Calls.Count);
    }
}
