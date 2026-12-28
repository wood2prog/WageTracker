using Microsoft.Data.Sqlite;

namespace WageTracker.Infrastructure.Persistence;

/// <summary>
/// Opens connections to the database, creating and migrating it on first use. It also knows whether the database is encrypted,
/// and holds the key once the password was given.
/// </summary>
public sealed class SqliteConnectionFactory(StorageOptions options)
{
    private readonly Lock _migrationLock = new();
    private bool _migrated;
    private byte[]? _key;

    /// <summary>The database's sealed key, in a file next to it.</summary>
    private string KeyPath => Path.ChangeExtension(options.DatabasePath, ".key");

    /// <summary>
    /// Whether the database is encrypted. The database itself decides: a key file left from an interrupted change means nothing
    /// while the database is plain.
    /// </summary>
    internal bool IsProtected => File.Exists(options.DatabasePath) && !DatabaseFile.IsPlain(options.DatabasePath) && File.Exists(KeyPath);

    /// <summary>The database's key, or null if it isn't encrypted or is still locked.</summary>
    internal byte[]? Key => _key;

    public async Task<SqliteConnection> OpenAsync()
    {
        if (Path.GetDirectoryName(options.DatabasePath) is { Length: > 0 } folder)
            Directory.CreateDirectory(folder);

        var connection = new SqliteConnection(DatabaseFile.ConnectionString(options.DatabasePath, _key, pooling: true));
        try
        {
            await connection.OpenAsync();
            EnsureMigrated(connection);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    internal KeyEnvelope ReadEnvelope() => KeyEnvelope.FromBytes(File.ReadAllBytes(KeyPath));

    internal KeyEnvelope? CurrentEnvelope() => IsProtected ? ReadEnvelope() : null;

    /// <summary>Saves the sealed key so that either the old or the new one is on disk, never part of one.</summary>
    internal void WriteEnvelope(KeyEnvelope envelope)
    {
        var partial = KeyPath + ".partial";
        using (var file = File.Create(partial))
        {
            file.Write(envelope.ToBytes());
            file.Flush(flushToDisk: true);
        }
        File.Move(partial, KeyPath, overwrite: true);
    }

    /// <summary>Uses <paramref name="key"/> for the encrypted database.</summary>
    /// <returns>False if it isn't the key.</returns>
    internal bool TryUnlock(byte[] key)
    {
        if (DatabaseFile.Check(options.DatabasePath, key) is not null)
            return false;
        _key = key;
        return true;
    }

    /// <summary>
    /// Puts another database file in place of this one. The key file is written first, since an encrypted database without it is
    /// lost, while a key file next to a plain database does no harm.
    /// </summary>
    /// <param name="envelope">The new database's sealed key, or null if it isn't encrypted.</param>
    internal void Replace(string newDatabase, byte[]? key, KeyEnvelope? envelope)
    {
        SqliteConnection.ClearAllPools(); // releases the file
        if (envelope is not null)
            WriteEnvelope(envelope);
        // SQLite would apply a journal left by a crash to the new file.
        File.Delete(options.DatabasePath + "-journal");
        File.Move(newDatabase, options.DatabasePath, overwrite: true);
        if (envelope is null)
            File.Delete(KeyPath);
        _key = key;
        _migrated = false;
    }

    /// <summary>
    /// Where the database is copied before an upgrade changes it from schema <paramref name="version"/>. It is next to the
    /// database, which is always writable, and is never pruned.
    /// </summary>
    internal string UpgradeCopyPath(int version) => Path.Combine(
        Path.GetDirectoryName(options.DatabasePath) ?? "",
        $"{Path.GetFileNameWithoutExtension(options.DatabasePath)} before upgrade from version {version}"
        + (_key is null ? DatabaseFile.PlainExtension : DatabaseFile.ProtectedExtension));

    private void EnsureMigrated(SqliteConnection connection)
    {
        lock (_migrationLock)
        {
            if (_migrated)
                return;

            var version = Convert.ToInt32(connection.Scalar("PRAGMA user_version"));
            if (version > Schema.Migrations.Length)
                throw new InvalidOperationException(
                    $"The database was created by a newer version of WageTracker (schema {version}).");

            if (version > 0 && version < Schema.Migrations.Length)
                DatabaseFile.Copy(connection, _key, CurrentEnvelope(), UpgradeCopyPath(version));

            for (var i = version; i < Schema.Migrations.Length; i++)
            {
                using var tx = connection.BeginTransaction();
                connection.Execute(tx, Schema.Migrations[i]);
                connection.Execute(tx, $"PRAGMA user_version = {i + 1}");
                tx.Commit();
            }
            _migrated = true;
        }
    }
}
