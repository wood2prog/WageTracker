using WageTracker.Application.Abstractions;
using WageTracker.Domain.Company;

namespace WageTracker.Infrastructure.Persistence;

public sealed class SqliteCompanyProfileRepository(SqliteConnectionFactory db) : ICompanyProfileRepository
{
    public async Task<CompanyProfile> GetAsync()
    {
        await using var connection = await db.OpenAsync();
        return (await connection.QueryAsync("SELECT * FROM company_profile WHERE id = 1",
            r => new CompanyProfile(r.TextOrNull("name"), r.BlobOrNull("logo")))).SingleOrDefault() ?? CompanyProfile.Empty;
    }

    public async Task SaveAsync(CompanyProfile profile)
    {
        await using var connection = await db.OpenAsync();
        connection.Execute(null, """
            INSERT INTO company_profile (id, name, logo) VALUES (1, $name, $logo)
            ON CONFLICT (id) DO UPDATE SET name = excluded.name, logo = excluded.logo
            """,
            ("$name", profile.Name), ("$logo", profile.Logo));
    }
}
