using Microsoft.Extensions.DependencyInjection;
using WageTracker.Application.Abstractions;
using WageTracker.Application.History;
using WageTracker.Infrastructure.Logging;
using WageTracker.Infrastructure.Persistence;
using WageTracker.Infrastructure.Reports;

namespace WageTracker.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the SQLite repositories, the database's backup, restore, and
    /// encryption, the PDF report writers, and the error log. The database is created and migrated
    /// the first time it is opened.
    /// </summary>
    public static IServiceCollection AddWageTrackerInfrastructure(this IServiceCollection services, Action<StorageOptions>? configure = null)
    {
        var options = new StorageOptions();
        configure?.Invoke(options);

        services.AddSingleton(options);
        services.AddSingleton<SqliteConnectionFactory>();
        services.AddSingleton<IChangeLog, SqliteChangeLog>();
        services.AddSingleton<ICurrentUser, WindowsUser>();
        services.AddSingleton<ChangeRecorder>();

        // Each repository is wrapped in one that records what changed.
        services.AddLogged<IPayrollSettingsRepository, SqlitePayrollSettingsRepository, LoggedPayrollSettingsRepository>();
        services.AddLogged<IEmployeeRepository, SqliteEmployeeRepository, LoggedEmployeeRepository>();
        services.AddLogged<ITimeEntryRepository, SqliteTimeEntryRepository, LoggedTimeEntryRepository>();
        services.AddLogged<IWeeklyHoursRepository, SqliteWeeklyHoursRepository, LoggedWeeklyHoursRepository>();
        services.AddLogged<ITimeOffRepository, SqliteTimeOffRepository, LoggedTimeOffRepository>();
        services.AddLogged<ICompanyProfileRepository, SqliteCompanyProfileRepository, LoggedCompanyProfileRepository>();
        services.AddLogged<IAppPreferencesRepository, SqliteAppPreferencesRepository, LoggedAppPreferencesRepository>();
        services.AddLogged<IPayrollRunRepository, SqlitePayrollRunRepository, LoggedPayrollRunRepository>();
        services.AddSingleton<ICheckAnswerRepository, SqliteCheckAnswerRepository>();
        services.AddSingleton<IPayrollReportWriter, PdfPayrollReportWriter>();
        services.AddSingleton<ITableReportWriter, PdfTableReportWriter>();
        services.AddSingleton<IImageValidator, ImageValidator>();
        services.AddSingleton<IDatabaseBackup, SqliteDatabaseBackup>();
        services.AddSingleton<IDatabaseRestore, SqliteDatabaseRestore>();
        services.AddSingleton<IDatabaseProtection, SqliteDatabaseProtection>();
        services.AddSingleton<IErrorLog, FileErrorLog>();
        return services;
    }

    private static void AddLogged<TRepository, TSqlite, TLogged>(this IServiceCollection services)
        where TRepository : class where TSqlite : class, TRepository where TLogged : TRepository
    {
        services.AddSingleton<TSqlite>();
        services.AddSingleton<TRepository>(sp => ActivatorUtilities.CreateInstance<TLogged>(sp, sp.GetRequiredService<TSqlite>()));
    }
}
