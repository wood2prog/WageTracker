using WageTracker.Application.Settings;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Settings;

/// <summary>How long backups are kept.</summary>
internal sealed class BackupsPage : SavedPage
{
    private readonly PreferencesService _preferences;
    private readonly NumericUpDown _days = Build.Number(1, AppPreferences.MaxBackupDays, width: 70);

    public BackupsPage(PreferencesService preferences)
    {
        _preferences = preferences;
        Field("Days of backups to keep", _days);
        Note("A backup is made when WageTracker closes and before a pay period is approved or reopened. Some weekly and monthly " +
            "backups are kept longer.");
        SaveButton(_days);
    }

    protected override async Task LoadFieldsAsync() => _days.Value = (await _preferences.GetAsync()).BackupDays;

    protected override async Task SaveFieldsAsync() =>
        await _preferences.SaveAsync(await _preferences.GetAsync() with { BackupDays = (int)_days.Value });
}
