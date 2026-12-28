using Microsoft.Data.Sqlite;

namespace WageTracker.Infrastructure.Persistence;

internal static class DatabaseCopy
{
    /// <summary>
    /// Copies an open database to <paramref name="path"/> with SQLite's online backup and checks the copy. The file
    /// appears under its real name only once it is complete and sound, replacing any file already there.
    /// </summary>
    public static void Create(SqliteConnection source, string path)
    {
        var partial = path + ".partial";
        File.Delete(partial);
        try
        {
            using (var destination = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = partial,
                Pooling = false, // release the file as soon as the copy is done
            }.ToString()))
            {
                destination.Open();
                source.BackupDatabase(destination);
                if (destination.Scalar("PRAGMA integrity_check") is not "ok")
                    throw new InvalidDataException(
                        "The database appears to be damaged, so it was not backed up. Your earlier backups were kept.");
            }
            File.Move(partial, path, overwrite: true);
        }
        finally
        {
            File.Delete(partial);
        }
    }
}
