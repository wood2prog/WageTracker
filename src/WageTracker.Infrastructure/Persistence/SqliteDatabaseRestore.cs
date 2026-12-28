using Microsoft.Data.Sqlite;
using WageTracker.Application.Abstractions;
using WageTracker.Application.Settings;
using WageTracker.Domain.Common;

namespace WageTracker.Infrastructure.Persistence;

/// <summary>Puts a backup in place of the database after checking a copy of it. The backup itself isn't touched.</summary>
public sealed class SqliteDatabaseRestore(StorageOptions options, SqliteConnectionFactory db) : IDatabaseRestore
{
    public IReadOnlyList<BackupFileDto> List(AppPreferences preferences) =>
        new[] { preferences.BackupsFolder, options.BackupsFolder, preferences.SecondBackupsFolder }
            .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)
            .SelectMany(BackupFolder.List)
            .DistinctBy(b => Path.GetFileName(b.Path)) // the second folder has copies of the same backups
            .OrderByDescending(b => b.Taken)
            .ToList();

    public Task<bool> NeedsPasswordAsync(string path) => Task.Run(() =>
        DatabaseFile.IsProtectedBackup(path) && (db.Key is not { } key || !IsKeyOf(path, key)));

    public Task<string?> RestoreAsync(string path, string? secret, DateTime now) => Task.Run(() =>
    {
        if (Path.GetDirectoryName(options.DatabasePath) is { Length: > 0 } folder)
            Directory.CreateDirectory(folder);
        var copy = options.DatabasePath + ".restoring";
        try
        {
            var (key, envelope) = Extract(path, secret, copy);
            if (DatabaseFile.Check(copy, key) is not null)
                throw new DomainException("That backup is damaged. Choose another one.");
            EnsureIsWageTracker(copy, key);

            // Someone who is working with a password keeps it, whatever the backup had.
            if (db.Key is { } current)
            {
                if (key is null || !key.AsSpan().SequenceEqual(current))
                    DatabaseFile.ChangeKey(copy, key, current);
                (key, envelope) = (current, db.ReadEnvelope());
            }

            var replaced = SetAside(now);
            db.Replace(copy, key, envelope);
            return replaced;
        }
        finally
        {
            File.Delete(copy);
        }
    });

    /// <summary>Writes the backup's database to <paramref name="copy"/>, still encrypted if it was.</summary>
    private (byte[]? Key, KeyEnvelope? Envelope) Extract(string path, string? secret, string copy)
    {
        if (!File.Exists(path))
            throw new DomainException("That backup is no longer there.");
        if (!DatabaseFile.IsProtectedBackup(path))
        {
            if (!DatabaseFile.IsPlain(path))
                throw new DomainException("That file isn't a WageTracker backup.");
            DatabaseFile.CopyBytes(path, copy);
            return (null, null);
        }

        var envelope = ReadEnvelope(path);
        DatabaseFile.Unwrap(path, copy);
        if (secret is null && db.Key is { } current && DatabaseFile.Check(copy, current) is null)
            return (current, envelope);
        if (envelope.Open(secret ?? "") is not { } opened)
            throw new DomainException("That isn't the password or recovery code this backup was made with.");
        return (opened.Key, envelope);
    }

    private static KeyEnvelope ReadEnvelope(string path)
    {
        try
        {
            return DatabaseFile.ReadEnvelope(path);
        }
        catch (InvalidDataException ex)
        {
            throw new DomainException(ex.Message);
        }
    }

    private static void EnsureIsWageTracker(string copy, byte[]? key)
    {
        var version = DatabaseFile.SchemaVersion(copy, key);
        if (version > Schema.Migrations.Length)
            throw new DomainException("That backup was made by a newer version of WageTracker. Install the newest version first.");
        using var connection = new SqliteConnection(DatabaseFile.ConnectionString(copy, key, pooling: false));
        connection.Open();
        if (version == 0 || Convert.ToInt32(connection.Scalar(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('settings', 'employees', 'payroll_runs')")) != 3)
            throw new DomainException("That file isn't a WageTracker backup.");
    }

    private bool IsKeyOf(string path, byte[] key)
    {
        var copy = options.DatabasePath + ".checking";
        try
        {
            DatabaseFile.Unwrap(path, copy);
            return DatabaseFile.Check(copy, key) is null;
        }
        catch (InvalidDataException)
        {
            return false;
        }
        finally
        {
            File.Delete(copy);
        }
    }

    /// <summary>
    /// Keeps the database that is about to be replaced. It isn't checked first, because it may be damaged, which is a good reason
    /// to restore a backup.
    /// </summary>
    private string? SetAside(DateTime now)
    {
        if (!File.Exists(options.DatabasePath))
            return null;
        SqliteConnection.ClearAllPools();
        Directory.CreateDirectory(options.BackupsFolder);
        var path = Path.Combine(options.BackupsFolder, BackupFolder.NameFor(now, db.IsProtected, wasReplaced: true));
        if (db.IsProtected)
            DatabaseFile.Wrap(options.DatabasePath, db.ReadEnvelope(), path);
        else
            DatabaseFile.CopyBytes(options.DatabasePath, path);
        return path;
    }
}
