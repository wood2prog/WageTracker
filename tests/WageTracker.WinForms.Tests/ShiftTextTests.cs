using WageTracker.WinForms.Common;
using WageTracker.WinForms.TimeTracking;

namespace WageTracker.WinForms.Tests;

public class ShiftTextTests
{
    private static readonly DateOnly Monday = new(2026, 9, 7);

    [Theory]
    [InlineData("8", 8, 0)]
    [InlineData("8:05", 8, 5)]
    [InlineData("830", 8, 30)]
    [InlineData("1630", 16, 30)]
    [InlineData("8am", 8, 0)]
    [InlineData("4:30 PM", 16, 30)]
    [InlineData("4 p.m.", 16, 0)]
    [InlineData("12am", 0, 0)]
    [InlineData("12pm", 12, 0)]
    [InlineData("0:15", 0, 15)]
    public void Times_are_read_the_way_people_type_them(string text, int hour, int minute)
    {
        Assert.True(ShiftText.TryParseTime(text, out var time, out _));
        Assert.Equal(new TimeOnly(hour, minute), time);
    }

    [Theory]
    [InlineData("")]
    [InlineData("soon")]
    [InlineData("24:00")]
    [InlineData("8:60")]
    [InlineData("8:5")]
    [InlineData("13pm")]
    [InlineData("0am")]
    [InlineData("pm")]
    public void Bad_times_are_refused(string text) => Assert.False(ShiftText.TryParseTime(text, out _, out _));

    [Theory]
    [InlineData("8", "4:30", 8.5)] // the afternoon
    [InlineData("8", "9:30", 1.5)]
    [InlineData("9", "12", 3)]
    [InlineData("10pm", "6", 8)] // the next morning
    [InlineData("8pm", "12", 4)]
    [InlineData("8 am", "7 am", 23)]
    [InlineData("8 am", "8 am", 24)]
    public void The_end_is_after_the_start(string start, string end, double hours)
    {
        var shift = ShiftText.Read(Monday, start, end, "");

        Assert.Equal(TimeSpan.FromHours(hours), shift.End - shift.Start);
        Assert.Equal(0, shift.BreakMinutes);
    }

    [Fact]
    public void A_break_is_whole_minutes()
    {
        Assert.Equal(45, ShiftText.Read(Monday, "8", "5", " 45 ").BreakMinutes);
        Assert.Throws<InputException>(() => ShiftText.Read(Monday, "8", "5", "half an hour"));
    }
}
