namespace WageTracker.Application.Abstractions;

/// <summary>Copies the database to the backups folder. Implemented by Infrastructure.</summary>
public interface IDatabaseBackup
{
    /// <summary>
    /// Writes a backup named for <paramref name="timestamp"/> and checks it, then deletes old backups. It keeps the last
    /// one of each of the newest <paramref name="daysToKeep"/> days that have any, plus some weekly and monthly ones.
    /// If nothing changed since the newest backup, that one is kept and no new one is made.
    /// </summary>
    /// <returns>The path of the backup that matches the database now, or null if there is no database yet to back up.</returns>
    Task<string?> BackupAsync(DateTime timestamp, int daysToKeep);
}
