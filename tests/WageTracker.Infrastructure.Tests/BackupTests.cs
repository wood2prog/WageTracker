using Microsoft.Data.Sqlite;
using WageTracker.Application.Settings;
using WageTracker.Domain.Company;
using WageTracker.Infrastructure.Persistence;

namespace WageTracker.Infrastructure.Tests;

public sealed class BackupTests : IDisposable
{
    private static readonly DateTime Timestamp = new(2026, 9, 29, 17, 30, 5);

    private readonly TempDatabase _db = new();

    public void Dispose() => _db.Dispose();

    private SqliteDatabaseBackup Backup => new(_db.Options, _db.Factory);

    private async Task SaveCompanyAsync(string companyName)
    {
        await new SqliteCompanyProfileRepository(_db.Factory).SaveAsync(new CompanyProfile(companyName, null));
    }

    [Fact]
    public async Task Nothing_to_back_up_before_the_database_exists() =>
        Assert.Null(await Backup.BackupAsync(Timestamp, 10));

    [Fact]
    public async Task A_backup_is_a_dated_working_copy_of_the_database()
    {
        await SaveCompanyAsync("Acme Tools");

        var path = await Backup.BackupAsync(Timestamp, 10);

        Assert.Equal(Path.Combine(_db.Options.BackupsFolder, "WageTracker 2026-09-29 17-30-05.db"), path);
        var restored = new SqliteConnectionFactory(new StorageOptions { DatabasePath = path! });
        Assert.Equal("Acme Tools", (await new SqliteCompanyProfileRepository(restored).GetAsync()).Name);
    }

    [Fact]
    public async Task The_newest_days_are_kept_with_the_last_backup_of_each_week_and_month()
    {
        for (var i = 0; i < 12; i++) // Tuesday, September 29 through Saturday, October 10
            await ChangeAndBackUpAsync(Timestamp.AddDays(i), daysToKeep: 3);

        Assert.Equal(
            ["2026-09-30", "2026-10-03", "2026-10-08", "2026-10-09", "2026-10-10"], // month end, week end, newest 3 days
            BackupDates());
    }

    [Fact]
    public async Task Many_backups_in_one_day_do_not_push_out_older_ones()
    {
        await ChangeAndBackUpAsync(new DateTime(2026, 11, 1, 9, 0, 0), 10);
        await ChangeAndBackUpAsync(new DateTime(2026, 12, 1, 9, 0, 0), 10);
        for (var i = 0; i < 15; i++)
            await ChangeAndBackUpAsync(new DateTime(2026, 12, 28, 9, i, 0), 10);

        Assert.Equal(["2026-11-01", "2026-12-01"], BackupDates().Take(2));
        Assert.Equal(17, BackupDates().Count);

        await ChangeAndBackUpAsync(new DateTime(2026, 12, 29, 9, 0, 0), 10);
        Assert.Equal(["2026-11-01", "2026-12-01", "2026-12-28", "2026-12-29"], BackupDates());
    }

    [Fact]
    public async Task An_unchanged_database_is_not_backed_up_again()
    {
        await SaveCompanyAsync("Acme Tools");

        var first = await Backup.BackupAsync(Timestamp, 10);
        var second = await Backup.BackupAsync(Timestamp.AddDays(1), 10);
        await SaveCompanyAsync("Acme Hardware");
        var third = await Backup.BackupAsync(Timestamp.AddDays(2), 10);

        Assert.Equal(first, second);
        Assert.NotEqual(first, third);
        Assert.Equal(2, Directory.GetFiles(_db.Options.BackupsFolder).Length);
    }

    [Fact]
    public async Task A_damaged_database_does_not_replace_or_remove_good_backups()
    {
        // Enough rows that damage lands in the data, not the header the file is opened with.
        await using (var connection = await _db.Factory.OpenAsync())
        {
            using var command = connection.CreateCommand();
            command.CommandText = """
                WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 5000)
                INSERT INTO payroll_reopenings SELECT 'id-' || i, '2026-09-06', '2026-09-12', NULL, '2026-09-14', 'Reason ' || i, '0' FROM n;
                """;
            command.ExecuteNonQuery();
        }
        var good = await Backup.BackupAsync(Timestamp, 1);
        SqliteConnection.ClearAllPools();
        using (var file = File.OpenWrite(_db.Options.DatabasePath))
        {
            file.Position = file.Length / 2 / 4096 * 4096;
            file.Write(Enumerable.Repeat((byte)0xFF, 4096 * 4).ToArray());
        }

        await Assert.ThrowsAnyAsync<Exception>(() => Backup.BackupAsync(Timestamp.AddDays(40), 1));

        Assert.Equal([good!], Directory.GetFiles(_db.Options.BackupsFolder));
    }

