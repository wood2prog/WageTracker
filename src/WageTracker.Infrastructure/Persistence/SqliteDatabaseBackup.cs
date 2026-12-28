using System.Globalization;
using WageTracker.Application.Abstractions;
using WageTracker.Domain.Calendar;

namespace WageTracker.Infrastructure.Persistence;

/// <summary>
/// Backs up the database with SQLite's online backup, which gives a consistent copy even while the database
/// is open. Backups are named "WageTracker yyyy-MM-dd HH-mm-ss.db"; only files matching that name are ever pruned.
/// </summary>
public sealed class SqliteDatabaseBackup(StorageOptions options, SqliteConnectionFactory db) : IDatabaseBackup
{
    /// <summary>Besides the daily backups, the last backup of each of the newest weeks and months is kept.</summary>
    public const int WeeksToKeep = 8;
    public const int MonthsToKeep = 12;

    private const string Prefix = "WageTracker ";
    private const string TimestampFormat = "yyyy-MM-dd HH-mm-ss";
    private const string Extension = ".db";

    public async Task<string?> BackupAsync(DateTime timestamp, int daysToKeep)
    {
        if (!File.Exists(options.DatabasePath))
            return null;

        Directory.CreateDirectory(options.BackupsFolder);
        var path = Path.Combine(options.BackupsFolder,
            Prefix + timestamp.ToString(TimestampFormat, CultureInfo.InvariantCulture) + Extension);
        var newest = Backups().FirstOrDefault().Path;

        await using (var source = await db.OpenAsync())
            DatabaseCopy.Create(source, path);

        if (newest is not null && newest != path && SameContents(newest, path))
        {
            File.Delete(path);
            return newest;
        }

        Prune(daysToKeep);
        return path;
    }

    /// <summary>
    /// Keeps every backup from the newest day, the last one of each of the newest <paramref name="daysToKeep"/> days that
    /// have any, and the last one of each recent week and month. So many backups in one day, or many days of backing up a
    /// database that has gone wrong, don't push out the older good ones.
    /// </summary>
    private void Prune(int daysToKeep)
    {
        var backups = Backups();
        if (backups.Count == 0)
            return;

        var keep = backups.Where(b => b.Taken.Date == backups[0].Taken.Date)
            .Concat(backups.DistinctBy(b => b.Taken.Date).Take(daysToKeep))
            .Concat(backups.DistinctBy(b => WorkWeek.Containing(DateOnly.FromDateTime(b.Taken)).Start).Take(WeeksToKeep))
            .Concat(backups.DistinctBy(b => (b.Taken.Year, b.Taken.Month)).Take(MonthsToKeep))
            .Select(b => b.Path)
            .ToHashSet();

        foreach (var (path, _) in backups.Where(b => !keep.Contains(b.Path)))
            File.Delete(path);
    }

    /// <summary>The backups in the folder, newest first.</summary>
    private List<(string Path, DateTime Taken)> Backups()
    {
        var backups = new List<(string Path, DateTime Taken)>();
        foreach (var path in Directory.GetFiles(options.BackupsFolder, Prefix + "*" + Extension))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (name.StartsWith(Prefix, StringComparison.Ordinal)
                && DateTime.TryParseExact(name[Prefix.Length..], TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var taken))
                backups.Add((path, taken));
        }
        return backups.OrderByDescending(b => b.Taken).ToList();
    }

    private static bool SameContents(string a, string b) =>
        new FileInfo(a).Length == new FileInfo(b).Length && File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
}
