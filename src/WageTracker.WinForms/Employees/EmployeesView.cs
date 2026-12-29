using System.ComponentModel;
using WageTracker.Application.Abstractions;
using WageTracker.Application.Employees;
using WageTracker.Application.Settings;
using WageTracker.Domain.Employees;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Employees;

internal sealed class EmployeesView : UserControl, IView
{
    private readonly EmployeeService _employees;
    private readonly SettingsService _settings;
    private readonly IClock _clock;
    private readonly DataGridView _grid;
    private readonly CheckBox _showFormer;
    private readonly Label _empty = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 12, 0, 12) };

    public EmployeesView(EmployeeService employees, SettingsService settings, IClock clock)
    {
        _employees = employees;
        _settings = settings;
        _clock = clock;

        _grid = Build.Grid()
            .Column("Name", nameof(EmployeeRow.Name), 160)
            .Column("Status", nameof(EmployeeRow.Status), 80)
            .Column("Pay", nameof(EmployeeRow.Pay), 170, right: true)
            .Column("Overtime", nameof(EmployeeRow.Overtime), 90)
            .Column("Hours entered", nameof(EmployeeRow.HoursEntered), 90)
            .Column("Hired", nameof(EmployeeRow.Hired), 100)
            .Column("Last day", nameof(EmployeeRow.Ended), 100)
            .Column($"Vacation {clock.Today.Year}", nameof(EmployeeRow.Vacation), 120)
            .Remember("People");
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) OnEdit(this, EventArgs.Empty); };

        _showFormer = new CheckBox { Text = "Show former employees", AutoSize = true, Margin = new Padding(12, 7, 3, 3) };
        _showFormer.CheckedChanged += async (_, _) => await Ui.RunAsync(this, ReloadAsync);

        var edit = Build.Button("Edit...", OnEdit);
        var time = Build.Button("Hours and days off...", OnTime);
        var timeOffHours = Build.Button("Time-off hours...", OnTimeOffHours);
        var delete = Build.Button("Delete...", OnDelete);
        _grid.EnableWhen<EmployeeRow>(_ => true, edit, time, delete);
        _grid.EnableWhen<EmployeeRow>(r => r.Employee.GetsTimeOff, timeOffHours);

        Controls.Add(_grid);
        Controls.Add(_empty);
        Controls.Add(Build.Bar(
            Build.Button("Add employee...", OnAdd),
            edit, time, timeOffHours, delete,
            _showFormer));
    }

    /// <summary>Opens one person's shifts and days off for the week of a date.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public required Func<Guid, DateOnly, Task> OpenTime { get; init; }

    /// <summary>Asks for a new employee and saves it.</summary>
    /// <returns>The new employee's ID, or null if the user canceled.</returns>
    public static Guid? Add(IWin32Window owner, EmployeeService employees)
    {
        Guid? added = null;
        using var form = new EmployeeForm(null, null, async input => added = (await employees.CreateAsync(input)).Id);
        return form.ShowDialog(owner) == DialogResult.OK ? added : null;
    }

    /// <param name="payChangeStart">The pay period start to suggest for a pay change, or null for the usual one.</param>
    /// <returns>True if the employee was changed.</returns>
    public static async Task<bool> EditAsync(Control owner, EmployeeService employees, Guid id, DateOnly? payChangeStart = null)
    {
        EmployeeDto? employee = null;
        PayStartsDto? payStarts = null;
        if (!await Ui.RunAsync(owner, async () =>
            {
                employee = await employees.GetAsync(id);
                payStarts = await employees.ListPayStartsAsync(id);
            }))
            return false;
        using var form = new EmployeeForm(employee, payStarts, input => employees.UpdateAsync(id, input), payChangeStart);
        return form.ShowDialog(owner) == DialogResult.OK;
    }

    public Task ReloadAsync() => ReloadAsync(_grid.Selected<EmployeeRow>()?.Employee.Id);

    private async Task ReloadAsync(Guid? select)
    {
        var today = _clock.Today;
        var rows = new List<EmployeeRow>();
        foreach (var employee in await _employees.ListAsync())
        {
            if (employee.EndDate < today && !_showFormer.Checked && employee.Id != select)
                continue;
            var vacation = await _employees.GetVacationBalanceAsync(employee.Id, today.Year);
            rows.Add(EmployeeRow.From(employee, vacation, today));
        }
        _grid.Bind(rows, r => r.Employee.Id == select);
        _grid.Visible = rows.Count > 0;
        _empty.Visible = rows.Count == 0;
        _empty.Text = _showFormer.Checked
            ? "Nobody is here yet. Choose Add employee to add each person you pay."
            : "Nobody works here now. Choose Add employee to add each person you pay, or show former employees.";
    }

    private async void OnAdd(object? sender, EventArgs e)
    {
        if (Add(this, _employees) is { } added)
            await Ui.RunAsync(this, () => ReloadAsync(added));
    }

    private async void OnEdit(object? sender, EventArgs e)
    {
        if (_grid.Selected<EmployeeRow>() is { } row && await EditAsync(this, _employees, row.Employee.Id))
            await Ui.RunAsync(this, ReloadAsync);
    }

    private async void OnDelete(object? sender, EventArgs e)
    {
        if (_grid.Selected<EmployeeRow>() is not { Employee: var employee }
            || !Ui.Confirm(this, $"Delete {employee.FullName}? This is for someone added by mistake, and it can't be undone.\n\n" +
                "If they have left, choose Cancel, then edit them and set their last day."))
            return;
        if (await Ui.RunAsync(this, () => _employees.DeleteAsync(employee.Id)))
            await Ui.RunAsync(this, ReloadAsync);
    }

    private async void OnTime(object? sender, EventArgs e)
    {
        if (_grid.Selected<EmployeeRow>() is not { } row)
            return;
        await Ui.RunAsync(this, () => OpenTime(row.Employee.Id, _clock.Today));
        await Ui.RunAsync(this, ReloadAsync);
    }

    private async void OnTimeOffHours(object? sender, EventArgs e)
    {
        if (_grid.Selected<EmployeeRow>() is not { } row)
            return;
        IReadOnlyList<TimeOffTypeDto> types = [];
        if (!await Ui.RunAsync(this, async () => types = (await _settings.GetAsync()).TimeOffTypes))
            return;

        using var form = new TimeOffHoursForm(row.Employee, types.Where(t => !t.IsArchived).ToList(),
            (typeId, hours) => _employees.SetTimeOffHoursAsync(row.Employee.Id, typeId, hours));
        if (form.ShowDialog(this) == DialogResult.OK)
            await Ui.RunAsync(this, ReloadAsync);
    }

    private sealed record EmployeeRow(
        EmployeeDto Employee, string Name, string Status, string Pay, string Overtime, string HoursEntered, string Hired, string Ended,
        string Vacation)
    {
        public static EmployeeRow From(EmployeeDto e, VacationBalanceDto vacation, DateOnly today) => new(
            e,
            $"{e.LastName}, {e.FirstName}",
            e.EmploymentType == EmploymentType.FullTime ? "Full-time" : "Part-time",
            (e.CompensationType == CompensationType.Hourly
                ? $"{Formats.Money(e.CompensationAmount)} / hour"
                : $"{Formats.Money(e.CompensationAmount)} / year")
                + (e.PayStartsOn is { } from && from > today ? $" from {from:MMM d}" : ""),
            e.OvertimeEligible ? Formats.OvertimeRate(e.OvertimePercentage) : "No overtime",
            e.TimeRecording == TimeRecording.Weekly ? "Weekly totals" : "Shifts",
            Formats.ShortDate(e.HireDate),
            e.EndDate is { } end ? Formats.ShortDate(end) : "",
            e.GetsTimeOff ? $"{vacation.Used} of {vacation.Permitted + vacation.CarriedIn} used" : "—");
    }
}
