using System.Security.Cryptography;
using WageTracker.Application.Abstractions;

namespace WageTracker.Infrastructure.Persistence;

/// <summary>
/// Encrypts the database file with a random key. The key is sealed with the password and with a recovery code in a file next to the
/// database (see <see cref="KeyEnvelope"/>), and in every protected backup.
/// </summary>
public sealed class SqliteDatabaseProtection(StorageOptions options, SqliteConnectionFactory db) : IDatabaseProtection
{
    public bool IsProtected => db.IsProtected;

    public bool IsUnlocked => !db.IsProtected || db.Key is not null;

    // Deriving a key takes a noticeable part of a second on purpose, so it is kept off the UI thread.
    public Task<UnlockResult> UnlockAsync(string secret) => Task.Run(() =>
    {
        if (!db.IsProtected)
            return UnlockResult.Password;
        if (db.ReadEnvelope().Open(secret) is not { } opened)
            return UnlockResult.Wrong;
        if (db.Key is null && !db.TryUnlock(opened.Key))
            throw new InvalidDataException("The password is right, but the database is damaged. Restore it from a backup.");
        return opened.WithRecoveryCode ? UnlockResult.RecoveryCode : UnlockResult.Password;
    });

    public Task<ProtectionResult> ProtectAsync(string password) => Task.Run(async () =>
    {
        if (db.IsProtected)
            throw new InvalidOperationException("The database already has a password.");
        var key = RandomNumberGenerator.GetBytes(KeyEnvelope.KeyBytes);
        var code = KeyEnvelope.NewRecoveryCode();
        var envelope = KeyEnvelope.Create(key, password, code);
        await ReplaceWithKeyAsync(key, envelope);
        return new ProtectionResult(code, ProtectBackups(await FoldersAsync(), key, envelope));
    });

    public Task ChangePasswordAsync(string password) => Task.Run(() =>
        db.WriteEnvelope(db.ReadEnvelope().WithPassword(RequireKey(), password)));

    public Task<string> ReplaceRecoveryCodeAsync() => Task.Run(() =>
    {
        var code = KeyEnvelope.NewRecoveryCode();
        db.WriteEnvelope(db.ReadEnvelope().WithRecoveryCode(RequireKey(), code));
        return code;
    });

    public Task RemoveAsync() => Task.Run(() =>
    {
        RequireKey();
        return ReplaceWithKeyAsync(null, null);
    });

    private byte[] RequireKey() => db.Key ?? throw new InvalidOperationException("The database is locked.");

    /// <summary>Makes a copy with the other key, checks it, and swaps it in, so a failure along the way changes nothing.</summary>
    private async Task ReplaceWithKeyAsync(byte[]? key, KeyEnvelope? envelope)
    {
        var copy = options.DatabasePath + ".changing";
        try
        {
            await using (var source = await db.OpenAsync())
                DatabaseFile.Copy(source, db.Key, null, copy);
            DatabaseFile.ChangeKey(copy, db.Key, key);
            db.Replace(copy, key, envelope);
        }
        finally
        {
            File.Delete(copy);
        }
    }

    /// <summary>The folders that can hold plain copies of the database: the backups, and the copies made before upgrades.</summary>
    private async Task<IReadOnlyList<string>> FoldersAsync()
    {
        var preferences = await new SqliteAppPreferencesRepository(db).GetAsync();
        return new[] { options.BackupsFolder, preferences.BackupsFolder, preferences.SecondBackupsFolder }
            .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <returns>The files that couldn't be encrypted, and the folders that couldn't be reached.</returns>
    private List<string> ProtectBackups(IReadOnlyList<string> folders, byte[] key, KeyEnvelope envelope)
    {
        var dataFolder = Path.GetDirectoryName(options.DatabasePath) ?? "";
        var plain = folders.SelectMany(BackupFolder.List).Where(b => !b.IsProtected).Select(b => b.Path)
            .Concat(Directory.GetFiles(dataFolder, "* before upgrade from version *" + DatabaseFile.PlainExtension));

        // A drive that isn't plugged in may hold backups too, so it is reported as a whole.
        var failed = folders.Where(f => f != options.BackupsFolder && !Directory.Exists(f)).ToList();
        foreach (var path in plain.ToList())
        {
            var (copy, target) = (path + ".partial", Path.ChangeExtension(path, DatabaseFile.ProtectedExtension));
            try
            {
                DatabaseFile.CopyBytes(path, copy);
                DatabaseFile.ChangeKey(copy, null, key);
                DatabaseFile.Wrap(copy, envelope, target);
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or Microsoft.Data.Sqlite.SqliteException)
            {
                failed.Add(path);
            }
            finally
            {
                TryDelete(copy);
            }
        }
        return failed;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
