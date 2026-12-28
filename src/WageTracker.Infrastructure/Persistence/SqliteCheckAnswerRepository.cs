using WageTracker.Application.Abstractions;

namespace WageTracker.Infrastructure.Persistence;

/// <summary>Remembers which payroll checks the user said are fine, so they aren't asked again after a restart.</summary>
public sealed class SqliteCheckAnswerRepository(SqliteConnectionFactory db) : ICheckAnswerRepository
{
    public async Task<IReadOnlySet<string>> ListAsync(DateOnly periodStart)
    {
        await using var connection = await db.OpenAsync();
        return (await connection.QueryAsync("SELECT check_key FROM payroll_check_answers WHERE period_start = $start",
            r => r.Text("check_key"), ("$start", periodStart))).ToHashSet();
    }

    public async Task AddAsync(DateOnly periodStart, string checkKey, DateTime answeredAt)
    {
        await using var connection = await db.OpenAsync();
        connection.Execute(null, """
            INSERT INTO payroll_check_answers (period_start, check_key, answered_at) VALUES ($start, $key, $at)
            ON CONFLICT (period_start, check_key) DO NOTHING
            """,
            ("$start", periodStart), ("$key", checkKey), ("$at", answeredAt));
    }

    public async Task RemoveAsync(DateOnly periodStart, string checkKey)
    {
        await using var connection = await db.OpenAsync();
        connection.Execute(null, "DELETE FROM payroll_check_answers WHERE period_start = $start AND check_key = $key",
            ("$start", periodStart), ("$key", checkKey));
    }
}
