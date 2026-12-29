using WageTracker.Application.Abstractions;
using WageTracker.Application.Employees;
using WageTracker.Application.Payroll;
using WageTracker.Application.History;
using WageTracker.Application.Reports;
using WageTracker.Application.Settings;
using WageTracker.Application.TimeOff;
using WageTracker.Application.TimeTracking;
using WageTracker.Domain.Company;
using WageTracker.Domain.Employees;
using WageTracker.Domain.Payroll;
using WageTracker.Domain.TimeOff;
using WageTracker.Domain.TimeTracking;

namespace WageTracker.Application.Tests;

internal sealed class FakeClock(DateTime now) : IClock
{
    public DateTime Now { get; set; } = now;
}

internal sealed class InMemoryEmployees : IEmployeeRepository
{
    public Dictionary<Guid, Employee> Items { get; } = [];

    public Task<Employee?> GetAsync(Guid id) => Task.FromResult(Items.GetValueOrDefault(id));

    public Task<IReadOnlyList<Employee>> ListAsync() => Task.FromResult<IReadOnlyList<Employee>>(Items.Values.ToList());

    public Task AddAsync(Employee employee) { Items.Add(employee.Id, employee); return Task.CompletedTask; }

    public Task UpdateAsync(Employee employee) { Items[employee.Id] = employee; return Task.CompletedTask; }

    public Task RemoveAsync(Guid id) { Items.Remove(id); return Task.CompletedTask; }
}

internal sealed class InMemoryTimeEntries : ITimeEntryRepository
{
    public Dictionary<Guid, TimeEntry> Items { get; } = [];

    public Task<TimeEntry?> GetAsync(Guid id) => Task.FromResult(Items.GetValueOrDefault(id));

    public Task<IReadOnlyList<TimeEntry>> ListForEmployeeAsync(Guid employeeId, DateTime from, DateTime to) =>
        Task.FromResult<IReadOnlyList<TimeEntry>>(
            Items.Values.Where(e => e.EmployeeId == employeeId && e.Start < to && from < e.End).ToList());

    public Task AddAsync(TimeEntry entry) { Items.Add(entry.Id, entry); return Task.CompletedTask; }

    public Task UpdateAsync(TimeEntry entry) { Items[entry.Id] = entry; return Task.CompletedTask; }

    public Task RemoveAsync(Guid id) { Items.Remove(id); return Task.CompletedTask; }
}

internal sealed class InMemoryWeeklyHours : IWeeklyHoursRepository
{
    public Dictionary<(Guid EmployeeId, DateOnly WeekStart), WeeklyHours> Items { get; } = [];

    public Task<WeeklyHours?> GetAsync(Guid employeeId, DateOnly weekStart) =>
        Task.FromResult(Items.GetValueOrDefault((employeeId, weekStart)));

    public Task<IReadOnlyList<WeeklyHours>> ListForEmployeeAsync(Guid employeeId, DateOnly from, DateOnly to) =>
        Task.FromResult<IReadOnlyList<WeeklyHours>>(
            Items.Values.Where(w => w.EmployeeId == employeeId && w.Week.Start >= from && w.Week.Start <= to).ToList());

    public Task SaveAsync(WeeklyHours hours) { Items[(hours.EmployeeId, hours.Week.Start)] = hours; return Task.CompletedTask; }

    public Task RemoveAsync(Guid employeeId, DateOnly weekStart) { Items.Remove((employeeId, weekStart)); return Task.CompletedTask; }
}

internal sealed class InMemoryTimeOff : ITimeOffRepository
{
    public Dictionary<Guid, CompensatedTimeOff> Items { get; } = [];

    public Task<CompensatedTimeOff?> GetAsync(Guid id) => Task.FromResult(Items.GetValueOrDefault(id));

    public Task<IReadOnlyList<CompensatedTimeOff>> ListForEmployeeAsync(Guid employeeId, DateOnly from, DateOnly to) =>
        Task.FromResult<IReadOnlyList<CompensatedTimeOff>>(
            Items.Values.Where(t => t.EmployeeId == employeeId && t.Date >= from && t.Date <= to).ToList());

