using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace WageTracker.Infrastructure.Persistence;

/// <summary>
/// Works on database files directly: copying, checking, and encrypting them. A protected backup is one file that holds the
/// encrypted database together with its <see cref="KeyEnvelope"/>, so it can be opened on any computer with the password.
/// </summary>
internal static class DatabaseFile
{
    /// <summary>The extension of a backup anyone can open, which is a plain SQLite database.</summary>
    public const string PlainExtension = ".db";

    /// <summary>The extension of a backup that needs a password.</summary>
    public const string ProtectedExtension = ".wtbackup";

    private static readonly byte[] SqliteHeader = "SQLite format 3\0"u8.ToArray();
    private static readonly byte[] ProtectedHeader = "WageTracker backup 1\n"u8.ToArray();

    static DatabaseFile() => SQLitePCL.Batteries_V2.Init();

    /// <param name="key">The key, or null if the file isn't encrypted.</param>
    public static string ConnectionString(string path, byte[]? key, bool pooling)
    {
        var builder = new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true, Pooling = pooling };
        if (key is not null)
            builder.Password = RawKey(key);
        return builder.ToString();
    }

    public static bool IsPlain(string path) => StartsWith(path, SqliteHeader);

    public static bool IsProtectedBackup(string path) => StartsWith(path, ProtectedHeader);

    /// <summary>
    /// Copies an open database to <paramref name="path"/> and checks the copy. The file appears under its real name only once it
    /// is complete and sound, replacing any file already there. Copying the file itself, while nothing can write to it, works
    /// for encrypted databases too and gives the same bytes when nothing changed.
    /// </summary>
    /// <param name="envelope">Makes a protected backup, if the database is encrypted.</param>
    public static void Copy(SqliteConnection source, byte[]? key, KeyEnvelope? envelope, string path)
    {
        var (copy, partial) = (path + ".copy", path + ".partial");
        try
        {
            using (var hold = source.CreateCommand())
            {
                hold.CommandText = "BEGIN IMMEDIATE";
                hold.ExecuteNonQuery();
                try
                {
                    CopyBytes(source.DataSource, copy);
                }
                finally
                {
                    hold.CommandText = "ROLLBACK";
                    hold.ExecuteNonQuery();
                }
            }
            if (Check(copy, key) is not null)
                throw new InvalidDataException(
                    "The database appears to be damaged, so it was not backed up. Your earlier backups were kept.");
            if (envelope is null)
                File.Move(copy, partial, overwrite: true);
            else
                Wrap(copy, envelope, partial);
            File.Move(partial, path, overwrite: true);
        }
        finally
        {
            File.Delete(copy);
            File.Delete(partial);
        }
    }

    /// <returns>What is wrong with the database, or null if it is sound.</returns>
    public static string? Check(string path, byte[]? key)
    {
        try
        {
            using var connection = Open(path, key);
            var result = connection.Scalar("PRAGMA integrity_check") as string;
            return result == "ok" ? null : result ?? "It can't be read.";
        }
        catch (SqliteException ex)
        {
            return ex.Message;
        }
    }

    public static int SchemaVersion(string path, byte[]? key)
    {
        using var connection = Open(path, key);
        return Convert.ToInt32(connection.Scalar("PRAGMA user_version"));
    }

    /// <summary>Encrypts, decrypts, or changes the key of a database file nothing else is using.</summary>
    public static void ChangeKey(string path, byte[]? from, byte[]? to)
    {
        using (var connection = Open(path, from))
            connection.Scalar($"PRAGMA rekey = '{(to is null ? "" : RawKey(to))}'");
        if (IsPlain(path) != (to is null) || Check(path, to) is not null)
            throw new InvalidDataException("The database couldn't be encrypted or decrypted, so nothing was changed.");
    }

    /// <summary>Puts an encrypted database and its envelope in one file.</summary>
    public static void Wrap(string database, KeyEnvelope envelope, string path)
    {
        var sealedKey = envelope.ToBytes();
        using var output = File.Create(path);
        output.Write(ProtectedHeader);
        output.Write(BitConverter.GetBytes(sealedKey.Length));
        output.Write(sealedKey);
        using var input = OpenShared(database);
        input.CopyTo(output);
        output.Flush(flushToDisk: true);
    }

    public static KeyEnvelope ReadEnvelope(string protectedBackup)
    {
        using var input = File.OpenRead(protectedBackup);
        return ReadEnvelope(input);
    }

    /// <summary>Takes the encrypted database out of a protected backup.</summary>
    public static void Unwrap(string protectedBackup, string database)
    {
        using var input = File.OpenRead(protectedBackup);
        ReadEnvelope(input);
        using var output = File.Create(database);
        input.CopyTo(output);
    }

    /// <summary>Copies a file that SQLite may have open.</summary>
    public static void CopyBytes(string from, string to)
    {
        using var input = OpenShared(from);
        using var output = File.Create(to);
        input.CopyTo(output);
        output.Flush(flushToDisk: true);
    }

    public static bool SameContents(string a, string b)
    {
        if (new FileInfo(a).Length != new FileInfo(b).Length)
            return false;
        using var first = File.OpenRead(a);
        using var second = File.OpenRead(b);
        return SHA256.HashData(first).AsSpan().SequenceEqual(SHA256.HashData(second));
    }

    private static KeyEnvelope ReadEnvelope(FileStream input)
    {
        try
        {
            input.Position = ProtectedHeader.Length;
            Span<byte> length = stackalloc byte[sizeof(int)];
            input.ReadExactly(length);
            var count = BitConverter.ToInt32(length);
            if (count is <= 0 or > 64 * 1024)
                throw new InvalidDataException("The backup is damaged.");
            var bytes = new byte[count];
            input.ReadExactly(bytes);
            return KeyEnvelope.FromBytes(bytes);
        }
        catch (EndOfStreamException)
        {
            throw new InvalidDataException("The backup is damaged.");
        }
    }

    private static SqliteConnection Open(string path, byte[]? key)
    {
        // Without pooling, the file is released as soon as the connection closes.
        var connection = new SqliteConnection(ConnectionString(path, key, pooling: false));
        connection.Open();
        return connection;
    }

    private static FileStream OpenShared(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    /// <summary>The key itself, so the library doesn't derive another one from it.</summary>
    private static string RawKey(byte[] key) => "raw:" + Convert.ToHexString(key);

    private static bool StartsWith(string path, byte[] header)
    {
        if (!File.Exists(path))
            return false;
        using var file = OpenShared(path);
        var start = new byte[header.Length];
        return file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) == start.Length && start.AsSpan().SequenceEqual(header);
    }
}
