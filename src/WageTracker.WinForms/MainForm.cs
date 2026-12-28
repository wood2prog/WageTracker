using WageTracker.Application.Abstractions;
using WageTracker.Application.Employees;
using WageTracker.Application.History;
using WageTracker.Application.Payroll;
using WageTracker.Application.Reports;
using WageTracker.Application.Settings;
using WageTracker.Application.TimeOff;
using WageTracker.Application.TimeTracking;
using WageTracker.Infrastructure;
using WageTracker.WinForms.Common;
using WageTracker.WinForms.Employees;
using WageTracker.WinForms.History;
using WageTracker.WinForms.Home;
using WageTracker.WinForms.Payroll;
using WageTracker.WinForms.Settings;
using WageTracker.WinForms.TimeTracking;

namespace WageTracker.WinForms;

/// <summary>A page that shows data from the services and reloads it when it comes into view.</summary>
internal interface IView
{
    Task ReloadAsync();
}

/// <summary>The main window. It opens on the guided path; the other pages are behind the buttons at the top.</summary>
internal sealed class MainForm : AppForm
{
    private readonly EmployeeService _employees;
    private readonly TimeEntryService _timeEntries;
    private readonly TimeOffService _timeOff;
    private readonly SettingsService _settings;
    private readonly HolidayService _holidays;
    private readonly PreferencesService _preferences;
    private readonly HistoryService _history;
    private readonly IClock _clock;
    private readonly HomeView _home;
    private readonly FlowLayoutPanel _nav;
    private readonly Panel _pages = new() { Dock = DockStyle.Fill };
    private IView? _current;

    public MainForm(
        EmployeeService employees,
        TimeEntryService timeEntries,
        TeamHoursService team,
        TimeOffService timeOff,
        SettingsService settings,
        HolidayService holidays,
        PreferencesService preferences,
        PayrollService payroll,
        ReportService reports,
        HistoryService history,
        StorageOptions storage,
        IClock clock)
    {
        _employees = employees;
        _timeEntries = timeEntries;
        _timeOff = timeOff;
        _settings = settings;
        _holidays = holidays;
        _preferences = preferences;
        _history = history;
        _clock = clock;

        Text = Ui.AppName;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1100, 760);
        MinimumSize = new Size(800, 560);

        _nav = Build.Bar();
        _nav.Padding = new Padding(12, 6, 12, 6);
        _home = new HomeView(payroll, employees, timeEntries, team) { OpenTime = OpenTimeAsync };
        var people = AddPage("People", new EmployeesView(employees, settings, clock) { OpenTime = OpenTimeAsync, Padding = new Padding(12) });
        AddPage("Past pay periods", new PayrollView(payroll, reports, clock) { Padding = new Padding(12) });
        var home = AddPage("This pay period", _home);
        _nav.Controls.SetChildIndex(home, 0);
        _nav.Controls.Add(Build.Button("Settings...", OnSettings));
        _home.PeopleWanted += () => people.Checked = true;
        home.Checked = true;

        var file = new ToolStripMenuItem("&File");
        file.DropDownItems.Add("&Settings...", null, OnSettings);
        file.DropDownItems.Add("Change &history...", null, OnHistory);
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add("Open &reports folder", null, (_, _) => Shell.OpenFolder(storage.ReportsFolder));
        file.DropDownItems.Add("Open &backups folder", null, (_, _) => Shell.OpenFolder(storage.BackupsFolder));
        file.DropDownItems.Add("Open error &log folder", null, (_, _) => Shell.OpenFolder(storage.LogsFolder));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add("E&xit", null, (_, _) => Close());
        var menu = new MenuStrip();
        menu.Items.Add(file);

        Controls.Add(_pages);
        Controls.Add(_nav);
        Controls.Add(menu);
        MainMenuStrip = menu;
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        await ReloadCurrentAsync();
    }

    /// <summary>Saves hours that are still being typed. If they can't be saved, the window stays open.</summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        var saved = _home.CommitAsync();
        if (e.CloseReason == CloseReason.UserClosing && saved is { IsCompletedSuccessfully: true, Result: false })
            e.Cancel = true;
        base.OnFormClosing(e);
    }

    private RadioButton AddPage(string title, UserControl view)
    {
        view.Dock = DockStyle.Fill;
        view.Visible = false;
        _pages.Controls.Add(view);

        var button = new RadioButton
        {
            Text = title,
            Appearance = Appearance.Button,
            AutoSize = true,
            MinimumSize = new Size(88, 0),
            TextAlign = ContentAlignment.MiddleCenter,
        };
        button.CheckedChanged += async (_, _) =>
        {
            view.Visible = button.Checked;
            if (!button.Checked)
                return;
            _current = (IView)view;
            if (IsHandleCreated)
                await ReloadCurrentAsync();
        };
        _nav.Controls.Add(button);
        return button;
    }

    private Task ReloadCurrentAsync() => _current is { } view ? Ui.RunAsync(this, view.ReloadAsync) : Task.CompletedTask;

    private Task OpenTimeAsync(Guid employeeId, DateOnly date)
    {
        using var form = new TimeForm(new TimeView(_employees, _timeEntries, _timeOff, _holidays, _clock), employeeId, date);
        form.ShowDialog(this);
        return Task.CompletedTask;
    }

    private void OnHistory(object? sender, EventArgs e)
    {
        using var form = new HistoryForm(_history);
        form.ShowDialog(this);
    }

    private async void OnSettings(object? sender, EventArgs e)
    {
        using (var form = new SettingsForm(_settings, _holidays, _preferences, _clock))
            form.ShowDialog(this);
        await ReloadCurrentAsync();
    }
}