    public Task AddAsync(CompensatedTimeOff timeOff) { Items.Add(timeOff.Id, timeOff); return Task.CompletedTask; }

    public Task RemoveAsync(Guid id) { Items.Remove(id); return Task.CompletedTask; }
}

internal sealed class InMemorySettings : IPayrollSettingsRepository
{
    public PayrollSettings? Current { get; set; }

    public int SaveCount { get; private set; }

    public Task<PayrollSettings?> GetAsync() => Task.FromResult(Current);

    public Task SaveAsync(PayrollSettings settings) { Current = settings; SaveCount++; return Task.CompletedTask; }
}

internal sealed class InMemoryRuns : IPayrollRunRepository
{
    public List<PayrollRun> Items { get; } = [];

    public Task<PayrollRun?> GetContainingAsync(DateOnly date) =>
        Task.FromResult(Items.SingleOrDefault(r => r.Period.Contains(date)));

    public Task<PayrollRun?> GetEndingOnAsync(DateOnly end) =>
        Task.FromResult(Items.SingleOrDefault(r => r.Period.End == end));

    public Task<IReadOnlyList<PayPeriod>> ListLockedPeriodsAsync(DateOnly from, DateOnly to) =>
        Task.FromResult<IReadOnlyList<PayPeriod>>(
            Items.Select(r => r.Period).Where(p => p.Start <= to && from <= p.End).ToList());

    public Task<PayPeriod?> GetLatestLockedPeriodAsync() => Task.FromResult(Items.Select(r => r.Period).MaxBy(p => p.Start));

    public Task<PayrollRun?> GetOldestUnsentAsync() =>
        Task.FromResult(Items.Where(r => r.SentAt is null).MinBy(r => r.Period.Start));

    public Task<bool> HasStatementForAsync(Guid employeeId) =>
        Task.FromResult(Items.Any(r => r.StatementFor(employeeId) is not null));

    public Task AddAsync(PayrollRun run) { Items.Add(run); return Task.CompletedTask; }

    public Task SaveSentAsync(PayrollRun run) => Task.CompletedTask;

    public List<PayrollReopening> Reopenings { get; } = [];

    public Task ReopenAsync(PayrollRun run, PayrollReopening reopening)
    {
        Items.Remove(run);
        Reopenings.Add(reopening);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<PayrollReopening>> ListReopeningsAsync(DateOnly periodStart) =>
        Task.FromResult<IReadOnlyList<PayrollReopening>>(Reopenings.Where(r => r.PeriodStart == periodStart).ToList());
}

internal sealed class InMemoryCheckAnswers : ICheckAnswerRepository
{
    private readonly HashSet<(DateOnly, string)> _items = [];

    public Task<IReadOnlySet<string>> ListAsync(DateOnly periodStart) =>
        Task.FromResult<IReadOnlySet<string>>(_items.Where(i => i.Item1 == periodStart).Select(i => i.Item2).ToHashSet());

    public Task AddAsync(DateOnly periodStart, string checkKey, DateTime answeredAt) { _items.Add((periodStart, checkKey)); return Task.CompletedTask; }

    public Task RemoveAsync(DateOnly periodStart, string checkKey) { _items.Remove((periodStart, checkKey)); return Task.CompletedTask; }
}

/// <summary>Treats an image whose last byte is 0xBA as damaged.</summary>
internal sealed class FakeImageValidator : IImageValidator
{
    public bool IsReadable(byte[] image) => image[^1] != 0xBA;
}

internal sealed class RecordingReportWriter : IPayrollReportWriter
{
    public List<PayrollReport> Written { get; } = [];

    public Exception? Failure { get; set; }

    public Task<string> WriteAsync(PayrollReport report)
    {
        if (Failure is not null)
            throw Failure;
        Written.Add(report);
        return Task.FromResult($"report-{report.Run.Start:yyyy-MM-dd}.pdf");
    }

    /// <summary>Set to true as if the user had deleted the files.</summary>
    public bool FilesAreGone { get; set; }