    [Fact]
    public async Task The_database_is_copied_before_an_upgrade()
    {
        Directory.CreateDirectory(_db.Folder);
        await using (var old = new SqliteConnection($"Data Source={_db.Options.DatabasePath};Pooling=False"))
        {
            await old.OpenAsync();
            using var command = old.CreateCommand();
            command.CommandText = string.Join(";", Schema.Migrations[..6]) + "; PRAGMA user_version = 6;";
            command.ExecuteNonQuery();
        }

        await using (await _db.Factory.OpenAsync()) { }

        var copy = Path.Combine(_db.Folder, "test before upgrade from version 6.db");
        await using var copied = new SqliteConnection($"Data Source={copy};Pooling=False;Mode=ReadOnly");
        await copied.OpenAsync();
        Assert.Equal(6L, copied.Scalar("PRAGMA user_version"));
    }

    [Fact]
    public async Task A_new_database_needs_no_upgrade_copy()
    {
        await SaveCompanyAsync("Acme Tools");

        Assert.Equal([_db.Options.DatabasePath], Directory.GetFiles(_db.Folder, "*.db"));
    }

    private async Task ChangeAndBackUpAsync(DateTime timestamp, int daysToKeep)
    {
        await SaveCompanyAsync($"Acme {timestamp:s}");
        await Backup.BackupAsync(timestamp, daysToKeep);
    }

    private List<string> BackupDates() =>
        Directory.GetFiles(_db.Options.BackupsFolder).Select(f => Path.GetFileName(f)["WageTracker ".Length..][..10]).Order().ToList();

    [Fact]
    public async Task Other_files_in_the_backups_folder_are_never_deleted()
    {
        await SaveCompanyAsync("Acme Tools");
        Directory.CreateDirectory(_db.Options.BackupsFolder);
        var keepMe = Path.Combine(_db.Options.BackupsFolder, "WageTracker before upgrade.db");
        File.WriteAllText(keepMe, "mine");

        await ChangeAndBackUpAsync(Timestamp, 1);
        await ChangeAndBackUpAsync(Timestamp.AddDays(1), 1);

        Assert.True(File.Exists(keepMe));
        Assert.Equal(2, Directory.GetFiles(_db.Options.BackupsFolder).Length);
    }

    [Fact]
    public async Task Company_details_and_preferences_round_trip()
    {
        var company = new SqliteCompanyProfileRepository(_db.Factory);
        var preferences = new SqliteAppPreferencesRepository(_db.Factory);
        Assert.Null((await company.GetAsync()).Name);
        Assert.Equal(AppPreferences.Default, await preferences.GetAsync());

        await company.SaveAsync(new CompanyProfile("Acme Tools", TempDatabase.Png));
        await preferences.SaveAsync(new AppPreferences(30));

        var loaded = await company.GetAsync();
        Assert.Equal("Acme Tools", loaded.Name);
        Assert.Equal(TempDatabase.Png, loaded.Logo);
        Assert.Equal(new AppPreferences(30), await preferences.GetAsync());
    }

    [Fact]
    public async Task A_version_1_database_is_upgraded_with_the_default_backup_count()
    {
        Directory.CreateDirectory(_db.Folder);
        await using (var v1 = new SqliteConnection($"Data Source={_db.Options.DatabasePath};Pooling=False"))
        {
            await v1.OpenAsync();
            using var command = v1.CreateCommand();
            command.CommandText = Schema.Migrations[0] + """
                ;
                PRAGMA user_version = 1;
                INSERT INTO settings VALUES (1, 'Weekly', NULL, NULL, 10, '40', 1);
                INSERT INTO time_off_types VALUES ('00000000-0000-0000-0000-000000000001', 'Holiday', '8', 'Holiday', 0, 0);
                INSERT INTO time_off_types VALUES ('00000000-0000-0000-0000-000000000002', 'Vacation', '10', 'Vacation', 0, 1);
                """;
            command.ExecuteNonQuery();
        }

        Assert.NotNull(await new SqlitePayrollSettingsRepository(_db.Factory).GetAsync());
        Assert.Equal(AppPreferences.DefaultBackupDays, (await new SqliteAppPreferencesRepository(_db.Factory).GetAsync()).BackupDays);
        Assert.Null((await new SqliteCompanyProfileRepository(_db.Factory).GetAsync()).Name);
    }
}
