using WageTracker.Application.Abstractions;
using WageTracker.Application.Settings;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Settings;

/// <summary>The company's paid holidays. Changes are saved as they are made.</summary>
internal sealed class HolidaysPage : UserControl
{
    private readonly HolidayService _holidays;
    private readonly IClock _clock;
    private readonly NumericUpDown _year = Build.Number(1900, 2999, width: 80);
    private readonly DataGridView _grid;

    public HolidaysPage(HolidayService holidays, IClock clock)
    {
        _holidays = holidays;
        _clock = clock;

        _year.Value = clock.Today.Year;
        _year.ValueChanged += async (_, _) => await Ui.RunAsync(this, ReloadAsync);
        _grid = Build.Grid()
            .Column("Holiday", nameof(HolidayRow.Name), 150)
            .Column("Falls on", nameof(HolidayRow.Rule), 190)
            .Column("Date that year", nameof(HolidayRow.Date), 150)
            .Column("", nameof(HolidayRow.Observed), 70)
            .Remember("Holidays");
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) OnEdit(this, EventArgs.Empty); };

        var edit = Build.Button("Edit...", OnEdit);
        var move = Build.Button("Move this year...", OnSetObserved);
        var moveBack = Build.Button("Move back", OnClearObserved);
        var remove = Build.Button("Remove", OnRemove);
        _grid.EnableWhen<HolidayRow>(_ => true, edit, move, remove);
        _grid.EnableWhen<HolidayRow>(r => r.IsMoved, moveBack);

        Controls.Add(_grid);
        Controls.Add(Build.BottomNote(
            "Every full-time person is paid for each holiday. If one falls on an inconvenient day, such as a weekend, move it " +
            "for that year to the day you observe it, up to 7 days away."));
        Controls.Add(Build.Bar(
            Build.Text("Year"), _year,
            Build.Button("Add common holidays...", OnAddCommon),
            Build.Button("Add another...", OnAdd), edit, move, moveBack, remove));
    }

    public async Task ReloadAsync()
    {
        var year = (int)_year.Value;
        var dates = (await _holidays.ListForYearAsync(year)).ToDictionary(h => h.HolidayId, h => h.Date);
        var selected = _grid.Selected<HolidayRow>()?.Holiday.Id;
        _grid.Bind(
            (await _holidays.ListAsync()).Select(h => HolidayRow.From(h, year, dates[h.Id])).OrderBy(r => r.SortDate).ToList(),
            r => r.Holiday.Id == selected);
    }

    private async void OnAddCommon(object? sender, EventArgs e)
    {
        IReadOnlyList<CommonHolidayDto> missing = [];
        if (!await Ui.RunAsync(this, async () => missing = await _holidays.ListMissingCommonAsync(_clock.Today)))
            return;
        if (missing.Count == 0)
        {
            Ui.ShowInfo(this, "All the common holidays are already in the list. Use Add another for any others.");
            return;
        }
        using var form = new CommonHolidaysForm(missing, chosen => _holidays.AddAsync(chosen));
        if (form.ShowDialog(this) == DialogResult.OK)
            await Ui.RunAsync(this, ReloadAsync);
    }

    private async void OnAdd(object? sender, EventArgs e)
    {
        using var form = new HolidayForm(null, (name, rule) => _holidays.AddAsync(name, rule));
        if (form.ShowDialog(this) == DialogResult.OK)
            await Ui.RunAsync(this, ReloadAsync);
    }

    private async void OnEdit(object? sender, EventArgs e)
    {
        if (_grid.Selected<HolidayRow>() is not { Holiday: var holiday })
            return;
        using var form = new HolidayForm(holiday, async (name, rule) =>
        {
            if (name.Trim() != holiday.Name)
                await _holidays.RenameAsync(holiday.Id, name);
            if (rule != holiday.Rule)
                await _holidays.ChangeRuleAsync(holiday.Id, rule);
        });
        form.ShowDialog(this);
        await Ui.RunAsync(this, ReloadAsync);
    }

    private async void OnSetObserved(object? sender, EventArgs e)
    {
        if (_grid.Selected<HolidayRow>() is not { } row)
            return;
        var year = (int)_year.Value;
        using var form = new ObservedDateForm(row.Name, year, row.SortDate,
            date => _holidays.SetObservedDateAsync(row.Holiday.Id, year, date));
        if (form.ShowDialog(this) == DialogResult.OK)
            await Ui.RunAsync(this, ReloadAsync);
    }

    private async void OnClearObserved(object? sender, EventArgs e)
    {
        if (_grid.Selected<HolidayRow>() is not { } row)
            return;
        var year = (int)_year.Value;
        await Ui.RunAsync(this, async () =>
        {
            await _holidays.ClearObservedDateAsync(row.Holiday.Id, year);
            await ReloadAsync();
        });
    }

    private async void OnRemove(object? sender, EventArgs e)
    {
        if (_grid.Selected<HolidayRow>() is not { } row
            || !Ui.Confirm(this, $"Remove {row.Name}? It won't be paid anymore. Approved pay periods keep what they paid."))
            return;
        await Ui.RunAsync(this, async () =>
        {
            await _holidays.RemoveAsync(row.Holiday.Id);
            await ReloadAsync();
        });
    }

    private sealed record HolidayRow(CompanyHolidayDto Holiday, string Name, string Rule, string Date, bool IsMoved, DateOnly SortDate)
    {
        public string Observed => IsMoved ? "Moved" : "";

        public static HolidayRow From(CompanyHolidayDto h, int year, DateOnly date) => new(
            h, h.Name, HolidayForm.Describe(h.Rule), Formats.Date(date), h.ObservedDates.ContainsKey(year), date);
    }
}
