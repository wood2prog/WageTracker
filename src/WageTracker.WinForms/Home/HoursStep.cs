using WageTracker.Application.Payroll;
using WageTracker.Application.TimeTracking;
using WageTracker.Domain.Employees;
using WageTracker.WinForms.Common;
using WageTracker.WinForms.TimeTracking;

namespace WageTracker.WinForms.Home;

/// <summary>
/// The whole team's hours for the pay period, one column per week. Weekly totals are typed in and saved cell by cell;
/// hours entered by the day open that week's shifts.
/// </summary>
internal sealed class HoursStep : StepPage
{
    private const string LayoutName = "Enter hours";

    private readonly TimeEntryService _timeEntries;
    private readonly TeamHoursService _team;
    private readonly DataGridView _grid;
    private readonly Label _empty = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 12, 0, 12) };
    private readonly Button _next;
    private readonly Button _addPerson;
    private readonly Button _otherStart;
    private readonly Button _copyWeek;

    /// <summary>The last cell being saved: false if it couldn't be.</summary>
    private Task<bool> _saving = Task.FromResult(true);

    public HoursStep(TimeEntryService timeEntries, TeamHoursService team)
    {
        _timeEntries = timeEntries;
        _team = team;

        _grid = Build.Grid().Remember(LayoutName);
        _grid.ReadOnly = false;
        _grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
        _grid.EditMode = DataGridViewEditMode.EditOnEnter;
        _grid.StandardTab = false; // Tab goes to the next person or week
        _grid.AccessibleName = "Hours worked by each person";
        _grid.CellEndEdit += (_, e) => _saving = SaveAsync(_grid[e.ColumnIndex, e.RowIndex]);
        _grid.CellContentClick += (_, e) => { if (e.RowIndex >= 0) OpenShifts(_grid[e.ColumnIndex, e.RowIndex]); };

        _next = Build.Primary("Next: check the numbers", (_, _) => Next?.Invoke());
        _addPerson = Build.Button("Add a person...", (_, _) => AddPerson?.Invoke());
        _otherStart = Build.Button("", (_, _) => OtherStart?.Invoke());
        _copyWeek = Build.Button("Copy last week...", OnCopyWeek);
        Compose([_empty, _grid], _next, _addPerson, _copyWeek, _otherStart);
    }

    public event Action? Next;

    public event Action? AddPerson;

    /// <summary>Hours were copied into the grid's weeks.</summary>
    public event Action? Copied;

    /// <summary>The user wants payroll to start with the other period offered.</summary>
    public event Action? OtherStart;

    /// <summary>The user wants to see someone's shifts and days off for a week.</summary>
    public event Action<Guid, DateOnly>? ShiftsWanted;

    public async Task ShowAsync(PayrollPathDto path)
    {
        var team = await _team.ListAsync(path.Run.Start);
        Explain("How many hours did each person work?",
            (team.Any(m => m.TimeRecording == TimeRecording.Weekly && m.NeedsHours) ? "Type a total like 38.5 or 38:30. It saves as you go. " : "")
            + (team.Any(m => m.TimeRecording == TimeRecording.Daily) ? "Click a week to enter that person's shifts." : ""),
            path.HasEnded ? "" : $"This pay period runs through {Formats.LongDay(path.Run.End)}. You can enter hours as you go.");

        _empty.Visible = team.Count == 0;
        _grid.Visible = team.Count > 0;
        _next.Enabled = team.Count > 0;
        _copyWeek.Visible = team.Any(m => m.Weeks.Any(w => CanCopyInto(m, w)));
        _empty.Text = "Nobody you've added worked here during this pay period yet.\n\n" +
            "Add each person you pay, with the day they started. If someone is missing, check their hire date under People.";
        _otherStart.Visible = path.OtherStart is not null;
        _otherStart.Text = path.OtherStart > path.Run.Start ? "Start with the current pay period instead" : "Start with the last pay period instead";

        Fill(team);
        SelectFirstEmpty();
    }

    /// <summary>Finishes a cell that is still being typed in.</summary>
    /// <returns>False if it couldn't be saved, in which case the user has been told why.</returns>
    public async Task<bool> CommitAsync()
    {
        _grid.EndEdit();
        var saved = await _saving;
        _saving = Task.FromResult(true);
        return saved;
    }

    /// <summary>Goes to a person's week. Shifts open right away, since they can't be typed in the grid.</summary>
    public void GoTo(Guid employeeId, DateOnly weekStart)
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            foreach (DataGridViewCell cell in row.Cells)
            {
                if (cell.Tag is not WeekCell week || week.Member.EmployeeId != employeeId || week.Week.Start != weekStart)
                    continue;
                _grid.CurrentCell = cell;
                _grid.Focus();
                OpenShifts(cell);
                return;
            }
        }
    }

    private static bool CanCopyInto(TeamMemberHoursDto member, TeamWeekDto week) => week is { CanAddTime: true, Hours: 0 } && member.NeedsHours;

    /// <summary>Fills in the selected week, or the first one that needs hours, from the week before it.</summary>
    private async void OnCopyWeek(object? sender, EventArgs e)
    {
        if (!await CommitAsync())
            return;
        var cells = _grid.Rows.Cast<DataGridViewRow>().SelectMany(r => r.Cells.Cast<DataGridViewCell>()).Select(c => c.Tag).OfType<WeekCell>()
            .Where(c => CanCopyInto(c.Member, c.Week) && c.Saved == 0).ToList();
        var selected = (_grid.CurrentCell?.Tag as WeekCell)?.Week.Start;
        if ((cells.FirstOrDefault(c => c.Week.Start == selected) ?? cells.MinBy(c => c.Week.Start)) is not { Week: var week })
        {
            Ui.ShowInfo(this, "Everyone already has hours.");
            return;
        }
        if (!Ui.Confirm(this, $"Copy hours from the week of {Formats.Period(week.Start.AddDays(-7), week.End.AddDays(-7))} into the week of " +
            $"{Formats.Period(week.Start, week.End)}?\n\nOnly people with no hours in that week are filled in. You can change them afterward."))
            return;

        IReadOnlyList<CopiedWeekDto> copied = [];
        if (!await Ui.RunAsync(this, async () => copied = await _timeEntries.CopyPreviousWeekForEveryoneAsync(week.Start)))
            return;
        Copied?.Invoke();
        Ui.ShowInfo(this, CopyText.Describe(copied));
    }

    private void Fill(IReadOnlyList<TeamMemberHoursDto> team)
    {
        _grid.Rows.Clear();
        _grid.Columns.Clear();
        if (team.Count == 0)
            return;

        AddColumn("Person", 130);
        foreach (var week in team[0].Weeks)
            AddColumn(team[0].Weeks.Count == 1 ? "Hours worked" : $"{week.Start:MMM d} – {week.End:MMM d}", team[0].Weeks.Count == 1 ? 140 : 85);
        AddColumn("Also counted", 170);
        AddColumn("", 95);
        _grid.RestoreColumns(LayoutName);

        foreach (var member in team)
        {
            var row = _grid.Rows[_grid.Rows.Add()];
            Set(row, 0, new DataGridViewTextBoxCell(), member.Name);
            for (var i = 0; i < member.Weeks.Count; i++)
                SetWeek(row, i + 1, new WeekCell(member, member.Weeks[i]));
            Set(row, member.Weeks.Count + 1, new DataGridViewTextBoxCell(), Counted(member.DaysOff));
            if (member.GetsTimeOff)
                Set(row, member.Weeks.Count + 2, new DataGridViewLinkCell(), "Days off...", new DetailsCell(member));
            else
                Set(row, member.Weeks.Count + 2, new DataGridViewTextBoxCell(), "");
        }

        void AddColumn(string header, float weight) => _grid.Column(header, "", weight);
    }

    private void SetWeek(DataGridViewRow row, int column, WeekCell week)
    {
        var (member, details) = (week.Member, week.Week);
        if (details.CanEnterTotal && (member.NeedsHours || details.Hours > 0))
        {
            var cell = Set(row, column, new DataGridViewTextBoxCell { MaxInputLength = 10 }, Shown(week.Saved), week);
            cell.ReadOnly = false;
            cell.Style.BackColor = SystemColors.Window;
            cell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
        }
        else if (!details.CanAddTime)
            Set(row, column, new DataGridViewTextBoxCell(), details.Hours > 0 ? Formats.Hours(details.Hours) : "—", week);
        else if (details.Hours == 0 && !member.NeedsHours)
            Set(row, column, new DataGridViewTextBoxCell(), member.Weeks.Count == 1 ? "Nothing to enter, paid a salary" : "Salary", week);
        else
            Set(row, column, new DataGridViewLinkCell(), details.Hours == 0 ? "Add shifts..." : $"{Formats.Hours(details.Hours)} hours", week);
    }

    private static DataGridViewCell Set(DataGridViewRow row, int column, DataGridViewCell cell, string text, object? tag = null)
    {
        row.Cells[column] = cell;
        cell.Value = text;
        cell.Tag = tag;
        cell.ReadOnly = true;
        cell.Style.BackColor = Theme.ReadOnly;
        return cell;
    }

    private void SelectFirstEmpty()
    {
        var cells = _grid.Rows.Cast<DataGridViewRow>().SelectMany(r => r.Cells.Cast<DataGridViewCell>()).Where(c => !c.ReadOnly).ToList();
        if ((cells.FirstOrDefault(c => c.Tag is WeekCell { Saved: 0 }) ?? cells.FirstOrDefault()) is { } first)
            _grid.CurrentCell = first;
    }

    private void OpenShifts(DataGridViewCell cell)
    {
        if (!cell.ReadOnly)
            return;
        if (cell.Tag is WeekCell { Week.CanAddTime: true } week)
            ShiftsWanted?.Invoke(week.Member.EmployeeId, week.Week.Start);
        else if (cell.Tag is DetailsCell details)
            ShiftsWanted?.Invoke(details.Member.EmployeeId, details.Member.Weeks[0].Start);
    }

    /// <summary>Saves a weekly total. Nothing, or zero, clears it. If it can't be saved, the cell goes back to what it was.</summary>
    private async Task<bool> SaveAsync(DataGridViewCell cell)
    {
        if (cell.Tag is not WeekCell week)
            return true;
        var text = cell.Value?.ToString();
        var saved = await Ui.RunAsync(this, async () =>
        {
            var hours = string.IsNullOrWhiteSpace(text) ? 0 : Formats.RequireHours(text, $"hours for {week.Member.Name}");
            if (hours == week.Saved)
                return;
            if (hours == 0)
                await _timeEntries.ClearWeeklyHoursAsync(week.Member.EmployeeId, week.Week.Start);
            else
                await _timeEntries.SetWeeklyHoursAsync(week.Member.EmployeeId, week.Week.Start, hours);
            week.Saved = hours;
        });
        cell.Value = Shown(week.Saved);
        return saved;
    }

    private static string Shown(decimal hours) => hours == 0 ? "" : Formats.Hours(hours);

    private static string Counted(IReadOnlyList<CountedDayDto> days) => string.Join(", ", days
        .GroupBy(d => d.Name)
        .Select(g => $"{g.Key}{(g.Count() > 1 ? $" × {g.Count()}" : "")}, {g.Sum(d => d.Hours):0.##} hours"));

    private sealed class WeekCell(TeamMemberHoursDto member, TeamWeekDto week)
    {
        public TeamMemberHoursDto Member { get; } = member;

        public TeamWeekDto Week { get; } = week;

        /// <summary>The hours in the database.</summary>
        public decimal Saved { get; set; } = week.Hours;
    }

    private sealed record DetailsCell(TeamMemberHoursDto Member);
}
