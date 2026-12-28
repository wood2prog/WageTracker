using WageTracker.Application.Settings;
using WageTracker.Domain.Calendar;
using WageTracker.Domain.Payroll;
using WageTracker.WinForms.Common;
using WageTracker.WinForms.Home;

namespace WageTracker.WinForms.Setup;

/// <summary>Asks how often people are paid, and shows the pay period that makes today part of.</summary>
internal sealed class ScheduleStep : StepPage
{
    private readonly RadioButton _weekly = Option("Every week");
    private readonly RadioButton _biWeekly = Option("Every two weeks");
    private readonly RadioButton _monthly = Option("Once a month");
    private readonly Label _whichWeeks = Build.Text("Which two weeks are you in now?");
    private readonly ComboBox _anchor = Build.DropDown(260);
    private readonly FlowLayoutPanel _anchorRow;
    private readonly Label _result = SetupText.Label();
    private readonly DateOnly _today;

    public ScheduleStep(DateOnly today)
    {
        _today = today;
        Explain("How often do you pay people?",
            "Each stretch of time you pay for is a pay period. Its weeks run from Sunday through Saturday.");

        var thisWeek = WorkWeek.Containing(today).Start;
        _anchor.AccessibleName = _whichWeeks.Text;
        _anchor.SetChoices(new[] { thisWeek, thisWeek.AddDays(-7) }
            .Select(start => new Choice<DateOnly>(Formats.Period(start, start.AddDays(13)), start)));
        _anchor.SelectedIndex = 0;
        _anchorRow = Build.Bar(_whichWeeks, _anchor);
        _anchorRow.Padding = new Padding(24, 0, 0, 4);

        _weekly.Checked = true;
        foreach (var option in new[] { _weekly, _biWeekly, _monthly })
            option.CheckedChanged += (_, _) => ShowResult();
        _anchor.SelectedIndexChanged += (_, _) => ShowResult();
        ShowResult();

        Compose([_weekly, _biWeekly, _anchorRow, _monthly, _result], Build.Primary("Next: payday", (_, _) => Next?.Invoke()));
    }

    public event Action? Next;

    public ScheduleInput Schedule =>
        _biWeekly.Checked ? new(PayFrequency.BiWeekly, _anchor.SelectedValue<DateOnly>())
        : _monthly.Checked ? new(PayFrequency.Monthly)
        : new(PayFrequency.Weekly);

    private void ShowResult()
    {
        _anchorRow.Visible = _biWeekly.Checked;
        var period = SettingsService.PreviewPeriod(Schedule, payoutDayOfMonth: 1, _today);
        _result.Text = $"The pay period you're in now is {Formats.Period(period.Start, period.End)}." +
            (_monthly.Checked
                ? "\nA month is made of whole weeks: it starts on its first Sunday and can end a few days into the next month."
                : "");
    }

    private static RadioButton Option(string text) =>
        new() { Text = text, AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(4, 5, 0, 5) };
}

/// <summary>Asks which day of the month people are paid, with an example.</summary>
internal sealed class PaydayStep : StepPage
{
    private readonly NumericUpDown _day = Build.Number(1, PayrollSettings.MaxPayoutDayOfMonth, width: 70);
    private readonly Label _result = SetupText.Label();
    private readonly DateOnly _today;
    private ScheduleInput _schedule = new(PayFrequency.Weekly);

    public PaydayStep(DateOnly today)
    {
        _today = today;
        Explain("What day of the month is payday?",
            $"Choose a day from 1 to {PayrollSettings.MaxPayoutDayOfMonth}, so that it comes around every month.");
        _day.AccessibleName = "Payday, day of the month";
        _day.ValueChanged += (_, _) => ShowResult();
        Compose([Build.Bar(Build.Text("Day of the month"), _day), _result],
            Build.Primary("Next: holidays", (_, _) => Next?.Invoke()),
            Build.Button("Back", (_, _) => Back?.Invoke()));
    }

