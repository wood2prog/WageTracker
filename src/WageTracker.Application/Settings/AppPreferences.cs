using WageTracker.Domain.Common;

namespace WageTracker.Application.Settings;

/// <summary>How the app itself behaves, apart from payroll.</summary>
/// <param name="BackupDays">How many days of automatic backups to keep.</param>
/// <param name="BackupsFolder">Where backups go, or null for the usual folder in Documents.</param>
/// <param name="SecondBackupsFolder">Another folder, such as on a USB drive, that gets a copy of each backup, or null for none.</param>
/// <param name="LockAfterMinutes">Minutes without use before the password is asked for again, or 0 for never.</param>
/// <param name="PasswordDeclined">Whether the user was offered a password and said no.</param>
/// <param name="LongWeekHours">A week with more hours worked than this is asked about before a pay period is approved.</param>
public sealed record AppPreferences(
    int BackupDays,
    string? BackupsFolder = null,
    string? SecondBackupsFolder = null,
    int LockAfterMinutes = AppPreferences.DefaultLockAfterMinutes,
    bool PasswordDeclined = false,
    int LongWeekHours = AppPreferences.DefaultLongWeekHours)
{
    public const int DefaultBackupDays = 10;
    public const int MaxBackupDays = 365;
    public const int DefaultLockAfterMinutes = 15;
    public const int DefaultLongWeekHours = 70;
    public const int MaxLongWeekHours = 7 * 24;

    /// <summary>Used until something is changed.</summary>
    public static AppPreferences Default { get; } = new(DefaultBackupDays);

    public void EnsureValid()
    {
        if (BackupDays is < 1 or > MaxBackupDays)
            throw new DomainException($"The number of days of backups to keep must be between 1 and {MaxBackupDays}.");
        if (LongWeekHours is < 1 or > MaxLongWeekHours)
            throw new DomainException($"The hours in an unusually long week must be between 1 and {MaxLongWeekHours}.");
        if (LockAfterMinutes < 0)
            throw new DomainException("The minutes before locking can't be less than zero.");
        if (SecondBackupsFolder is not null && string.Equals(BackupsFolder, SecondBackupsFolder, StringComparison.OrdinalIgnoreCase))
            throw new DomainException("Choose a different folder for the second copy.");
    }
}
