using WageTracker.Application.Abstractions;
using WageTracker.Application.Employees;
using WageTracker.Application.Settings;
using WageTracker.WinForms.Restoring;
using WageTracker.WinForms.Common;
using WageTracker.WinForms.Employees;
using WageTracker.WinForms.Home;
using WageTracker.WinForms.Settings;

namespace WageTracker.WinForms.Setup;

/// <summary>
/// First-time setup: how often people are paid, payday, holidays, and the first people. The first three are saved
/// together when the third is answered, so closing the window before that leaves nothing behind.
/// </summary>
internal sealed class SetupForm : AppForm
{
    private readonly SettingsService _settings;
    private readonly Func<SettingsForm> _openSettings;
    private readonly BackupService _backups;
    private readonly EmployeeService _employees;
    private readonly PathBar _path;
    private readonly ScheduleStep _schedule;
    private readonly PaydayStep _payday;
    private readonly HolidaysStep _holidayChoice;
    private readonly PeopleStep _people = new();
    private readonly StepPage[] _steps;
    private readonly FlowLayoutPanel _start;
    private bool _saving;
    private bool _saved;

    public SetupForm(
        SettingsService settings, EmployeeService employees, BackupService backups, Func<SettingsForm> openSettings, IClock clock)
    {
        _settings = settings;
        _backups = backups;
        _openSettings = openSettings;
        _employees = employees;

        Text = "Welcome to WageTracker";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(760, 600);
        MinimumSize = new Size(700, 500);
        Padding = new Padding(16, 8, 16, 14);
        BackColor = SystemColors.Window;

        var today = clock.Today;
        _schedule = new ScheduleStep(today);
        _payday = new PaydayStep(today);
        _holidayChoice = new HolidaysStep(today);
        _steps = [_schedule, _payday, _holidayChoice, _people];

        _schedule.Next += () => GoTo(1);
        _payday.Back += () => GoTo(0);
        _payday.Next += () => GoTo(2);
        _holidayChoice.Back += () => GoTo(1);
        _holidayChoice.Next += OnSave;
        _people.AddPerson += OnAddPerson;
        _people.MoreOptions += OnMoreOptions;
        _people.Finish += Close;

        _path = new PathBar(["How often you pay", "Payday", "Holidays", "People"], GoTo);
        _start = Build.Bar(
            new Label
            {
                AutoSize = true, MaximumSize = new Size(700, 0), ForeColor = Theme.Muted, Margin = new Padding(3, 3, 3, 6),
                Text = $"What you enter is saved for the Windows account {Environment.UserName} on this computer. Anyone who signs in to " +
                    "Windows with another account gets their own empty WageTracker, so do payroll from this one.",
            },
            Build.Button("I have a backup to restore...", OnRestore));
        _start.Dock = DockStyle.Bottom;
        Controls.AddRange(_steps);
        Controls.Add(_start);
        Controls.Add(_path);
        GoTo(0);
    }

    /// <summary>Checks before giving up on answers that aren't saved.</summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_saving)
            e.Cancel = true;
        else if (!_saved && e.CloseReason == CloseReason.UserClosing)
            e.Cancel = !Ui.Confirm(this, "Setup isn't finished, so WageTracker will close and ask these questions again next time.");
        base.OnFormClosing(e);
    }

    private void GoTo(int step)
    {
        if (step == 1)
            _payday.Show(_schedule.Schedule);
        for (var i = 0; i < _steps.Length; i++)
            _steps[i].Visible = i == step;
        _start.Visible = step == 0;
        _path.Show(
            i => i < step ? StepState.Done : i == step ? StepState.Now : StepState.Ahead,
            i => i <= step && (!_saved || i == step));
        _steps[step].SelectNextControl(null, forward: true, tabStopOnly: true, nested: true, wrap: false);
    }

    private async void OnSave()
    {
        if (_saving || _saved)
            return;
        _saving = true;
        _saved = await Ui.RunAsync(this, () =>
            _settings.InitializeAsync(_schedule.Schedule, _payday.Day, _holidayChoice.Holidays));
        _saving = false;
        if (_saved)
            GoTo(3);
    }

    private async void OnAddPerson()
    {
        if (EmployeesView.Add(this, _employees) is not null)
            await Ui.RunAsync(this, async () => _people.Show((await _employees.ListAsync()).Select(p => p.FullName).ToList()));
    }

    private void OnRestore(object? sender, EventArgs e)
    {
        using var form = new RestoreForm(_backups);
        if (form.ShowDialog(this) != DialogResult.OK)
            return;
        _saved = true;
        Close();
    }

    private void OnMoreOptions()
    {
        using var form = _openSettings();
        form.ShowDialog(this);
    }
}
