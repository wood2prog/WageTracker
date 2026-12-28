using WageTracker.Application.Abstractions;
using WageTracker.Application.History;

namespace WageTracker.Infrastructure.Persistence;

/// <summary>Saves the change history. Triggers in the database refuse to edit or remove what is there.</summary>
public sealed class SqliteChangeLog(SqliteConnectionFactory db) : IChangeLog
{
    public async Task AddAsync(IReadOnlyList<ChangeEntry> changes)
    {
        await using var connection = await db.OpenAsync();
        using var tx = connection.BeginTransaction();
        foreach (var c in changes)
        {
            connection.Execute(tx, """
                INSERT INTO change_log (changed_at, windows_user, about, what, before, after)
                VALUES ($at, $user, $about, $what, $before, $after)
                """,
                ("$at", c.At), ("$user", c.User), ("$about", c.About), ("$what", c.What), ("$before", c.Before), ("$after", c.After));
        }
        tx.Commit();
    }

    public async Task<IReadOnlyList<ChangeEntry>> ListAsync(string text, int limit)
    {
        await using var connection = await db.OpenAsync();
        // instr, unlike LIKE, has no characters with a special meaning.
        return await connection.QueryAsync("""
            SELECT * FROM change_log
            WHERE $text = '' OR instr(lower(about || char(10) || what || char(10) || COALESCE(before, '') || char(10)
                || COALESCE(after, '') || char(10) || windows_user), lower($text)) > 0
            ORDER BY id DESC LIMIT $limit
            """,
            r => new ChangeEntry(r.DateTime("changed_at"), r.Text("windows_user"), r.Text("about"), r.Text("what"),
                r.TextOrNull("before"), r.TextOrNull("after")),
            ("$text", text), ("$limit", limit));
    }
}

public sealed class WindowsUser : ICurrentUser
{
    public string Name => Environment.UserName;
}
