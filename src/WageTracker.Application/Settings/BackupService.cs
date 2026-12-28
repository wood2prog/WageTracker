using WageTracker.Application.Abstractions;

namespace WageTracker.Application.Settings;

/// <summary>
/// Backs up the database. The UI calls <see cref="BackupAsync"/> when the app exits, and finalizing or reopening a pay
/// period calls it first.
/// </summary>
public sealed class BackupService(IAppPreferencesRepository preferences, IDatabaseBackup backup, IClock clock)
{
    /// <summary>Backs up the database and keeps as many days of backups as the preferences say.</summary>
    /// <returns>The path of the backup that matches the database now, or null if there was nothing to back up.</returns>
    public async Task<string?> BackupAsync()
    {
        return await backup.BackupAsync(clock.Now, (await preferences.GetAsync()).BackupDays);
    }
}
