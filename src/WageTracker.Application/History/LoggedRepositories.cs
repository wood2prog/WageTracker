using WageTracker.Application.Abstractions;
using WageTracker.Application.Settings;
using WageTracker.Domain.Company;
using WageTracker.Domain.Employees;
using WageTracker.Domain.Payroll;
using WageTracker.Domain.TimeOff;
using WageTracker.Domain.TimeTracking;

namespace WageTracker.Application.History;

// Each of these passes everything on to another repository and records what a write changed. Every change goes through a
// repository, so nothing can be changed without being recorded. What was there before is read from the database, since
// the caller has already changed its own copy.

public sealed class LoggedEmployeeRepository(IEmployeeRepository inner, IPayrollSettingsRepository settings, ChangeRecorder recorder)
    : IEmployeeRepository
{
    public Task<Employee?> GetAsync(Guid id) => inner.GetAsync(id);

    public Task<IReadOnlyList<Employee>> ListAsync() => inner.ListAsync();

    public async Task AddAsync(Employee employee)
    {
        await inner.AddAsync(employee);
        await recorder.RecordAsync(employee.FullName, [], Descriptions.Parts(employee, await settings.GetAsync()));
    }

    public async Task UpdateAsync(Employee employee)
    {
        var current = await settings.GetAsync();
        var before = await inner.GetAsync(employee.Id) is { } saved ? Descriptions.Parts(saved, current) : [];
        await inner.UpdateAsync(employee);
        await recorder.RecordAsync(employee.FullName, before, Descriptions.Parts(employee, current));
    }

    public async Task RemoveAsync(Guid id)
    {
        var name = (await inner.GetAsync(id))?.FullName;
        await inner.RemoveAsync(id);
        if (name is not null)
            await recorder.RecordAsync(name, "Person deleted", name, null);
    }
}

public sealed class LoggedTimeEntryRepository(ITimeEntryRepository inner, IEmployeeRepository employees, ChangeRecorder recorder)
    : ITimeEntryRepository
{
    public Task<TimeEntry?> GetAsync(Guid id) => inner.GetAsync(id);

    public Task<IReadOnlyList<TimeEntry>> ListForEmployeeAsync(Guid employeeId, DateTime from, DateTime to) =>
        inner.ListForEmployeeAsync(employeeId, from, to);

    public async Task AddAsync(TimeEntry entry)
    {
        await inner.AddAsync(entry);
        await RecordAsync(null, entry);
    }

    public async Task UpdateAsync(TimeEntry entry)
    {
        var before = await inner.GetAsync(entry.Id);
        await inner.UpdateAsync(entry);
        await RecordAsync(before, entry);
    }

    public async Task RemoveAsync(Guid id)
    {
        var before = await inner.GetAsync(id);
        await inner.RemoveAsync(id);
        if (before is not null)
            await RecordAsync(before, null);
    }

    private async Task RecordAsync(TimeEntry? before, TimeEntry? after) => await recorder.RecordAsync(
        await employees.NameAsync((before ?? after)!.EmployeeId), "Shift",
        before is null ? null : Descriptions.Text(before), after is null ? null : Descriptions.Text(after));
}

public sealed class LoggedWeeklyHoursRepository(IWeeklyHoursRepository inner, IEmployeeRepository employees, ChangeRecorder recorder)
    : IWeeklyHoursRepository
{
    public Task<WeeklyHours?> GetAsync(Guid employeeId, DateOnly weekStart) => inner.GetAsync(employeeId, weekStart);

    public Task<IReadOnlyList<WeeklyHours>> ListForEmployeeAsync(Guid employeeId, DateOnly from, DateOnly to) =>
        inner.ListForEmployeeAsync(employeeId, from, to);

    public async Task SaveAsync(WeeklyHours hours)
    {
        var before = await inner.GetAsync(hours.EmployeeId, hours.Week.Start);
        await inner.SaveAsync(hours);
        await RecordAsync(before, hours);
    }

    public async Task RemoveAsync(Guid employeeId, DateOnly weekStart)
    {
        var before = await inner.GetAsync(employeeId, weekStart);
        await inner.RemoveAsync(employeeId, weekStart);
        if (before is not null)
            await RecordAsync(before, null);
    }

    private async Task RecordAsync(WeeklyHours? before, WeeklyHours? after)
    {
        var either = (before ?? after)!;
        await recorder.RecordAsync(await employees.NameAsync(either.EmployeeId), $"Hours for the week of {either.Week}",
            before is null ? null : Descriptions.Number(before.Hours), after is null ? null : Descriptions.Number(after.Hours));
    }
}

