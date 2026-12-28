using WageTracker.Domain.Common;
using WageTracker.Domain.Employees;

namespace WageTracker.Application.Tests;

/// <summary>The helpers for typing a week of shifts: the week's days, suggested times, and copying the week before.</summary>
public class ShiftEntryTests
{
    private static readonly DateOnly Sunday = TestApp.Sunday;

    private static DateTime At(int day, double hour) => Sunday.AddDays(day).ToDateTime(TimeOnly.MinValue).AddHours(hour);

    [Fact]
    public async Task A_break_is_taken_off_the_pay()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync(20m, EmploymentType.PartTime);

        await app.TimeEntryService.RecordAsync(ada.Id, At(1, 8), At(1, 16.5), 30);

        Assert.Equal(160m, (await app.PayrollService.GetRunAsync(Sunday)).Statements.Single().GrossPay);
    }

    [Fact]
    public async Task A_week_lists_each_day_with_its_shifts_and_why_some_have_none()
    {
        var app = new TestApp(new DateTime(2026, 9, 10, 12, 0, 0)); // Thursday
        var ada = await app.AddHourlyAsync();
        await app.TimeEntryService.RecordAsync(ada.Id, At(-1, 22), At(0, 2));
        await app.TimeEntryService.RecordAsync(ada.Id, At(1, 8), At(1, 12));
        await app.TimeEntryService.RecordAsync(ada.Id, At(1, 13), At(1, 17));
        await app.TimeOffService.BookAsync(ada.Id, Sunday.AddDays(2), app.CurrentSettings.VacationType.Id);

        var days = await app.TimeEntryService.ListDaysAsync(ada.Id, Sunday);

        Assert.Equal(8, days.Count); // Saturday's shift that ran into the week comes first
        Assert.False(days[0].CanChange);
        Assert.Equal([1, 0, 2, 0, 0, 0, 0, 0], days.Select(d => d.Shifts.Count));
        Assert.Equal("Vacation", days[3].Note);
        Assert.Equal([true, true, true, true, true, false, false], days.Skip(1).Select(d => d.CanAdd));
    }

    [Fact]
    public async Task The_next_shift_is_suggested_with_the_usual_times()
    {
        var app = new TestApp(new DateTime(2026, 9, 9, 14, 40, 0)); // Wednesday afternoon
        var ada = await app.AddHourlyAsync();

        Assert.Equal(At(1, 8), (await app.TimeEntryService.SuggestAsync(ada.Id, Sunday)).Start);
        await app.TimeEntryService.RecordAsync(ada.Id, At(1, 9), At(1, 17), 30);

        var tuesday = await app.TimeEntryService.SuggestAsync(ada.Id, Sunday);
        Assert.Equal((At(2, 9), At(2, 17), 30), (tuesday.Start, tuesday.End, tuesday.BreakMinutes));
        await app.TimeEntryService.RecordAsync(ada.Id, tuesday.Start, tuesday.End);

        // Today's shift isn't over, so the suggestion ends now.
        var today = await app.TimeEntryService.SuggestAsync(ada.Id, Sunday);
        Assert.Equal((At(3, 9), At(3, 14.5)), (today.Start, today.End));
        await app.TimeEntryService.RecordAsync(ada.Id, today.Start, today.End);
    }

    [Fact]
    public async Task Copying_a_week_leaves_out_days_off_and_days_to_come()
    {
        var app = new TestApp(new DateTime(2026, 9, 17, 12, 0, 0)); // Thursday noon of the second week
        var ada = await app.AddHourlyAsync();
        await app.WorkWeekAsync(ada.Id, 8m);
        await app.TimeOffService.BookAsync(ada.Id, Sunday.AddDays(8), app.CurrentSettings.VacationType.Id);

        var copied = await app.TimeEntryService.CopyPreviousWeekAsync(ada.Id, Sunday.AddDays(7));

        Assert.Equal(16m, copied.Hours); // Tuesday and Wednesday
        Assert.Equal(["Mon, Sep 14: Vacation", "Thu, Sep 17: not worked yet", "Fri, Sep 18: not worked yet"], copied.Skipped);
        await Assert.ThrowsAsync<DomainException>(() => app.TimeEntryService.CopyPreviousWeekAsync(ada.Id, Sunday.AddDays(7)));
    }

    [Fact]
    public async Task Copying_for_everyone_fills_in_only_people_without_hours()
    {
        var app = new TestApp();
        var weekly = await app.AddHourlyAsync(recording: TimeRecording.Weekly);
        var daily = await app.AddHourlyAsync();
        var done = await app.AddHourlyAsync(recording: TimeRecording.Weekly);
        await app.TimeEntryService.SetWeeklyHoursAsync(weekly.Id, Sunday, 38m);
        await app.WorkWeekAsync(daily.Id, 7m);
        await app.TimeEntryService.SetWeeklyHoursAsync(done.Id, Sunday, 40m);
        await app.TimeEntryService.SetWeeklyHoursAsync(done.Id, Sunday.AddDays(7), 12m);

        var copied = await app.TimeEntryService.CopyPreviousWeekForEveryoneAsync(Sunday.AddDays(7));

        Assert.Equal([35m, 38m], copied.Select(c => c.Hours).Order());
        Assert.Equal(12m, await app.TimeEntryService.HoursWorkedAsync(done.Id, Sunday.AddDays(7), Sunday.AddDays(13)));
    }

    [Fact]
    public async Task Hours_cannot_be_copied_into_an_approved_period()
    {
        var app = new TestApp();
        var ada = await app.AddHourlyAsync();
        await app.WorkWeekAsync(ada.Id, 8m);
        await app.PayrollService.FinalizeAsync(Sunday);
        await app.PayrollService.FinalizeAsync(Sunday.AddDays(7));

        await Assert.ThrowsAsync<DomainException>(() => app.TimeEntryService.CopyPreviousWeekForEveryoneAsync(Sunday.AddDays(7)));
    }

    [Fact]
    public async Task Only_people_with_paid_time_off_can_book_it()
    {
        var app = new TestApp();
        var full = await app.AddHourlyAsync();
        var part = await app.AddHourlyAsync(type: EmploymentType.PartTime);

        Assert.DoesNotContain(await app.TimeOffService.ListBookableTypesAsync(full.Id, Sunday, Sunday.AddDays(6)), t => t.Name == "Holiday");
        Assert.Empty(await app.TimeOffService.ListBookableTypesAsync(part.Id, Sunday, Sunday.AddDays(6)));
    }
}
