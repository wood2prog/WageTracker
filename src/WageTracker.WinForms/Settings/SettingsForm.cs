using WageTracker.Application.Abstractions;
using WageTracker.Application.Settings;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Settings;

/// <summary>
/// The settings window. The General and Backups tabs are edited and then saved as a whole; changes on the Time-off types and
/// Holidays, and Security tabs are saved as they are made.
/// </summary>
internal sealed class SettingsForm : AppForm
{
    private readonly GeneralSettingsPage _general;
    private readonly TimeOffTypesPage _types;
    private readonly HolidaysPage _holidays;
    private readonly BackupsPage _backups;
    private readonly SecurityPage _security;

    public SettingsForm(
        SettingsService settings, HolidayService holidays, PreferencesService preferences, BackupService backups, SecurityService security, IClock clock)
    {
        _general = new GeneralSettingsPage(settings, preferences, clock);
        _types = new TimeOffTypesPage(settings);
        _holidays = new HolidaysPage(holidays, clock);
        _backups = new BackupsPage(preferences, backups);
        _security = new SecurityPage(security, preferences);

        Text = "Settings";
        Size = new Size(760, 640);
        MinimumSize = new Size(640, 520);
        MinimizeBox = false;
        ShowInTaskbar = false;

        var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(12, 4) };
        tabs.TabPages.AddRange([Tab("General", _general), Tab("Time-off types", _types), Tab("Holidays", _holidays),
            Tab("Backups", _backups), Tab("Security", _security)]);

        var close = Build.Button("Close", (_, _) => Close());
        var bottom = Build.Bar(close);
        bottom.Dock = DockStyle.Bottom;
        bottom.FlowDirection = FlowDirection.RightToLeft;
        CancelButton = close;

        Controls.Add(tabs);
        Controls.Add(bottom);
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        await Ui.RunAsync(this, async () =>
        {
            await _general.ReloadAsync();
            await _types.ReloadAsync();
            await _holidays.ReloadAsync();
            await _backups.ReloadAsync();
            await _security.ReloadAsync();
        });
    }

    /// <summary>Offers to save unsaved changes on the tabs that are saved as a whole.</summary>
    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel || e.CloseReason == CloseReason.ApplicationExitCall || (!_general.IsChanged && !_backups.IsChanged))
            return;

        var answer = Ui.AskYesNoCancel(this, "Save your changes to the settings?");
        if (answer == DialogResult.No)
            return;

        e.Cancel = true;
        if (answer == DialogResult.Yes && await _general.SaveAsync() && await _backups.SaveAsync())
            Close();
    }

    private static TabPage Tab(string title, Control page)
    {
        page.Dock = DockStyle.Fill;
        var tab = new TabPage(title) { Padding = new Padding(8), UseVisualStyleBackColor = true };
        tab.Controls.Add(page);
        return tab;
    }
}
