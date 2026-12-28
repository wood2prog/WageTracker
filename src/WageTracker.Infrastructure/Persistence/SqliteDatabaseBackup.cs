using WageTracker.Application.Abstractions;
using WageTracker.Application.Settings;
using WageTracker.Domain.Calendar;

namespace WageTracker.Infrastructure.Persistence;

/// <summary>
/// Backs up the database to the backups folder, and to a second one if there is one. The backups of a protected database need its
/// password. See <see cref="BackupFolder"/> for the names; only files named like an automatic backup are ever pruned.
/// </summary>
public sealed class SqliteDatabaseBackup(StorageOptions options, SqliteConnectionFactory db) : IDatabaseBackup
{
    /// <summary>Besides the daily backups, the last backup of each of the newest weeks and months is kept.</summary>
    public const int WeeksToKeep = 8;
    public const int MonthsToKeep = 12;

    public string FolderFor(AppPreferences preferences) => preferences.BackupsFolder ?? options.BackupsFolder;

    public async Task<BackupResult> BackupAsync(DateTime timestamp, AppPreferences preferences)
    {
        if (!File.Exists(options.DatabasePath))
            return new BackupResult(null);

        var warnings = new List<string>();
        var folder = FolderFor(preferences);
        if (!CanUse(folder))
        {
            warnings.Add($"The backups folder {folder} isn't available, so the backup went to {options.BackupsFolder} instead.");
            folder = options.BackupsFolder;
        }

        Directory.CreateDirectory(folder);
        var path = await BackupToAsync(folder, timestamp, preferences.BackupDays);

        if (preferences.SecondBackupsFolder is { } second && !CopyTo(second, path, preferences.BackupDays))
            warnings.Add($"The second backup copy couldn't be saved in {second}. If it is on a USB drive, check that the drive is plugged in.");
        return new BackupResult(path, warnings.Count == 0 ? null : string.Join("\n\n", warnings));
    }

    private async Task<string> BackupToAsync(string folder, DateTime timestamp, int daysToKeep)
    {
        var envelope = db.CurrentEnvelope();
        var path = Path.Combine(folder, BackupFolder.NameFor(timestamp, envelope is not null));
        var newest = Automatic(folder).FirstOrDefault()?.Path;

        await using (var source = await db.OpenAsync())
            DatabaseFile.Copy(source, db.Key, envelope, path);

        if (newest is not null && newest != path && DatabaseFile.SameContents(newest, path))
        {
            File.Delete(path);
            return newest;
        }
        Prune(folder, daysToKeep);
        return path;
    }

    /// <returns>False if the folder can't be used.</returns>
    private static bool CopyTo(string folder, string backup, int daysToKeep)
    {
        var target = Path.Combine(folder, Path.GetFileName(backup));
        try
        {
            if (!CanUse(folder))
                return false;
            if (!File.Exists(target))
            {
                File.Copy(backup, target + ".partial", overwrite: true);
                File.Move(target + ".partial", target);
                Prune(folder, daysToKeep);
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Whether the folder is there, or can be made. A folder on a drive that isn't plugged in can't.</summary>
    private static bool CanUse(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Keeps every backup from the newest day, the last one of each of the newest <paramref name="daysToKeep"/> days that
    /// have any, and the last one of each recent week and month. So many backups in one day, or many days of backing up a
    /// database that has gone wrong, don't push out the older good ones.
    /// </summary>
    private static void Prune(string folder, int daysToKeep)
    {
        var backups = Automatic(folder);
        if (backups.Count == 0)
            return;

        var keep = backups.Where(b => b.Taken.Date == backups[0].Taken.Date)
            .Concat(backups.DistinctBy(b => b.Taken.Date).Take(daysToKeep))
            .Concat(backups.DistinctBy(b => WorkWeek.Containing(DateOnly.FromDateTime(b.Taken)).Start).Take(WeeksToKeep))
            .Concat(backups.DistinctBy(b => (b.Taken.Year, b.Taken.Month)).Take(MonthsToKeep))
            .Select(b => b.Path)
            .ToHashSet();

        foreach (var backup in backups.Where(b => !keep.Contains(b.Path)))
            File.Delete(backup.Path);
    }

    private static List<BackupFileDto> Automatic(string folder) => BackupFolder.List(folder).Where(b => !b.WasReplaced).ToList();
}
