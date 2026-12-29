using System.ComponentModel;
using WageTracker.Application.TimeTracking;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.TimeTracking;

/// <summary>
/// A week of shifts to type in: one row per shift, and an empty row for each day without one. A row is saved when the user leaves
/// it; clearing its start and end deletes the shift.
/// </summary>
internal sealed class ShiftGrid : UserControl
{
    private const int Start = 1, End = 2, Break = 3, Hours = 4, Note = 5;

    private readonly TimeEntryService _timeEntries;
    private readonly DataGridView _grid = Build.Grid();
    private Guid _employeeId;
    private bool _filling;
    private Task<bool> _saving = Task.FromResult(true);

    public ShiftGrid(TimeEntryService timeEntries)
    {
        _timeEntries = timeEntries;
        Dock = DockStyle.Fill;
        _grid.ReadOnly = false;
        _grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
        _grid.EditMode = DataGridViewEditMode.EditOnEnter;
        _grid.StandardTab = false; // Tab goes to the next cell
        _grid.AccessibleName = "Shifts this week";
        _grid.Column("Day", "", 120).Column("Start", "", 70, right: true).Column("End", "", 70, right: true)
            .Column("Unpaid break (minutes)", "", 80, right: true).Column("Hours", "", 60, right: true).Column("", "", 150)
            .Remember("Shifts");
        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;

        _grid.CellValueChanged += (_, e) =>
        {
            if (!_filling && e.RowIndex >= 0 && RowAt(e.RowIndex) is { } row)
                row.IsChanged = true;
        };
        // Saving waits until the grid has finished moving to the next cell.
        _grid.RowValidated += (_, e) => SaveSoon(e.RowIndex);
        _grid.Leave += (_, _) => SaveSoon(_grid.CurrentCell?.RowIndex ?? -1);
        _grid.SelectionChanged += (_, _) => SelectionChanged?.Invoke();
        Controls.Add(_grid);
    }

    /// <summary>A shift was saved or deleted.</summary>
    public event Func<Task>? Saved;

    public event Action? SelectionChanged;

    [Browsable(false)]
    public TimeEntryDto? SelectedShift => _grid.CurrentCell is { } cell && RowAt(cell.RowIndex) is { Day.CanChange: true } row ? row.Shift : null;

    public void Show(Guid employeeId, IReadOnlyList<ShiftDayDto> days)
    {
        _filling = true;
        try
        {
            _employeeId = employeeId;
            _grid.Rows.Clear();
            foreach (var day in days)
            {
                foreach (var shift in day.Shifts)
                    Add(new ShiftRow(day, shift));
                if (day.Shifts.Count == 0)
                    Add(new ShiftRow(day, null));
            }
        }
        finally
        {
            _filling = false;
        }
        SelectFirstEmpty();
        SelectionChanged?.Invoke();
    }

    /// <summary>Saves whatever was typed and not saved yet.</summary>
    /// <returns>False if some of it couldn't be, in which case the user has been told why.</returns>
    public async Task<bool> CommitAsync()
    {
        _grid.EndEdit();
        await _saving;
        foreach (var row in _grid.Rows.Cast<DataGridViewRow>().ToList())
        {
            if (!await SaveAsync(row))
                return false;
        }
        return true;
    }

    private void Add(ShiftRow data)
    {
        var row = _grid.Rows[_grid.Rows.Add()];
        row.Tag = data;
        Fill(row);
    }