    public event Action? Next;

    public event Action? Back;

    public int Day => (int)_day.Value;

    public void Show(ScheduleInput schedule)
    {
        _schedule = schedule;
        ShowResult();
    }

    private void ShowResult()
    {
        var period = SettingsService.PreviewPeriod(_schedule, Day, _today);
        _result.Text = $"Work done {Formats.Period(period.Start, period.End)} is paid on {Formats.Date(period.PayoutDate)}.\n" +
            "Each pay period is paid on the first payday after it ends" +
            (_schedule.Frequency == PayFrequency.Monthly ? "." : ", so one payday can cover several pay periods.");
    }
}

/// <summary>Offers the common holidays to tick.</summary>
internal sealed class HolidaysStep : StepPage
{
    private readonly CheckedListBox _list = new()
    {
        Dock = DockStyle.Fill,
        CheckOnClick = true,
        IntegralHeight = false,
        BorderStyle = BorderStyle.FixedSingle,
        AccessibleName = "Paid holidays",
    };

    public HolidaysStep(DateOnly today)
    {
        Explain("Which holidays do you give as paid days off?",
            "Full-time people are paid for each one you tick. Untick any you don't give. " +
            "You can add others, or change the day you observe one that falls on a weekend, later in Settings.");
        foreach (var holiday in HolidayService.ListCommon(today))
            _list.Items.Add(new Choice<CommonHolidayDto>($"{holiday.Name}  ({Formats.Date(holiday.NextDate)})", holiday), holiday.IsUsual);
        Compose([_list],
            Build.Primary("Next: people", (_, _) => Next?.Invoke()),
            Build.Button("Back", (_, _) => Back?.Invoke()));
    }

    public event Action? Next;

    public event Action? Back;

    public IReadOnlyList<HolidayInput> Holidays => _list.CheckedItems.Cast<Choice<CommonHolidayDto>>()
        .Select(c => new HolidayInput(c.Value.Name, c.Value.Rule))
        .ToList();
}

/// <summary>Adds the first people. By now the settings are saved, so there is no way back, only the settings page.</summary>
internal sealed class PeopleStep : StepPage
{
    private readonly ListBox _people = new() { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle, SelectionMode = SelectionMode.None, AccessibleName = "People added" };
    private readonly Button _main;
    private readonly Button _other;
    private bool _anyone;

    public PeopleStep()
    {
        // The two buttons change their text rather than swap places with hidden ones, which would lose their order.
        _main = Build.Primary("", (_, _) => (_anyone ? Finish : AddPerson)?.Invoke());
        _other = Build.Button("", (_, _) => (_anyone ? AddPerson : Finish)?.Invoke());
        Compose([_people], _main, _other, Build.Button("More options...", (_, _) => MoreOptions?.Invoke()));
        Show([]);
    }

    public event Action? AddPerson;

    public event Action? Finish;

    public event Action? MoreOptions;

    public void Show(IReadOnlyList<string> names)
    {
        _anyone = names.Count > 0;
        Explain("Who do you pay?",
            "Have each person's pay and the day they started ready. You can add, change, or delete people later.\n" +
            "Your answers so far are saved. More options has the rest, already filled in with the usual choices: overtime, " +
            "your company name and logo for the report, and backups.");
        _people.Items.Clear();
        _people.Items.AddRange([.. names]);
        _people.Visible = _anyone;
        _main.Text = _anyone ? "Start using WageTracker" : "Add a person...";
        _other.Text = _anyone ? "Add another person..." : "Do this later";
    }
}

internal static class SetupText
{
    /// <summary>Text that says what an answer means, set off from the question.</summary>
    public static Label Label() => new()
    {
        AutoSize = true,
        Dock = DockStyle.Top,
        BackColor = Theme.Good,
        Padding = new Padding(10),
        MaximumSize = new Size(640, 0),
    };
}
