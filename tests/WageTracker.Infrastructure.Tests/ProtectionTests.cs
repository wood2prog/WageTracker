using System.Text;
using Microsoft.Data.Sqlite;
using WageTracker.Application.Abstractions;
using WageTracker.Application.Settings;
using WageTracker.Domain.Common;
using WageTracker.Domain.Company;
using WageTracker.Infrastructure.Persistence;

namespace WageTracker.Infrastructure.Tests;

/// <summary>The password, protected backups, and restoring.</summary>
public sealed class ProtectionTests : IDisposable
{
    private const string Password = "correct horse battery";
    private static readonly DateTime Timestamp = new(2026, 9, 29, 17, 30, 5);

    private readonly TempDatabase _db = new();

    public void Dispose() => _db.Dispose();

    private SqliteDatabaseProtection Protection => new(_db.Options, _db.Factory);

    private SqliteDatabaseRestore Restore => new(_db.Options, _db.Factory);

    private static async Task SaveNameAsync(SqliteConnectionFactory factory, string name) =>
        await new SqliteCompanyProfileRepository(factory).SaveAsync(new CompanyProfile(name, null));

    private static async Task<string?> NameAsync(SqliteConnectionFactory factory) =>
        (await new SqliteCompanyProfileRepository(factory).GetAsync()).Name;

    private async Task<string> BackUpAsync(DateTime? at = null) =>
        (await new SqliteDatabaseBackup(_db.Options, _db.Factory).BackupAsync(at ?? Timestamp, AppPreferences.Default)).Path!;

    private static bool Contains(string path, string text) => Encoding.Latin1.GetString(File.ReadAllBytes(path)).Contains(text);

    /// <summary>The app as it is after starting again.</summary>
    private (SqliteConnectionFactory Factory, SqliteDatabaseProtection Protection, SqliteDatabaseRestore Restore) Restart(StorageOptions? options = null)
    {
        SqliteConnection.ClearAllPools();
        var factory = new SqliteConnectionFactory(options ?? _db.Options);
        return (factory, new(options ?? _db.Options, factory), new(options ?? _db.Options, factory));
    }

    [Fact]
    public async Task A_password_encrypts_the_database_and_the_backups_made_before()
    {
        await SaveNameAsync(_db.Factory, "Acme Tools");
        var backup = await BackUpAsync();
        var upgradeCopy = Path.Combine(_db.Folder, "test before upgrade from version 6.db");
        File.Copy(backup, upgradeCopy);
        SqliteConnection.ClearAllPools();
        Assert.True(Contains(_db.Options.DatabasePath, "Acme Tools"));

        var result = await Protection.ProtectAsync(Password);

        Assert.Empty(result.BackupsNotEncrypted);
        Assert.True(Protection is { IsProtected: true, IsUnlocked: true });
        Assert.Equal("Acme Tools", await NameAsync(_db.Factory));
        Assert.False(File.Exists(backup));
        Assert.False(File.Exists(upgradeCopy));
        SqliteConnection.ClearAllPools();
        foreach (var file in Directory.GetFiles(_db.Folder, "*", SearchOption.AllDirectories))
            Assert.False(Contains(file, "Acme Tools"), file);
        Assert.Equal(["WageTracker 2026-09-29 17-30-05.wtbackup"], Directory.GetFiles(_db.Options.BackupsFolder).Select(Path.GetFileName));
    }

    [Fact]
    public async Task A_backup_folder_that_is_not_plugged_in_is_reported()
    {
        var missing = Path.Combine(_db.Folder, "Unplugged");
        await new SqliteAppPreferencesRepository(_db.Factory).SaveAsync(AppPreferences.Default with { SecondBackupsFolder = missing });

        Assert.Equal([missing], (await Protection.ProtectAsync(Password)).BackupsNotEncrypted);
    }

    [Fact]
    public async Task The_password_or_the_recovery_code_opens_it_again()
    {
        await SaveNameAsync(_db.Factory, "Acme Tools");
        var code = (await Protection.ProtectAsync(Password)).RecoveryCode;

        var app = Restart();
        Assert.True(app.Protection is { IsProtected: true, IsUnlocked: false });
        await Assert.ThrowsAsync<SqliteException>(() => NameAsync(app.Factory));
        Assert.Equal(UnlockResult.Wrong, await app.Protection.UnlockAsync("correct horse"));
        Assert.Equal(UnlockResult.Password, await app.Protection.UnlockAsync(Password));
        Assert.Equal("Acme Tools", await NameAsync(app.Factory));

        app = Restart();
        Assert.Equal(UnlockResult.RecoveryCode, await app.Protection.UnlockAsync(code.ToLowerInvariant().Replace("-", " ")));
        Assert.Equal("Acme Tools", await NameAsync(app.Factory));
    }

