using WageTracker.Application.Employees;
using WageTracker.Application.Payroll;
using WageTracker.Domain.Common;
using WageTracker.Domain.Employees;
using WageTracker.Domain.TimeOff;
using static WageTracker.Application.Tests.TestApp;

namespace WageTracker.Application.Tests;

/// <summary>What the guided path shows. Today is Tuesday, September 29, 2026, in the week of Sunday the 27th.</summary>
public class PayrollPathTests
{
    private static readonly DateOnly LastPeriod = Sunday.AddDays(14);
    private static readonly DateOnly ThisPeriod = Sunday.AddDays(21);

    // Which period

    [Fact]
    public async Task Without_hours_it_starts_with_the_last_period_and_offers_the_current_one()
    {
        var app = new TestApp();
        await app.AddHourlyAsync();

        var path = await app.PayrollService.GetPathAsync();
        var other = await app.PayrollService.GetPathAsync(startWith: path.OtherStart);

        Assert.Equal((LastPeriod, true, ThisPeriod), (path.Run.Start, path.HasEnded, path.OtherStart));
        Assert.Equal((ThisPeriod, false, LastPeriod), (other.Run.Start, other.HasEnded, other.OtherStart));
        Assert.Equal(ThisPeriod.AddDays(7), other.ReadyOn);
    }

    [Fact]
    public async Task It_starts_with_the_current_period_when_nobody_was_employed_before()
    {
        var app = new TestApp();
        Assert.Equal(ThisPeriod, (await app.PayrollService.GetPathAsync()).Run.Start);

        await app.EmployeeService.CreateAsync(new EmployeeInput("Bo", "New", new DateOnly(1990, 1, 1), ThisPeriod.AddDays(1), null,
            EmploymentType.PartTime, CompensationType.Hourly, 15m, false, 50m, 0));
        var path = await app.PayrollService.GetPathAsync();

        Assert.Equal((ThisPeriod, null), (path.Run.Start, path.OtherStart));
    }

    [Fact]
    public async Task It_shows_the_first_period_with_hours_then_each_next_one()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync();
        await app.WorkWeekAsync(ada.Id, 8m);
        await app.WorkWeekAsync(ada.Id, 8m, LastPeriod);

        Assert.Equal((Sunday, null), await StartAsync(ThisPeriod));
        await app.PayrollService.FinalizeAsync(Sunday);
        await app.PayrollService.SetSentAsync(Sunday, sent: true);
        Assert.Equal((Sunday.AddDays(7), null), await StartAsync(null));

