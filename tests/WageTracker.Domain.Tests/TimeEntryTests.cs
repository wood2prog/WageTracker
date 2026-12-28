using WageTracker.Domain.Common;
using WageTracker.Domain.Employees;
using WageTracker.Domain.TimeTracking;

namespace WageTracker.Domain.Tests;

public class TimeEntryTests
{
    private static readonly Employee Worker = TestData.Hourly();
    private static readonly DateTime Now = new(2026, 9, 29, 17, 0, 0);
    private static readonly DateTime Morning = new(2026, 9, 28, 8, 0, 0);

    [Fact]
    public void Records_a_valid_entry()
    {
        var entry = TimeEntry.Record(Worker, Morning, Morning.AddHours(8), 0, [], [], Now);

        Assert.Equal(8m, entry.Hours);
    }

    [Fact]
    public void Must_end_after_it_starts() =>
        Assert.Throws<DomainException>(() => TimeEntry.Record(Worker, Morning, Morning, 0, [], [], Now));

    [Fact]
    public void Cannot_be_longer_than_24_hours() =>
        Assert.Throws<DomainException>(() => TimeEntry.Record(Worker, Morning, Morning.AddHours(24.5), 0, [], [], Now));

    [Fact]
    public void Cannot_end_in_the_future() =>
        Assert.Throws<DomainException>(() => TimeEntry.Record(Worker, Now.AddHours(-1), Now.AddMinutes(1), 0, [], [], Now));

    [Fact]
    public void Cannot_overlap_another_entry_for_the_same_employee()
    {
        var existing = TimeEntry.Record(Worker, Morning, Morning.AddHours(4), 0, [], [], Now);

        Assert.Throws<DomainException>(() =>
            TimeEntry.Record(Worker, Morning.AddHours(3), Morning.AddHours(7), 0, [existing], [], Now));
    }

    [Fact]
    public void Back_to_back_entries_and_other_employees_entries_do_not_overlap()
    {
        var existing = TimeEntry.Record(Worker, Morning, Morning.AddHours(4), 0, [], [], Now);
        var someoneElse = TimeEntry.Record(TestData.Hourly(), Morning, Morning.AddHours(8), 0, [], [], Now);

        TimeEntry.Record(Worker, Morning.AddHours(4), Morning.AddHours(8), 0, [existing, someoneElse], [], Now);
    }

    [Fact]
    public void Rescheduling_ignores_the_entry_itself_but_checks_the_others()
    {
        var first = TimeEntry.Record(Worker, Morning, Morning.AddHours(4), 0, [], [], Now);
        var second = TimeEntry.Record(Worker, Morning.AddHours(5), Morning.AddHours(8), 0, [first], [], Now);

        first.Reschedule(Worker, Morning.AddHours(1), Morning.AddHours(5), 0, [first, second], [], Now);
        Assert.Throws<DomainException>(() => first.Reschedule(Worker, Morning, Morning.AddHours(6), 0, [first, second], [], Now));
        Assert.Equal(Morning.AddHours(1), first.Start);
    }

    [Fact]
    public void An_unpaid_break_is_taken_off_the_hours()
    {
        var entry = TimeEntry.Record(Worker, Morning, Morning.AddHours(8.5), 30, [], [], Now);

        Assert.Equal(8m, entry.Hours);
        Assert.Throws<DomainException>(() => TimeEntry.Record(Worker, Morning, Morning.AddHours(1), 60, [], [], Now));
        Assert.Throws<DomainException>(() => TimeEntry.Record(Worker, Morning, Morning.AddHours(1), -1, [], [], Now));
    }

    [Fact]
    public void A_break_is_shared_between_the_weeks_a_shift_touches()
    {
        var saturday8pm = new DateTime(2026, 9, 12, 20, 0, 0);
        var entry = new TimeEntry(Guid.NewGuid(), Worker.Id, saturday8pm, saturday8pm.AddHours(8), 60);
        var midnight = new DateTime(2026, 9, 13);

        Assert.Equal(3.5m, entry.HoursWithin(midnight.AddDays(-7), midnight));
        Assert.Equal(3.5m, entry.HoursWithin(midnight, midnight.AddDays(7)));
    }
}