    private void Fill(DataGridViewRow row)
    {
        var data = (ShiftRow)row.Tag!;
        var shift = data.Shift;
        var wasFilling = _filling;
        _filling = true;
        row.Cells[0].Value = $"{data.Day.Date:ddd, MMM d}";
        row.Cells[Start].Value = shift is null ? "" : Formats.Time(shift.Start);
        row.Cells[End].Value = shift is null ? "" : Formats.Time(shift.End);
        row.Cells[Break].Value = shift is null or { BreakMinutes: 0 } ? "" : $"{shift.BreakMinutes}";
        row.Cells[Hours].Value = shift is null ? "" : Formats.Hours(shift.Hours);
        row.Cells[Note].Value = string.Join(", ", new[]
        {
            data.Day.Note, shift is not null && shift.End.Date > shift.Start.Date ? $"ended {shift.End:dddd}" : null,
        }.OfType<string>());
        _filling = wasFilling;
        data.IsChanged = false;

        var canType = shift is null ? data.Day.CanAdd : data.Day.CanChange;
        foreach (DataGridViewCell cell in row.Cells)
        {
            cell.ReadOnly = !canType || cell.ColumnIndex is not (Start or End or Break);
            cell.Style.BackColor = cell.ReadOnly ? Theme.ReadOnly : SystemColors.Window;
        }
    }

    private ShiftRow? RowAt(int index) => index >= 0 && index < _grid.Rows.Count ? _grid.Rows[index].Tag as ShiftRow : null;

    private void SaveSoon(int index)
    {
        if (_filling || !IsHandleCreated || RowAt(index) is not { } data || !(data.IsChanged || _grid.IsCurrentCellInEditMode))
            return;
        var row = _grid.Rows[index];
        BeginInvoke(async () =>
        {
            if (row.DataGridView is null) // the week was shown again meanwhile
                return;
            if (!_grid.ContainsFocus)
                _grid.EndEdit();
            await _saving;
            await (_saving = SaveAsync(row));
        });
    }

    private async Task<bool> SaveAsync(DataGridViewRow row)
    {
        if (row.Tag is not ShiftRow { IsChanged: true } data)
            return true;
        data.IsChanged = false; // so it isn't saved twice while the first save runs
        var (start, end, minutes) = (Text(Start), Text(End), Text(Break));
        var isCleared = start.Length == 0 && end.Length == 0;
        if (isCleared && data.Shift is null)
        {
            Fill(row);
            return true;
        }
        if (isCleared && !Ui.Confirm(this, $"Delete the shift on {data.Day.Date:dddd, MMM d}?"))
        {
            Fill(row);
            return true;
        }

        var saved = await Ui.RunAsync(this, async () =>
        {
            if (isCleared)
            {
                await _timeEntries.DeleteAsync(data.Shift!.Id);
                data.Shift = null;
                return;
            }
            var shift = ShiftText.Read(data.Day.Date, start, end, minutes);
            data.Shift = data.Shift is { } existing
                ? await _timeEntries.RescheduleAsync(existing.Id, shift.Start, shift.End, shift.BreakMinutes)
                : await _timeEntries.RecordAsync(_employeeId, shift.Start, shift.End, shift.BreakMinutes);
        });
        if (!saved)
        {
            // What was typed stays, so it can be corrected.
            data.IsChanged = true;
            row.Cells[Note].Value = "Not saved";
            data.IsChanged = true;
            return false;
        }
        if (row.DataGridView is not null)
            Fill(row);
        if (Saved is { } handler)
            await handler();
        return true;

        string Text(int column) => row.Cells[column].Value?.ToString()?.Trim() ?? "";
    }

    private void SelectFirstEmpty()
    {
        var cells = _grid.Rows.Cast<DataGridViewRow>().Select(r => r.Cells[Start]).Where(c => !c.ReadOnly).ToList();
        // Monday comes before Sunday, since few people work then.
        var empty = cells.Where(c => ((ShiftRow)c.OwningRow!.Tag!) is { Shift: null, Day.Note: null }).ToList();
        if ((empty.FirstOrDefault(c => ((ShiftRow)c.OwningRow!.Tag!).Day.Date.DayOfWeek != DayOfWeek.Sunday)
            ?? empty.FirstOrDefault() ?? cells.FirstOrDefault()) is { } first)
            _grid.CurrentCell = first;
    }

    private sealed class ShiftRow(ShiftDayDto day, TimeEntryDto? shift)
    {
        public ShiftDayDto Day { get; } = day;

        public TimeEntryDto? Shift { get; set; } = shift;

        public bool IsChanged { get; set; }
    }
}
