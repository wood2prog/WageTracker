using WageTracker.Application.Abstractions;
using WageTracker.Application.History;

namespace WageTracker.Application.Settings;

/// <summary>
/// Backs up and restores the database. The UI calls <see cref="BackupAsync"/> when the app exits, and finalizing or reopening
/// a pay period calls it first.
/// </summary>
public sealed class BackupService(
    IAppPreferencesRepository preferences, IDatabaseBackup backup, IDatabaseRestore restore, ChangeRecorder recorder, IClock clock)
{
    /// <summary>Backs up the database to the folders the preferences name, and keeps as many days of backups as they say.</summary>
    public async Task<BackupResult> BackupAsync() => await backup.BackupAsync(clock.Now, await preferences.GetAsync());

    /// <summary>The folder backups go to.</summary>
    public async Task<string> GetFolderAsync() => backup.FolderFor(await preferences.GetAsync());

    /// <summary>The backups that can be restored, newest first.</summary>
    /// <param name="usePreferences">False if the database can't be read yet, to look only in the usual folder.</param>
    public async Task<IReadOnlyList<BackupFileDto>> ListAsync(bool usePreferences = true) =>
        restore.List(usePreferences ? await preferences.GetAsync() : AppPreferences.Default);

    public Task<bool> NeedsPasswordAsync(string path) => restore.NeedsPasswordAsync(path);

    /// <summary>Puts a backup in place of everything in the app. The app has to load everything again afterward.</summary>
    /// <param name="secret">The backup's password or recovery code, if it needs one.</param>
    /// <returns>Where the replaced data was kept, or null if there was none.</returns>
    public async Task<string?> RestoreAsync(string path, string? secret = null)
    {
        var replaced = await restore.RestoreAsync(path, secret, clock.Now);
        await recorder.RecordAsync("Backups", "Backup restored", replaced is null ? null : $"Kept as {Path.GetFileName(replaced)}", Path.GetFileName(path));
        return replaced;
    }
}
