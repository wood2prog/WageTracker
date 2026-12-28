using WageTracker.Application.Settings;
using WageTracker.WinForms.Common;

namespace WageTracker.WinForms.Settings;

/// <summary>Where backups go and how long they are kept.</summary>
internal sealed class BackupsPage : SavedPage
{
    private readonly PreferencesService _preferences;
    private readonly BackupService _backups;
    private readonly NumericUpDown _days = Build.Number(1, AppPreferences.MaxBackupDays, width: 70);
    private readonly TextBox _folder = FolderBox("Backups folder");
    private readonly TextBox _second = FolderBox("Second copy folder");
    private string? _chosenFolder;
    private string? _secondFolder;

    public BackupsPage(PreferencesService preferences, BackupService backups)
    {
        _preferences = preferences;
        _backups = backups;

        Field("Backups folder", Build.Row(_folder, Build.Button("Choose...", (_, _) => Choose(ref _chosenFolder)),
            Build.Button("Use the usual one", (_, _) => Set(ref _chosenFolder, null))));
        Note("A backup is made when WageTracker closes and before a pay period is approved or reopened.");
        Field("Second copy", Build.Row(_second, Build.Button("Choose...", (_, _) => Choose(ref _secondFolder)),
            Build.Button("None", (_, _) => Set(ref _secondFolder, null))));
        Note("Choose a folder on a USB drive or another computer, so the backups survive if this computer is lost or breaks.");
        Field("Days of backups to keep", _days);
        Note("Some weekly and monthly backups are kept longer.");
        SaveButton(_days);
    }

    protected override async Task LoadFieldsAsync()
    {
        var saved = await _preferences.GetAsync();
        _days.Value = saved.BackupDays;
        (_chosenFolder, _secondFolder) = (saved.BackupsFolder, saved.SecondBackupsFolder);
        _usualFolder = saved.BackupsFolder is null ? await _backups.GetFolderAsync() : null;
        ShowFolders();
    }

    private string? _usualFolder;

    protected override async Task SaveFieldsAsync() => await _preferences.SaveAsync(await _preferences.GetAsync() with
    {
        BackupDays = (int)_days.Value, BackupsFolder = _chosenFolder, SecondBackupsFolder = _secondFolder,
    });

    private void Choose(ref string? folder)
    {
        using var dialog = new FolderBrowserDialog { Description = "Choose a folder for backups", UseDescriptionForTitle = true };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            Set(ref folder, dialog.SelectedPath);
    }

    private void Set(ref string? folder, string? value)
    {
        folder = value;
        ShowFolders();
        MarkChanged();
    }

    private void ShowFolders()
    {
        _folder.Text = _chosenFolder ?? _usualFolder ?? "The usual one, in Documents";
        _second.Text = _secondFolder ?? "None";
    }

    private static TextBox FolderBox(string name) => new() { Width = 300, ReadOnly = true, AccessibleName = name };
}
