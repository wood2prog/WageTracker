using WageTracker.Application.Settings;
using WageTracker.Domain.TimeOff;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Settings;

/// <summary>The kinds of paid time off and what a day of each is worth. Changes are saved as they are made.</summary>
internal sealed class TimeOffTypesPage : UserControl
{
    private readonly SettingsService _settings;
    private readonly DataGridView _grid;

    public TimeOffTypesPage(SettingsService settings)
    {
        _settings = settings;

        _grid = Build.Grid()
            .Column("Name", nameof(TypeRow.Name), 160)
            .Column("Hours per day", nameof(TypeRow.Hours), 90, right: true)
            .Column("Kind", nameof(TypeRow.Kind), 200)
            .Column("Status", nameof(TypeRow.Status), 90)
            .Remember("Time-off types");
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) OnEdit(this, EventArgs.Empty); };

        var edit = Build.Button("Edit...", OnEdit);
        var stop = Build.Button("Stop using", OnArchive);
        var restore = Build.Button("Use again", OnRestore);
        _grid.EnableWhen<TypeRow>(_ => true, edit);
        _grid.EnableWhen<TypeRow>(r => r.Type is { IsArchived: false, Kind: TimeOffKind.Standard }, stop);
        _grid.EnableWhen<TypeRow>(r => r.Type.IsArchived, restore);

        Controls.Add(_grid);
        Controls.Add(Build.BottomNote(
            "A day off is worth these hours for everyone, unless a person has their own (People, Time-off hours). Holiday hours " +
            "are paid for each company holiday."));
        Controls.Add(Build.Bar(Build.Button("Add type...", OnAdd), edit, stop, restore));
    }

    public async Task ReloadAsync() => Show(await _settings.GetAsync());

    private void Show(PayrollSettingsDto s)
    {
        var selected = _grid.Selected<TypeRow>()?.Type.Id;
        _grid.Bind(s.TimeOffTypes.Select(TypeRow.From).ToList(), r => r.Type.Id == selected);
    }

    private void OnAdd(object? sender, EventArgs e)
    {
        using var form = new TimeOffTypeForm(null, async (name, hours) => Show(await _settings.AddTimeOffTypeAsync(name, hours)));
        form.ShowDialog(this);
    }

    private void OnEdit(object? sender, EventArgs e)
    {
        if (_grid.Selected<TypeRow>() is not { Type: var type })
            return;
        using var form = new TimeOffTypeForm(type, async (name, hours) =>
        {
            if (name.Trim() != type.Name)
                Show(await _settings.RenameTimeOffTypeAsync(type.Id, name));
            if (hours != type.DefaultHoursPerDay)
                Show(await _settings.SetTimeOffTypeHoursAsync(type.Id, hours));
        });
        form.ShowDialog(this);
    }

    private async void OnArchive(object? sender, EventArgs e)
    {
        if (_grid.Selected<TypeRow>() is { } row
            && Ui.Confirm(this, $"Stop using {row.Name}? Days already booked keep it, but no more can be booked until you use it again."))
            await Ui.RunAsync(this, async () => Show(await _settings.ArchiveTimeOffTypeAsync(row.Type.Id)));
    }

    private async void OnRestore(object? sender, EventArgs e)
    {
        if (_grid.Selected<TypeRow>() is { } row)
            await Ui.RunAsync(this, async () => Show(await _settings.RestoreTimeOffTypeAsync(row.Type.Id)));
    }

    private sealed record TypeRow(TimeOffTypeDto Type, string Name, string Hours, string Kind, string Status)
    {
        public static TypeRow From(TimeOffTypeDto t) => new(
            t,
            t.Name,
            Formats.Hours(t.DefaultHoursPerDay),
            t.Kind switch
            {
                TimeOffKind.Holiday => "Built in: company holidays",
                TimeOffKind.Vacation => "Built in: days allowed each year",
                _ => "Added by you",
            },
            t.IsArchived ? "Not used" : "In use");
    }
}
