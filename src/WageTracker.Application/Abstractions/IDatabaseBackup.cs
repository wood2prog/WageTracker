using WageTracker.Application.Settings;

namespace WageTracker.Application.Abstractions;

/// <summary>Copies the database to the backups folder. Implemented by Infrastructure.</summary>
public interface IDatabaseBackup
{
    /// <summary>
    /// Writes a backup named for <paramref name="timestamp"/> and checks it, then deletes old backups. It keeps the last
    /// one of each of the newest <see cref="AppPreferences.BackupDays"/> days that have any, plus some weekly and monthly ones.
    /// If nothing changed since the newest backup, that one is kept and no new one is made.
    /// </summary>
    Task<BackupResult> BackupAsync(DateTime timestamp, AppPreferences preferences);

    /// <summary>The folder backups go to, which is the usual one unless the preferences name another.</summary>
    string FolderFor(AppPreferences preferences);
}

/// <param name="Path">The backup that matches the database now, or null if there is no database yet to back up.</param>
/// <param name="Warning">A folder that couldn't be used, in words for the user, or null if all went well.</param>
public sealed record BackupResult(string? Path, string? Warning = null);