    public Task<string?> FindAsync(PayrollReport report) =>
        Task.FromResult(FilesAreGone ? null : $"report-{report.Run.Start:yyyy-MM-dd}.pdf");
}

internal sealed class RecordingTableWriter : ITableReportWriter
{
    public List<(PayrollReport Report, ReportTable Table)> Written { get; } = [];

    public Task<string> WriteAsync(PayrollReport report, ReportTable table)
    {
        Written.Add((report, table));
        return Task.FromResult($"{table.Name}.pdf");
    }
}

internal sealed class InMemoryCompany : ICompanyProfileRepository
{
    public CompanyProfile Current { get; set; } = CompanyProfile.Empty;

    public Task<CompanyProfile> GetAsync() => Task.FromResult(Current);

    public Task SaveAsync(CompanyProfile profile) { Current = profile; return Task.CompletedTask; }
}

internal sealed class InMemoryPreferences : IAppPreferencesRepository
{
    public AppPreferences Current { get; set; } = AppPreferences.Default;

    public Task<AppPreferences> GetAsync() => Task.FromResult(Current);

    public Task SaveAsync(AppPreferences preferences) { Current = preferences; return Task.CompletedTask; }
}

internal sealed class RecordingBackup : IDatabaseBackup
{
    public List<(DateTime Timestamp, AppPreferences Preferences)> Calls { get; } = [];

    public Task<BackupResult> BackupAsync(DateTime timestamp, AppPreferences preferences)
    {
        Calls.Add((timestamp, preferences));
        return Task.FromResult(new BackupResult($"backup-{timestamp:yyyy-MM-dd}.db"));
    }

    public string FolderFor(AppPreferences preferences) => preferences.BackupsFolder ?? "Backups";
}

internal sealed class RecordingChangeLog : IChangeLog
{
    public List<ChangeEntry> Changes { get; } = [];

    public Task AddAsync(IReadOnlyList<ChangeEntry> changes) { Changes.AddRange(changes); return Task.CompletedTask; }

    public Task<IReadOnlyList<ChangeEntry>> ListAsync(string text, int limit) => Task.FromResult<IReadOnlyList<ChangeEntry>>(Changes);
}

internal sealed class FakeUser : ICurrentUser
{
    public string Name => "Tester";
}

/// <summary>Records the last backup restored. No backup needs a password.</summary>
internal sealed class FakeRestore : IDatabaseRestore
{
    public string? Restored { get; private set; }

    public IReadOnlyList<BackupFileDto> List(AppPreferences preferences) => [];

    public Task<bool> NeedsPasswordAsync(string path) => Task.FromResult(false);

    public Task<string?> RestoreAsync(string path, string? secret, DateTime now)
    {
        Restored = path;
        return Task.FromResult<string?>(null);
    }
}

/// <summary>A password without a database behind it.</summary>
internal sealed class FakeProtection : IDatabaseProtection
{
    public string? Password { get; private set; }

    public bool IsProtected => Password is not null;

    public bool IsUnlocked => true;

    public Task<UnlockResult> UnlockAsync(string secret) => Task.FromResult(
        secret == Password ? UnlockResult.Password : secret == "CODE" ? UnlockResult.RecoveryCode : UnlockResult.Wrong);

    public Task<ProtectionResult> ProtectAsync(string password) { Password = password; return Task.FromResult(new ProtectionResult("CODE", [])); }

    public Task ChangePasswordAsync(string password) { Password = password; return Task.CompletedTask; }

    public Task<string> ReplaceRecoveryCodeAsync() => Task.FromResult("CODE");

    public Task RemoveAsync() { Password = null; return Task.CompletedTask; }
}

/// <summary>All the services wired to in-memory repositories. Weekly schedule, payout on the 10th.</summary>
internal sealed class TestApp
{
    /// <summary>Sunday, September 6, 2026.</summary>
    public static readonly DateOnly Sunday = new(2026, 9, 6);

    public TestApp(DateTime? now = null)
    {
        Clock = new FakeClock(now ?? new DateTime(2026, 9, 29, 17, 0, 0));
        Settings.Current = PayrollSettings.CreateDefault(PayPeriodSchedule.Weekly(), payoutDayOfMonth: 10);
    }

