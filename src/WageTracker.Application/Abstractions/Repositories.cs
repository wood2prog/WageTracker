using WageTracker.Application.Settings;
using WageTracker.Domain.Company;
using WageTracker.Domain.Employees;
using WageTracker.Domain.Payroll;
using WageTracker.Domain.TimeOff;
using WageTracker.Domain.TimeTracking;

namespace WageTracker.Application.Abstractions;

// Implemented by Infrastructure. Each write is saved immediately; no use case changes more than one aggregate.

public interface IEmployeeRepository
{
    Task<Employee?> GetAsync(Guid id);

    Task<IReadOnlyList<Employee>> ListAsync();

    Task AddAsync(Employee employee);

    Task UpdateAsync(Employee employee);

    /// <summary>Removes an employee who has no hours, days off, or pay statements.</summary>
    Task RemoveAsync(Guid id);
}

public interface ITimeEntryRepository
{
    Task<TimeEntry?> GetAsync(Guid id);

    /// <summary>The employee's entries that overlap [from, to).</summary>
    Task<IReadOnlyList<TimeEntry>> ListForEmployeeAsync(Guid employeeId, DateTime from, DateTime to);

    Task AddAsync(TimeEntry entry);

    Task UpdateAsync(TimeEntry entry);

    Task RemoveAsync(Guid id);
}

public interface IWeeklyHoursRepository
{
    Task<WeeklyHours?> GetAsync(Guid employeeId, DateOnly weekStart);

    /// <summary>The employee's weekly totals for weeks starting from <paramref name="from"/> through <paramref name="to"/>, inclusive.</summary>
    Task<IReadOnlyList<WeeklyHours>> ListForEmployeeAsync(Guid employeeId, DateOnly from, DateOnly to);

    /// <summary>Adds the total, or replaces the employee's total for the same week.</summary>
    Task SaveAsync(WeeklyHours hours);

    Task RemoveAsync(Guid employeeId, DateOnly weekStart);
}

public interface ITimeOffRepository
{
    Task<CompensatedTimeOff?> GetAsync(Guid id);

    /// <summary>The employee's days off from <paramref name="from"/> through <paramref name="to"/>, inclusive.</summary>
    Task<IReadOnlyList<CompensatedTimeOff>> ListForEmployeeAsync(Guid employeeId, DateOnly from, DateOnly to);

    Task AddAsync(CompensatedTimeOff timeOff);

    Task RemoveAsync(Guid id);
}

/// <summary>There is one settings record, including its time-off types and holiday calendar.</summary>
public interface IPayrollSettingsRepository
{
    /// <summary>Null until settings are first set up.</summary>
    Task<PayrollSettings?> GetAsync();

    Task SaveAsync(PayrollSettings settings);
}

public interface ICompanyProfileRepository
{
    /// <summary>Empty until something is saved.</summary>
    Task<CompanyProfile> GetAsync();

    Task SaveAsync(CompanyProfile profile);
}

public interface IAppPreferencesRepository
{
    /// <summary>The defaults until something is saved.</summary>
    Task<AppPreferences> GetAsync();

    Task SaveAsync(AppPreferences preferences);
}

/// <summary>Finalized payroll runs. A period is locked while there is a run for it.</summary>
public interface IPayrollRunRepository
{
    /// <summary>The run whose period contains <paramref name="date"/>, if any.</summary>
    Task<PayrollRun?> GetContainingAsync(DateOnly date);

    /// <summary>The run whose period ends on <paramref name="end"/> (a Saturday), if any.</summary>
    Task<PayrollRun?> GetEndingOnAsync(DateOnly end);

    /// <summary>
    /// The locked periods that overlap <paramref name="from"/> through <paramref name="to"/>, inclusive. Reads only the
    /// periods, so it is cheap enough to check on every change.
    /// </summary>
    Task<IReadOnlyList<PayPeriod>> ListLockedPeriodsAsync(DateOnly from, DateOnly to);

    /// <summary>The latest locked period, or null if nothing is locked yet.</summary>
    Task<PayPeriod?> GetLatestLockedPeriodAsync();

    /// <summary>The earliest run whose report hasn't been marked as sent, or null if there is none.</summary>
    Task<PayrollRun?> GetOldestUnsentAsync();

    /// <summary>Whether any run has a pay statement for the employee.</summary>
    Task<bool> HasStatementForAsync(Guid employeeId);

    Task AddAsync(PayrollRun run);

    /// <summary>Saves the run's <see cref="PayrollRun.SentAt"/>. Nothing else about a locked run changes.</summary>
    Task SaveSentAsync(PayrollRun run);

    /// <summary>Removes the run, so its period is open again, and keeps the record of it.</summary>
    Task ReopenAsync(PayrollRun run, PayrollReopening reopening);

    /// <summary>The times the period starting <paramref name="periodStart"/> was reopened, oldest first.</summary>
    Task<IReadOnlyList<PayrollReopening>> ListReopeningsAsync(DateOnly periodStart);
}

/// <summary>The payroll checks the user has looked at and said are fine, by pay period and check key.</summary>
public interface ICheckAnswerRepository
{
    Task<IReadOnlySet<string>> ListAsync(DateOnly periodStart);

    /// <summary>Saves the answer. Answering the same check again changes nothing.</summary>
    Task AddAsync(DateOnly periodStart, string checkKey, DateTime answeredAt);

    Task RemoveAsync(DateOnly periodStart, string checkKey);
}