    [Fact]
    public async Task The_password_and_the_recovery_code_are_replaced_separately()
    {
        await SaveNameAsync(_db.Factory, "Acme Tools");
        var first = (await Protection.ProtectAsync(Password)).RecoveryCode;
        await Protection.ChangePasswordAsync("another password");
        Assert.Equal(UnlockResult.Wrong, await Protection.UnlockAsync(Password));
        Assert.Equal(UnlockResult.Password, await Protection.UnlockAsync("another password"));
        Assert.Equal(UnlockResult.RecoveryCode, await Protection.UnlockAsync(first));

        var second = await Protection.ReplaceRecoveryCodeAsync();
        Assert.Equal(UnlockResult.Wrong, await Protection.UnlockAsync(first));
        Assert.Equal(UnlockResult.RecoveryCode, await Protection.UnlockAsync(second));
    }

    [Fact]
    public async Task Removing_the_password_makes_the_database_readable_again()
    {
        await SaveNameAsync(_db.Factory, "Acme Tools");
        await Protection.ProtectAsync(Password);

        await Protection.RemoveAsync();

        var app = Restart();
        Assert.False(app.Protection.IsProtected);
        Assert.Equal("Acme Tools", await NameAsync(app.Factory));
        Assert.Empty(Directory.GetFiles(_db.Folder, "*.key"));
    }

    [Fact]
    public async Task A_key_file_left_by_an_interrupted_change_does_not_lock_a_plain_database()
    {
        await SaveNameAsync(_db.Factory, "Acme Tools");
        File.WriteAllText(Path.Combine(_db.Folder, "test.key"), "{}");

        Assert.False(Protection.IsProtected);
        Assert.Equal("Acme Tools", await NameAsync(_db.Factory));
    }

    [Fact]
    public async Task An_unchanged_protected_database_is_not_backed_up_again()
    {
        await SaveNameAsync(_db.Factory, "Acme Tools");
        await Protection.ProtectAsync(Password);

        var first = await BackUpAsync();
        Assert.Equal(first, await BackUpAsync(Timestamp.AddDays(1)));
        await SaveNameAsync(_db.Factory, "Acme Hardware");
        Assert.NotEqual(first, await BackUpAsync(Timestamp.AddDays(2)));
    }

    [Fact]
    public async Task A_backup_replaces_the_database_and_what_was_there_is_kept()
    {
        await SaveNameAsync(_db.Factory, "Acme Tools");
        var backup = await BackUpAsync();
        await SaveNameAsync(_db.Factory, "Oops");

        Assert.False(await Restore.NeedsPasswordAsync(backup));
        var replaced = await Restore.RestoreAsync(backup, null, Timestamp.AddDays(1));

        Assert.Equal("Acme Tools", await NameAsync(_db.Factory));
        Assert.Equal("WageTracker replaced 2026-09-30 17-30-05.db", Path.GetFileName(replaced));
        Assert.Equal([true, false], Restore.List(AppPreferences.Default).Select(b => b.WasReplaced));
        await Restore.RestoreAsync(replaced!, null, Timestamp.AddDays(2)); // and back again
        Assert.Equal("Oops", await NameAsync(_db.Factory));
    }

    [Fact]
    public async Task A_protected_backup_restores_on_another_computer_with_its_password()
    {
        await SaveNameAsync(_db.Factory, "Acme Tools");
        await Protection.ProtectAsync(Password);
        var backup = await BackUpAsync();

        using var other = new TempDatabase();
        var app = Restart(other.Options);
        Assert.True(await app.Restore.NeedsPasswordAsync(backup));
        await Assert.ThrowsAsync<DomainException>(() => app.Restore.RestoreAsync(backup, "wrong password", Timestamp));
        Assert.False(File.Exists(other.Options.DatabasePath));

        Assert.Null(await app.Restore.RestoreAsync(backup, Password, Timestamp));

        Assert.Equal("Acme Tools", await NameAsync(app.Factory));
        app = Restart(other.Options);
        Assert.True(app.Protection is { IsProtected: true, IsUnlocked: false }); // the password came along
        Assert.Equal(UnlockResult.Password, await app.Protection.UnlockAsync(Password));
    }

