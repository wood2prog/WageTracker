using WageTracker.Application.Abstractions;
using WageTracker.Application.Employees;
using WageTracker.Application.Settings;
using WageTracker.Application.TimeOff;
using WageTracker.Application.TimeTracking;
using WageTracker.Domain.Calendar;
using WageTracker.Domain.Employees;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.TimeTracking;

/// <summary>
/// One employee's hours and days off for one work week (Sunday through Saturday). Hours are typed in as shifts, or as one
/// weekly total for employees whose hours are entered weekly.
/// </summary>
internal sealed class TimeView : UserControl, IView
{
    private readonly EmployeeService _employees;
    private readonly TimeEntryService _timeEntries;
    private readonly TimeOffService _timeOff;
    private readonly HolidayService _holidays;
    private readonly IClock _clock;

    private readonly ComboBox _employee = Build.DropDown(240);
    private readonly DateTimePicker _weekOf = Build.DatePicker();
    private readonly Label _summary = Build.Text(bold: true);
    private readonly Label _details = Build.Text();
    private readonly TextBox _weeklyHours = new() { Width = 80, TextAlign = HorizontalAlignment.Right };
    private readonly Label _weeklyStatus = Build.Text();
    private readonly FlowLayoutPanel _weeklyBar;
    private readonly FlowLayoutPanel _dailyBar;
    private readonly ShiftGrid _shifts;
    private readonly Button _copyWeek;
    private readonly DataGridView _daysOff;
    private readonly Button _bookDayOff;

    private WorkWeek _week;
    private WorkWeek? _shownWeek;
    private EmployeeDto? _shown;
    private Guid? _startWith;
    private bool _loading;

