using WageTracker.Application.Abstractions;
using WageTracker.Application.Settings;

namespace WageTracker.Infrastructure.Persistence;

public sealed class SqliteAppPreferencesRepository(SqliteConnectionFactory db) : IAppPreferencesRepository
{
    public async Task<AppPreferences> GetAsync()
    {
        await using var connection = await db.OpenAsync();
        return (await connection.QueryAsync("SELECT * FROM app_preferences WHERE id = 1",
            r => new AppPreferences(r.Int("backup_days")))).SingleOrDefault() ?? AppPreferences.Default;
    }

    public async Task SaveAsync(AppPreferences preferences)
    {
        await using var connection = await db.OpenAsync();
        connection.Execute(null, """
            INSERT INTO app_preferences (id, backup_days) VALUES (1, $days)
            ON CONFLICT (id) DO UPDATE SET backup_days = excluded.backup_days
            """,
            ("$days", preferences.BackupDays));
    }
}