        async Task<(DateOnly, DateOnly?)> StartAsync(DateOnly? startWith)
        {
            var path = await app.PayrollService.GetPathAsync(startWith);
            return (path.Run.Start, path.OtherStart);
        }
    }

    // Sending

    [Fact]
    public async Task A_finalized_period_stays_until_it_is_sent_or_put_off()
    {
        var app = new TestApp();
        await app.AddHourlyAsync();
        await app.PayrollService.FinalizeAsync(LastPeriod);

        var send = await app.PayrollService.GetPathAsync();
        Assert.True(send.Run.IsLocked && send.CanReopen);
        Assert.Equal(LastPeriod, send.Run.Start);

        var later = await app.PayrollService.GetPathAsync(sendLater: true);
        Assert.Equal((ThisPeriod, new PeriodDto(LastPeriod, LastPeriod.AddDays(6))), (later.Run.Start, later.Unsent));

        await app.PayrollService.SetSentAsync(LastPeriod, sent: true);
        var next = await app.PayrollService.GetPathAsync();
        Assert.Equal((ThisPeriod, null), (next.Run.Start, next.Unsent));
        Assert.Equal(app.Clock.Now, (await app.PayrollService.GetRunAsync(LastPeriod)).SentAt);

        await app.PayrollService.SetSentAsync(LastPeriod, sent: false);
        Assert.Equal(LastPeriod, (await app.PayrollService.GetPathAsync()).Run.Start);
    }

    [Fact]
    public async Task The_oldest_unsent_period_comes_first_but_only_the_latest_can_be_reopened()
    {
        var app = new TestApp();
        await app.PayrollService.FinalizeAsync(Sunday);
        await app.PayrollService.FinalizeAsync(Sunday.AddDays(7));

        var path = await app.PayrollService.GetPathAsync();

        Assert.Equal((Sunday, false), (path.Run.Start, path.CanReopen));
    }

    [Fact]
    public async Task An_open_period_cannot_be_marked_as_sent()
    {
        var app = new TestApp();
        await Assert.ThrowsAsync<DomainException>(() => app.PayrollService.SetSentAsync(Sunday, sent: true));
    }

    [Fact]
    public async Task The_report_is_written_again_only_if_it_is_gone()
    {
        var app = new TestApp();
        await app.PayrollService.FinalizeAsync(Sunday);

        await app.PayrollService.LocateReportAsync(Sunday);
        Assert.Single(app.Reports.Written);

        app.Reports.FilesAreGone = true;
        Assert.Equal("report-2026-09-06.pdf", await app.PayrollService.LocateReportAsync(Sunday));
        Assert.Equal(2, app.Reports.Written.Count);
    }

    // Checks

    [Fact]
    public async Task An_answered_check_stays_answered_until_its_figures_change()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync(recording: TimeRecording.Weekly);
        await app.TimeEntryService.SetWeeklyHoursAsync(ada.Id, Sunday, 75m);

        var check = await LongWeekAsync();
        Assert.Equal((ada.Id, Sunday, false), (check.EmployeeId, check.WeekStart, check.IsAnswered));
        await app.PayrollService.AnswerCheckAsync(Sunday, check.Key, isFine: true);
        Assert.True((await LongWeekAsync()).IsAnswered);

        await app.TimeEntryService.SetWeeklyHoursAsync(ada.Id, Sunday, 80m);
        Assert.False((await LongWeekAsync()).IsAnswered);
        await Assert.ThrowsAsync<DomainException>(() => app.PayrollService.AnswerCheckAsync(Sunday, check.Key, isFine: true));

        await app.TimeEntryService.SetWeeklyHoursAsync(ada.Id, Sunday, 75m);
        await app.PayrollService.AnswerCheckAsync(Sunday, check.Key, isFine: false);
        Assert.False((await LongWeekAsync()).IsAnswered);

        async Task<PayrollCheckDto> LongWeekAsync() =>
            (await app.PayrollService.CheckAsync(Sunday)).Single(c => c.Kind == PayrollCheckKind.LongWeek);
    }

    [Fact]
    public async Task Overtime_under_time_and_a_half_is_asked_about_only_if_there_is_overtime()
    {
        var app = new TestApp();
        var ada = await app.EmployeeService.CreateAsync(new EmployeeInput("Ada", "Lovelace", null, new DateOnly(2020, 1, 1), null,
            EmploymentType.FullTime, CompensationType.Hourly, 20m, false, 0m, 10, TimeRecording.Weekly));
        await app.TimeEntryService.SetWeeklyHoursAsync(ada.Id, Sunday, 40m);
        Assert.DoesNotContain(await app.PayrollService.CheckAsync(Sunday), c => c.Kind == PayrollCheckKind.LowOvertimeRate);

        await app.TimeEntryService.SetWeeklyHoursAsync(ada.Id, Sunday, 45m);

        var check = Assert.Single(await app.PayrollService.CheckAsync(Sunday), c => c.Kind == PayrollCheckKind.LowOvertimeRate);
        Assert.Equal("Ada Lovelace's overtime is paid at 1 times the regular rate, which is less than time and a half.", check.Message);
    }

    [Fact]
    public async Task Weekly_totals_are_pointed_out_when_overtime_is_paid_by_the_day()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync(recording: TimeRecording.Weekly);
        await app.TimeEntryService.SetWeeklyHoursAsync(ada.Id, Sunday, 36m);
        Assert.DoesNotContain(await app.PayrollService.CheckAsync(Sunday), c => c.Kind == PayrollCheckKind.DailyOvertimeUnknown);

        app.CurrentSettings.SetDailyOvertimeThresholdHours(8m);

        Assert.Single(await app.PayrollService.CheckAsync(Sunday), c => c.Kind == PayrollCheckKind.DailyOvertimeUnknown);
    }

    [Fact]
    public async Task Only_weeks_over_the_chosen_hours_are_asked_about()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync(recording: TimeRecording.Weekly);
        await app.TimeEntryService.SetWeeklyHoursAsync(ada.Id, Sunday, 70m);
        Assert.False(await AsksAsync());

        await app.PreferencesService.SaveAsync(await app.PreferencesService.GetAsync() with { LongWeekHours = 69 });
        Assert.True(await AsksAsync());

        async Task<bool> AsksAsync() => (await app.PayrollService.CheckAsync(Sunday)).Any(c => c.Kind == PayrollCheckKind.LongWeek);
    }

    [Fact]
    public async Task Checks_are_done_once_each_is_answered()
    {
        var app = new TestApp();
        await app.AddHourlyAsync();

        foreach (var check in (await app.PayrollService.GetPathAsync()).Checks)
            await app.PayrollService.AnswerCheckAsync(LastPeriod, check.Key, isFine: true);

        var path = await app.PayrollService.GetPathAsync();
        Assert.Equal([PayrollCheckKind.FirstPeriod, PayrollCheckKind.NoHours], path.Checks.Select(c => c.Kind));
        Assert.True(path.ChecksAreDone);
    }

    [Fact]
    public async Task Missing_hours_are_not_pointed_out_before_the_week_is_over()
    {
        var app = new TestApp();
        await app.AddHourlyAsync();

        Assert.DoesNotContain(await app.PayrollService.CheckAsync(ThisPeriod), c => c.Kind == PayrollCheckKind.NoHours);
    }

    // The team's hours

    [Fact]
    public async Task The_team_lists_everyones_hours_and_what_else_counts()
    {
        var app = new TestApp();
        app.CurrentSettings.Holidays.Add("Labor Day", HolidayRule.NthWeekday(9, DayOfWeek.Monday, 1));
        var ada = await app.AddHourlyAsync(recording: TimeRecording.Weekly);
        var grace = await app.AddSalariedAsync(overtimeEligible: false);
        await app.TimeEntryService.SetWeeklyHoursAsync(ada.Id, Sunday, 30.5m);
        await app.TimeOffService.BookAsync(grace.Id, Sunday.AddDays(2), app.CurrentSettings.VacationType.Id);

        var team = await app.TeamHoursService.ListAsync(Sunday);

        Assert.Equal(["Ada Lovelace", "Grace Hopper"], team.Select(m => m.Name));
        Assert.Equal([true, false], team.Select(m => m.NeedsHours));
        Assert.Equal((30.5m, true, true), (team[0].Weeks[0].Hours, team[0].Weeks[0].CanEnterTotal, team[0].Weeks[0].CanAddTime));
        Assert.False(team[1].Weeks[0].CanEnterTotal); // entered by the day
        Assert.Equal(["Labor Day"], team[0].DaysOff.Select(d => d.Name));
        Assert.Equal(["Labor Day", "Vacation"], team[1].DaysOff.Select(d => d.Name));

        await app.PayrollService.FinalizeAsync(Sunday);
        Assert.All(await app.TeamHoursService.ListAsync(Sunday), m => Assert.False(m.Weeks[0].CanAddTime || m.Weeks[0].CanEnterTotal));
    }
}
