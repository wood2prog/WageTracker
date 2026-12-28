using WageTracker.Application.TimeTracking;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.TimeTracking;

/// <summary>Adds one shift: the day it started, its start and end, and any unpaid break.</summary>
internal sealed class TimeEntryForm : DialogForm
{
    private readonly Func<DateTime, DateTime, int, Task> _save;
    private readonly DateTimePicker _date = Build.DatePicker(180);
    private readonly TextBox _start = TimeBox("Start");
    private readonly TextBox _end = TimeBox("End");
    private readonly TextBox _break = TimeBox("Unpaid break in minutes");
    private readonly Label _length = Build.Text();

    /// <param name="save">Saves the start, end, and break minutes through the time entry service.</param>
    public TimeEntryForm(string title, ShiftSuggestionDto suggestion, Func<DateTime, DateTime, int, Task> save)
        : base(title)
    {
        _save = save;
        _date.SetDate(DateOnly.FromDateTime(suggestion.Start));
        _start.Text = Formats.Time(suggestion.Start);
        _end.Text = Formats.Time(suggestion.End);
        _break.Text = suggestion.BreakMinutes == 0 ? "" : $"{suggestion.BreakMinutes}";
        _date.ValueChanged += (_, _) => ShowLength();
        foreach (var box in new[] { _start, _end, _break })
            box.TextChanged += (_, _) => ShowLength();

        Field("Day", _date);
        Field("Start", _start);
        Field("End", _end);
        Field("Unpaid break", Build.Row(_break, Build.Text("minutes")));
        Field("Hours worked", _length);
        Note("Type times like 8, 8:30, or 4:30 pm. If the end is earlier than the start, the shift ended the next day.");
        ShowLength();
    }

    /// <summary>The day the shift started, once the dialog closes with OK.</summary>
    public DateOnly Day => _date.ToDateOnly();

    protected override Task SaveAsync()
    {
        var shift = ShiftText.Read(Day, _start.Text, _end.Text, _break.Text);
        return _save(shift.Start, shift.End, shift.BreakMinutes);
    }

    private void ShowLength()
    {
        try
        {
            var shift = ShiftText.Read(Day, _start.Text, _end.Text, _break.Text);
            var hours = Domain.Common.Rounding.Hours((decimal)(shift.End - shift.Start).TotalHours - shift.BreakMinutes / 60m);
            _length.Text = Formats.Hours(hours) + (shift.End.Date > shift.Start.Date ? $", ending {shift.End:dddd}" : "");
        }
        catch (InputException)
        {
            _length.Text = "";
        }
    }

    private static TextBox TimeBox(string name) => new() { Width = 90, TextAlign = HorizontalAlignment.Right, AccessibleName = name };
}