public sealed class LoggedTimeOffRepository(
    ITimeOffRepository inner, IEmployeeRepository employees, IPayrollSettingsRepository settings, ChangeRecorder recorder) : ITimeOffRepository
{
    public Task<CompensatedTimeOff?> GetAsync(Guid id) => inner.GetAsync(id);

    public Task<IReadOnlyList<CompensatedTimeOff>> ListForEmployeeAsync(Guid employeeId, DateOnly from, DateOnly to) =>
        inner.ListForEmployeeAsync(employeeId, from, to);

    public async Task AddAsync(CompensatedTimeOff timeOff)
    {
        await inner.AddAsync(timeOff);
        await recorder.RecordAsync(await employees.NameAsync(timeOff.EmployeeId), "Day off", null, await TextAsync(timeOff));
    }

    public async Task RemoveAsync(Guid id)
    {
        var before = await inner.GetAsync(id);
        await inner.RemoveAsync(id);
        if (before is not null)
            await recorder.RecordAsync(await employees.NameAsync(before.EmployeeId), "Day off", await TextAsync(before), null);
    }

    private async Task<string> TextAsync(CompensatedTimeOff timeOff) =>
        $"{Descriptions.Date(timeOff.Date)}, {(await settings.GetAsync())?.GetTimeOffType(timeOff.TimeOffTypeId).Name ?? "time off"}";
}

public sealed class LoggedPayrollSettingsRepository(IPayrollSettingsRepository inner, ChangeRecorder recorder) : IPayrollSettingsRepository
{
    public Task<PayrollSettings?> GetAsync() => inner.GetAsync();

    public async Task SaveAsync(PayrollSettings settings)
    {
        var before = Descriptions.Parts(await inner.GetAsync());
        await inner.SaveAsync(settings);
        await recorder.RecordAsync("Settings", before, Descriptions.Parts(settings));
    }
}

public sealed class LoggedCompanyProfileRepository(ICompanyProfileRepository inner, ChangeRecorder recorder) : ICompanyProfileRepository
{
    public Task<CompanyProfile> GetAsync() => inner.GetAsync();

    public async Task SaveAsync(CompanyProfile profile)
    {
        var before = Descriptions.Parts(await inner.GetAsync());
        await inner.SaveAsync(profile);
        await recorder.RecordAsync("Settings", before, Descriptions.Parts(profile));
    }
}

public sealed class LoggedAppPreferencesRepository(IAppPreferencesRepository inner, ChangeRecorder recorder) : IAppPreferencesRepository
{
    public Task<AppPreferences> GetAsync() => inner.GetAsync();

    public async Task SaveAsync(AppPreferences preferences)
    {
        var before = Descriptions.Parts(await inner.GetAsync());
        await inner.SaveAsync(preferences);
        await recorder.RecordAsync("Settings", before, Descriptions.Parts(preferences));
    }
}

public sealed class LoggedPayrollRunRepository(IPayrollRunRepository inner, ChangeRecorder recorder) : IPayrollRunRepository
{
    private const string About = "Payroll";

    public Task<PayrollRun?> GetContainingAsync(DateOnly date) => inner.GetContainingAsync(date);

    public Task<PayrollRun?> GetEndingOnAsync(DateOnly end) => inner.GetEndingOnAsync(end);

    public Task<IReadOnlyList<PayPeriod>> ListLockedPeriodsAsync(DateOnly from, DateOnly to) => inner.ListLockedPeriodsAsync(from, to);

    public Task<PayPeriod?> GetLatestLockedPeriodAsync() => inner.GetLatestLockedPeriodAsync();

    public Task<PayrollRun?> GetOldestUnsentAsync() => inner.GetOldestUnsentAsync();

    public Task<bool> HasStatementForAsync(Guid employeeId) => inner.HasStatementForAsync(employeeId);

    public Task<IReadOnlyList<PayrollReopening>> ListReopeningsAsync(DateOnly periodStart) => inner.ListReopeningsAsync(periodStart);

    public async Task AddAsync(PayrollRun run)
    {
        await inner.AddAsync(run);
        await recorder.RecordAsync(About, "Pay period approved", null, Descriptions.Text(run));
    }

    public async Task SaveSentAsync(PayrollRun run)
    {
        await inner.SaveSentAsync(run);
        var (sent, notSent) = ("Sent to the accountant", "Not sent");
        await recorder.RecordAsync(About, $"Report for {run.Period}", run.SentAt is null ? sent : notSent, run.SentAt is null ? notSent : sent);
    }

    public async Task ReopenAsync(PayrollRun run, PayrollReopening reopening)
    {
        await inner.ReopenAsync(run, reopening);
        await recorder.RecordAsync(About, "Pay period reopened", Descriptions.Text(run), $"Reason: {reopening.Reason}");
    }
}

internal static class EmployeeNames
{
    public static async Task<string> NameAsync(this IEmployeeRepository employees, Guid id) =>
        (await employees.GetAsync(id))?.FullName ?? "Someone deleted";
}
