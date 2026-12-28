using WageTracker.Domain.Common;

namespace WageTracker.Application.Settings;

/// <summary>How the app itself behaves, apart from payroll.</summary>
/// <param name="BackupDays">How many days of automatic backups to keep.</param>
public sealed record AppPreferences(int BackupDays)
{
    public const int DefaultBackupDays = 10;
    public const int MaxBackupDays = 365;

    /// <summary>Used until something is changed.</summary>
    public static AppPreferences Default { get; } = new(DefaultBackupDays);

    public void EnsureValid()
    {
        if (BackupDays is < 1 or > MaxBackupDays)
            throw new DomainException($"The number of days of backups to keep must be between 1 and {MaxBackupDays}.");
    }
}
