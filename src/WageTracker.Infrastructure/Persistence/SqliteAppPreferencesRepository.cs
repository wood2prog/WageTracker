using WageTracker.Application.Abstractions;
using WageTracker.Application.Settings;

namespace WageTracker.Infrastructure.Persistence;

public sealed class SqliteAppPreferencesRepository(SqliteConnectionFactory db) : IAppPreferencesRepository
{
    public async Task<AppPreferences> GetAsync()
    {
        await using var connection = await db.OpenAsync();
        return (await connection.QueryAsync("SELECT * FROM app_preferences WHERE id = 1",
            r => new AppPreferences(r.Int("backup_days"), r.TextOrNull("backups_folder"), r.TextOrNull("second_backups_folder"),
                r.Int("lock_after_minutes"), r.Bool("password_declined"), r.Int("long_week_hours")))).SingleOrDefault() ?? AppPreferences.Default;
    }

    public async Task SaveAsync(AppPreferences preferences)
    {
        await using var connection = await db.OpenAsync();
        connection.Execute(null, """
            INSERT INTO app_preferences (id, backup_days, backups_folder, second_backups_folder, lock_after_minutes, password_declined,
                long_week_hours)
            VALUES (1, $days, $folder, $second, $lock, $declined, $longWeek)
            ON CONFLICT (id) DO UPDATE SET backup_days = excluded.backup_days, backups_folder = excluded.backups_folder,
                second_backups_folder = excluded.second_backups_folder, lock_after_minutes = excluded.lock_after_minutes,
                password_declined = excluded.password_declined, long_week_hours = excluded.long_week_hours
            """,
            ("$days", preferences.BackupDays), ("$folder", preferences.BackupsFolder), ("$second", preferences.SecondBackupsFolder),
            ("$lock", preferences.LockAfterMinutes), ("$declined", preferences.PasswordDeclined), ("$longWeek", preferences.LongWeekHours));
    }
}