    [Fact]
    public async Task Restoring_keeps_the_password_in_use()
    {
        await SaveNameAsync(_db.Factory, "Acme Tools");
        await Protection.ProtectAsync("an old password");
        var old = await BackUpAsync();
        await Protection.RemoveAsync();
        var plain = await BackUpAsync(Timestamp.AddDays(1));
        var keptPlain = Path.Combine(_db.Folder, "kept.db");
        File.Copy(plain, keptPlain);
        await Protection.ProtectAsync(Password);

        foreach (var (backup, secret) in new[] { (old, "an old password"), (keptPlain, null) })
        {
            Assert.Equal(secret is not null, await Restore.NeedsPasswordAsync(backup));
            await Restore.RestoreAsync(backup, secret, Timestamp.AddDays(2));
            Assert.Equal("Acme Tools", await NameAsync(_db.Factory));
            Assert.True(Protection.IsProtected);
            Assert.Equal(UnlockResult.Wrong, await Protection.UnlockAsync("an old password"));
            Assert.Equal(UnlockResult.Password, await Protection.UnlockAsync(Password));
        }
    }

    [Fact]
    public async Task A_damaged_database_can_be_replaced()
    {
        await SaveNameAsync(_db.Factory, "Acme Tools");
        var backup = await BackUpAsync();
        SqliteConnection.ClearAllPools();
        File.WriteAllText(_db.Options.DatabasePath, "This is no longer a database, whatever its name says.");
        File.WriteAllText(_db.Options.DatabasePath + "-journal", "Left over from a crash.");

        var app = Restart();
        await Assert.ThrowsAnyAsync<Exception>(() => NameAsync(app.Factory));
        await app.Restore.RestoreAsync(backup, null, Timestamp);

        Assert.Equal("Acme Tools", await NameAsync(app.Factory));
    }

    [Fact]
    public async Task Files_that_are_not_good_backups_are_refused()
    {
        await SaveNameAsync(_db.Factory, "Acme Tools");
        var text = Path.Combine(_db.Folder, "notes.txt");
        File.WriteAllText(text, "Hello, this is only a text file.");
        var another = Path.Combine(_db.Folder, "another.db");
        await using (var connection = new SqliteConnection($"Data Source={another};Pooling=False"))
        {
            await connection.OpenAsync();
            connection.Scalar("CREATE TABLE recipes (name TEXT); PRAGMA user_version = 3;");
        }
        await using (var connection = await _db.Factory.OpenAsync())
            connection.Scalar("PRAGMA user_version = 999");
        var newer = Path.Combine(_db.Folder, "newer.db");
        SqliteConnection.ClearAllPools();
        File.Copy(_db.Options.DatabasePath, newer);
        await using (var connection = new SqliteConnection($"Data Source={_db.Options.DatabasePath};Pooling=False"))
        {
            await connection.OpenAsync();
            connection.Scalar($"PRAGMA user_version = {Schema.Migrations.Length}");
        }

        foreach (var path in new[] { text, another, newer, Path.Combine(_db.Folder, "missing.db") })
            await Assert.ThrowsAsync<DomainException>(() => Restore.RestoreAsync(path, null, Timestamp));
        Assert.Equal("Acme Tools", await NameAsync(_db.Factory));
    }

    [Fact]
    public async Task A_protected_database_is_upgraded_with_a_protected_copy()
    {
        Directory.CreateDirectory(_db.Folder);
        await using (var old = new SqliteConnection($"Data Source={_db.Options.DatabasePath};Pooling=False"))
        {
            await old.OpenAsync();
            old.Scalar(string.Join(";", Schema.Migrations[..^1]) + $"; PRAGMA user_version = {Schema.Migrations.Length - 1};");
        }
        var key = new byte[KeyEnvelope.KeyBytes];
        DatabaseFile.ChangeKey(_db.Options.DatabasePath, null, key);
        _db.Factory.WriteEnvelope(KeyEnvelope.Create(key, Password, KeyEnvelope.NewRecoveryCode()));

        Assert.Equal(UnlockResult.Password, await Protection.UnlockAsync(Password));
        Assert.Null(await NameAsync(_db.Factory));

        var copy = Path.Combine(_db.Folder, $"test before upgrade from version {Schema.Migrations.Length - 1}.wtbackup");
        Assert.True(DatabaseFile.IsProtectedBackup(copy));
    }
}