    public FakeClock Clock { get; }
    public InMemoryEmployees Employees { get; } = new();
    public InMemoryTimeEntries TimeEntries { get; } = new();
    public InMemoryWeeklyHours WeeklyHours { get; } = new();
    public InMemoryTimeOff TimeOff { get; } = new();
    public InMemorySettings Settings { get; } = new();
    public InMemoryCompany Company { get; } = new();
    public InMemoryPreferences Preferences { get; } = new();
    public InMemoryRuns Runs { get; } = new();
    public InMemoryCheckAnswers CheckAnswers { get; } = new();
    public RecordingReportWriter Reports { get; } = new();
    public RecordingBackup Backup { get; } = new();
    public FakeRestore Restore { get; } = new();
    public FakeProtection Protection { get; } = new();
    public RecordingChangeLog ChangeLog { get; } = new();

    public ChangeRecorder Recorder => new(ChangeLog, new FakeUser(), Clock);
    public SecurityService SecurityService => new(Protection, Recorder);

    public BackupService BackupService => new(Preferences, Backup, Restore, Recorder, Clock);

    public EmployeeService EmployeeService => new(Employees, TimeEntries, WeeklyHours, TimeOff, Settings, Runs, Clock);
    public TimeEntryService TimeEntryService => new(TimeEntries, WeeklyHours, Employees, TimeOff, Settings, Runs, Clock);
    public TeamHoursService TeamHoursService => new(Employees, TimeEntries, WeeklyHours, TimeOff, Settings, Runs, Clock);
    public TimeOffService TimeOffService => new(TimeOff, Employees, Settings, Runs);
    public SettingsService SettingsService => new(Settings, Company, Runs, new FakeImageValidator());
    public PreferencesService PreferencesService => new(Preferences);
    public HolidayService HolidayService => new(Settings);
    public PayrollService PayrollService => new(Employees, TimeEntries, WeeklyHours, TimeOff, Settings, Company, Runs, CheckAnswers, Reports, Preferences, BackupService, Clock);

    public PayrollSettings CurrentSettings => Settings.Current!;

    public Task<EmployeeDto> AddHourlyAsync(
        decimal rate = 20m, EmploymentType type = EmploymentType.FullTime, TimeRecording recording = TimeRecording.Daily) =>
        EmployeeService.CreateAsync(new EmployeeInput(
            "Ada", "Lovelace", new DateOnly(1990, 12, 10), new DateOnly(2020, 1, 1), null, type, CompensationType.Hourly, rate, false, 50m, 10,
            recording));

    public Task<EmployeeDto> AddSalariedAsync(decimal annual = 52_000m, bool overtimeEligible = true) =>
        EmployeeService.CreateAsync(new EmployeeInput(
            "Grace", "Hopper", new DateOnly(1985, 12, 9), new DateOnly(2020, 1, 1), null, EmploymentType.FullTime, CompensationType.Salary, annual, overtimeEligible, 50m, 15));

    /// <summary>Monday through Friday, 8:00 for <paramref name="hoursPerDay"/> hours, in the week starting <paramref name="sunday"/>.</summary>
    public async Task WorkWeekAsync(Guid employeeId, decimal hoursPerDay, DateOnly? sunday = null)
    {
        for (var i = 1; i <= 5; i++)
        {
            var start = (sunday ?? Sunday).AddDays(i).ToDateTime(new TimeOnly(8, 0));
            await TimeEntryService.RecordAsync(employeeId, start, start.AddHours((double)hoursPerDay));
        }
    }

    /// <summary>Changes the pay schedule and leaves the other general settings as they are.</summary>
    public async Task<PayrollSettingsDto> ChangeScheduleAsync(ScheduleInput schedule)
    {
        var (payroll, name, logo) = await SettingsService.GetGeneralAsync();
        return (await SettingsService.SaveGeneralAsync(new GeneralSettingsInput(schedule, payroll.PayoutDayOfMonth, payroll.OvertimeThresholdHours,
            payroll.DailyOvertimeThresholdHours, payroll.TimeOffCountsTowardOvertime, payroll.UnusedVacation, name, logo))).Payroll;
    }
}