    public TimeView(EmployeeService employees, TimeEntryService timeEntries, TimeOffService timeOff, HolidayService holidays, IClock clock)
    {
        _employees = employees;
        _timeEntries = timeEntries;
        _timeOff = timeOff;
        _holidays = holidays;
        _clock = clock;
        _week = WorkWeek.Containing(clock.Today);

        // Set before the handler is attached, so building the view doesn't start a load.
        _weekOf.SetDate(_week.Start);
        _employee.SelectedIndexChanged += async (_, _) => { if (!_loading) await ShowEmployeeAsync(); };
        _weekOf.ValueChanged += async (_, _) => { if (!_loading) await ShowWeekAsync(WorkWeek.Containing(_weekOf.ToDateOnly())); };

        _shifts = new ShiftGrid(timeEntries);
        _shifts.Saved += ShowTotalsAsync;

        _weeklyHours.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter)
                return;
            e.SuppressKeyPress = true;
            OnSaveWeeklyHours(this, EventArgs.Empty);
        };
        _weeklyBar = Build.Bar(
            Build.Text("Hours worked this week"), _weeklyHours,
            Build.Button("Save hours", OnSaveWeeklyHours),
            Build.Button("Clear", OnClearWeeklyHours),
            _weeklyStatus);
        _copyWeek = Build.Button("Copy last week", OnCopyWeek);
        var delete = Build.Button("Delete shift", OnDeleteShift);
        delete.Enabled = false;
        _shifts.SelectionChanged += () => delete.Enabled = _shifts.SelectedShift is not null;
        _dailyBar = Build.Bar(
            Build.Text("Type times like 8 and 4:30. Each shift saves as you go to the next one."),
            Build.Button("Add another shift...", OnAddShift), delete);

        _daysOff = Build.Grid()
            .Column("Day", nameof(DayOffRow.Day), 120)
            .Column("Type", nameof(DayOffRow.Type), 120)
            .Column("Hours", nameof(DayOffRow.Hours), 70, right: true)
            .Remember("Days off");

        var cancelDayOff = Build.Button("Cancel day off", OnCancelDayOff);
        _daysOff.EnableWhen<DayOffRow>(_ => true, cancelDayOff);
        var split = Build.Split(
            "Hours and days off",
            Build.Group("Time worked", _weeklyBar, _dailyBar, _shifts),
            Build.Group("Days off", Build.Bar(_bookDayOff = Build.Button("Book day off...", OnBookDayOff), cancelDayOff), _daysOff),
            topShare: 0.68);

        var header = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        header.Controls.Add(Build.Bar(
            Build.Text("Person"), _employee,
            Build.Text("Week of"), _weekOf,
            Build.Button("◀ Previous week", async (_, _) => await ShowWeekAsync(_week.Previous())),
            Build.Button("This week", async (_, _) => await ShowWeekAsync(WorkWeek.Containing(clock.Today))),
            Build.Button("Next week ▶", async (_, _) => await ShowWeekAsync(_week.Next())),
            _copyWeek));
        header.Controls.Add(_summary);
        header.Controls.Add(_details);

        Controls.Add(split);
        Controls.Add(header);
    }

    /// <summary>The employee and week to show when the view first loads.</summary>
    public void StartWith(Guid employeeId, DateOnly date)
    {
        _startWith = employeeId;
        _week = WorkWeek.Containing(date);
        _loading = true;
        _weekOf.SetDate(_week.Start);
        _loading = false;
    }

    /// <summary>Saves what is still being typed.</summary>
    /// <returns>False if it couldn't be saved and the user wants to go back to it.</returns>
    public async Task<bool> CommitAsync() =>
        await _shifts.CommitAsync() || Ui.AskYesNo(this, "A shift you typed isn't saved. Leave without it?");

    private EmployeeDto? Employee => _employee.SelectedValue<EmployeeDto>();

    /// <summary>Reloads the employee list, keeping the selected employee, then the week.</summary>
    public async Task ReloadAsync()
    {
        var selectedId = Employee?.Id ?? _startWith;
        var today = _clock.Today;
        var employees = await _employees.ListAsync();

        _loading = true;
        try
        {
            _employee.SetChoices(employees.Select(e => new Choice<EmployeeDto>(
                e.EndDate < today ? $"{e.LastName}, {e.FirstName} (former)" : $"{e.LastName}, {e.FirstName}", e)));
            _employee.Select(employees.FirstOrDefault(e => e.Id == selectedId) ?? employees.FirstOrDefault(e => !(e.EndDate < today)));
        }
        finally
        {
            _loading = false;
        }
        await LoadWeekAsync();
    }

    private async Task ShowWeekAsync(WorkWeek week)
    {
        if (!await CommitAsync())
            week = _week;
        else
            _week = week;
        _loading = true;
        _weekOf.SetDate(week.Start);
        _loading = false;
        if (week == _shownWeek)
            return;
        await Ui.RunAsync(this, LoadWeekAsync);
    }

    private async Task ShowEmployeeAsync()
    {
        if (await CommitAsync())
        {
            await Ui.RunAsync(this, LoadWeekAsync);
            return;
        }
        _loading = true;
        _employee.Select(_shown);
        _loading = false;
    }

    private async Task LoadWeekAsync()
    {
        (_shown, _shownWeek) = (Employee, _week);
        if (Employee is not { } employee)
        {
            ShowTimeRecording(weekly: false, hasShifts: false);
            _shifts.Show(Guid.Empty, []);
            _daysOff.Bind(Array.Empty<DayOffRow>());
            _bookDayOff.Enabled = false;
            await ShowTotalsAsync();
            return;
        }

        var days = await _timeEntries.ListDaysAsync(employee.Id, _week.Start);
        var weekly = employee.TimeRecording == TimeRecording.Weekly;
        var hasShifts = days.Any(d => d.Shifts.Count > 0);
        _shifts.Show(employee.Id, weekly ? days.Where(d => d.Shifts.Count > 0).ToList() : days);
        _daysOff.Bind((await _timeOff.ListAsync(employee.Id, _week.Start, _week.End)).Select(DayOffRow.From).ToList());
        _bookDayOff.Enabled = (await _timeOff.ListBookableTypesAsync(employee.Id, _week.Start, _week.End)).Count > 0;

        ShowTimeRecording(weekly, hasShifts);
        if (weekly)
        {
            var total = await _timeEntries.GetWeeklyHoursAsync(employee.Id, _week.Start);
            _weeklyHours.Text = total is null ? "" : Formats.Hours(total.Hours);
            _weeklyStatus.Text = hasShifts
                ? "This week already has shifts. Delete them to enter a weekly total."
                : total is null ? "Not entered yet. Type the total, such as 40 or 38:30, and press Enter." : "Saved.";
        }
        await ShowTotalsAsync();
    }

    /// <summary>Shows the week's totals above the grids. They change as shifts are typed.</summary>
    private async Task ShowTotalsAsync()
    {
        var holidays = await _holidays.ListObservedAsync(_week.Start, _week.End);
        var holidayText = holidays.Count == 0
            ? ""
            : "   Company holidays: " + string.Join(", ", holidays.Select(h => $"{h.Name} ({h.Date:ddd MMM d})"));
        if (_shown is not { } employee)
        {
            _summary.Text = $"Week of {Formats.Period(_week.Start, _week.End)}";
            _details.Text = "Add a person under People to enter hours." + holidayText;
            _copyWeek.Enabled = false;
            return;
        }

        // A shift that crosses Saturday midnight counts partly toward each week.
        var worked = await _timeEntries.HoursWorkedAsync(employee.Id, _week.Start, _week.End);
        var daysOff = await _timeOff.ListAsync(employee.Id, _week.Start, _week.End);
        _copyWeek.Enabled = worked == 0 && _week.Start <= _clock.Today;
        _summary.Text = $"Week of {Formats.Period(_week.Start, _week.End)}   ·   Worked {Formats.Hours(worked)} hours" +
            $"   ·   Days off {Formats.Hours(daysOff.Sum(d => d.Hours))} hours";

        if (employee.GetsTimeOff)
        {
            var vacation = await _employees.GetVacationBalanceAsync(employee.Id, _week.Start.Year);
            _details.Text = $"Vacation {vacation.Year}: {vacation.Used} of {vacation.Permitted + vacation.CarriedIn} days used, {vacation.Remaining} left"
                + (vacation.CarriedIn > 0 ? $" ({vacation.CarriedIn} carried over from {vacation.Year - 1})." : ".") + holidayText;
        }
        else
        {
            _details.Text = "Part-time: paid for hours worked only." + holidayText;
        }
    }

    /// <summary>
    /// Shows the weekly total for employees whose hours are entered weekly, and the shifts for everyone else.
    /// Shifts recorded before an employee switched to weekly stay visible so they can be deleted.
    /// </summary>
    private void ShowTimeRecording(bool weekly, bool hasShifts)
    {
        _weeklyBar.Visible = weekly;
        _dailyBar.Visible = _shifts.Visible = !weekly || hasShifts;
    }

    private async void OnSaveWeeklyHours(object? sender, EventArgs e)
    {
        if (Employee is not { } employee)
            return;
        await Ui.RunAsync(this, async () =>
        {
            var hours = Formats.RequireHours(_weeklyHours.Text, "weekly total");
            await _timeEntries.SetWeeklyHoursAsync(employee.Id, _week.Start, hours);
            await LoadWeekAsync();
        });
    }

    private async void OnClearWeeklyHours(object? sender, EventArgs e)
    {
        if (Employee is not { } employee)
            return;
        if (!Ui.Confirm(this, $"Clear {employee.FullName}'s hours for the week of {Formats.Range(_week.Start, _week.End)}?"))
            return;
        await Ui.RunAsync(this, async () =>
        {
            await _timeEntries.ClearWeeklyHoursAsync(employee.Id, _week.Start);
            await LoadWeekAsync();
        });
    }

    private async void OnAddShift(object? sender, EventArgs e)
    {
        if (Employee is not { } employee || !await CommitAsync())
            return;
        ShiftSuggestionDto? suggestion = null;
        if (!await Ui.RunAsync(this, async () => suggestion = await _timeEntries.SuggestAsync(employee.Id, _week.Start)))
            return;
        using var form = new TimeEntryForm($"Add a shift for {employee.FullName}", suggestion!,
            (start, end, minutes) => _timeEntries.RecordAsync(employee.Id, start, end, minutes));
        if (form.ShowDialog(this) != DialogResult.OK)
            return;
        _shownWeek = null;
        await ShowWeekAsync(WorkWeek.Containing(form.Day));
    }

    private async void OnDeleteShift(object? sender, EventArgs e)
    {
        if (_shifts.SelectedShift is not { } shift)
            return;
        if (!Ui.Confirm(this, $"Delete the shift on {shift.Start:dddd, MMM d}, {Formats.Time(shift.Start)} to {Formats.Time(shift.End)}?"))
            return;
        await Ui.RunAsync(this, async () =>
        {
            await _timeEntries.DeleteAsync(shift.Id);
            await LoadWeekAsync();
        });
    }

    private async void OnCopyWeek(object? sender, EventArgs e)
    {
        if (Employee is not { } employee || !await CommitAsync())
            return;
        CopiedWeekDto? copied = null;
        if (await Ui.RunAsync(this, async () => copied = await _timeEntries.CopyPreviousWeekAsync(employee.Id, _week.Start)))
        {
            await Ui.RunAsync(this, LoadWeekAsync);
            if (copied!.Skipped.Count > 0)
                Ui.ShowInfo(this, CopyText.Describe([copied]));
        }
    }

    private async void OnBookDayOff(object? sender, EventArgs e)
    {
        if (Employee is not { } employee)
            return;
        IReadOnlyList<TimeOffTypeDto> types = [];
        if (!await CommitAsync()
            || !await Ui.RunAsync(this, async () => types = await _timeOff.ListBookableTypesAsync(employee.Id, _week.Start, _week.End)))
            return;

        var today = _clock.Today;
        using var form = new BookTimeOffForm(employee.FullName, types, _week.Contains(today) ? today : _week.Start.AddDays(1),
            (date, typeId) => _timeOff.BookAsync(employee.Id, date, typeId));
        if (form.ShowDialog(this) != DialogResult.OK)
            return;
        _shownWeek = null;
        await ShowWeekAsync(WorkWeek.Containing(form.BookedDate));
    }

    private async void OnCancelDayOff(object? sender, EventArgs e)
    {
        if (_daysOff.Selected<DayOffRow>() is not { } row)
            return;
        if (!Ui.Confirm(this, $"Cancel {row.Type} on {row.Day}?"))
            return;
        await Ui.RunAsync(this, async () =>
        {
            await _timeOff.CancelAsync(row.DayOff.Id);
            await LoadWeekAsync();
        });
    }

    private sealed record DayOffRow(TimeOffDto DayOff, string Day, string Type, string Hours)
    {
        public static DayOffRow From(TimeOffDto t) => new(t, Formats.Date(t.Date), t.TypeName, Formats.Hours(t.Hours));
    }
}
