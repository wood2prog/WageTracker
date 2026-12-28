using WageTracker.Application.Abstractions;
using WageTracker.Domain.Common;
using WageTracker.Domain.Employees;
using WageTracker.Domain.Payroll;

namespace WageTracker.Application.Common;

internal static class RepositoryExtensions
{
    public static async Task<Employee> RequireAsync(this IEmployeeRepository employees, Guid id) =>
        await employees.GetAsync(id) ?? throw new NotFoundException("That employee no longer exists.");

    public static async Task<PayrollSettings> RequireAsync(this IPayrollSettingsRepository settings) =>
        await settings.GetAsync() ?? throw new SettingsNotConfiguredException();

    /// <summary>Loads the settings, applies <paramref name="change"/>, and saves them.</summary>
    public static async Task<PayrollSettings> ChangeAsync(this IPayrollSettingsRepository repository, Action<PayrollSettings> change)
    {
        var settings = await repository.RequireAsync();
        change(settings);
        await repository.SaveAsync(settings);
        return settings;
    }

    /// <summary>Throws if <paramref name="date"/> is in a locked pay period.</summary>
    public static async Task EnsureCanChangeAsync(this IPayrollRunRepository runs, DateOnly date)
    {
        foreach (var run in await runs.ListLockedOverlappingAsync(date, date))
            run.EnsureCanChange(date);
    }

    /// <summary>The last day of the latest locked pay period, or null if nothing is locked. No day through it can be paid again.</summary>
    public static async Task<DateOnly?> LockedThroughAsync(this IPayrollRunRepository runs) =>
        (await runs.GetLatestLockedAsync())?.Period.End;

    /// <summary>
    /// Throws if hours worked in [start, end) could not be paid: if any part is in a locked pay period, or before the first one.
    /// </summary>
    public static async Task EnsureCanBePaidAsync(this IPayrollRunRepository runs, DateTime start, DateTime end)
    {
        await runs.EnsureCanChangeAsync(start, end);
        if (await runs.LockedThroughAsync() is { } lockedThrough && DateOnly.FromDateTime(start) <= lockedThrough)
            throw new DomainException(
                $"{start:MMM d, yyyy} is before the first finalized pay period, so hours there can never be paid.");
    }

    /// <summary>Throws if any part of [start, end) is in a locked pay period.</summary>
    public static async Task EnsureCanChangeAsync(this IPayrollRunRepository runs, DateTime start, DateTime end)
    {
        foreach (var run in await runs.ListLockedOverlappingAsync(DateOnly.FromDateTime(start), DateOnly.FromDateTime(end)))
            run.EnsureCanChange(start, end);
    }
}
