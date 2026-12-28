using WageTracker.Application.Settings;

namespace WageTracker.Application.Abstractions;

/// <summary>Puts a backup in place of the database. Implemented by Infrastructure.</summary>
public interface IDatabaseRestore
{
    /// <summary>The backups in the backup folders, newest first.</summary>
    IReadOnlyList<BackupFileDto> List(AppPreferences preferences);

    /// <summary>Whether the backup was made with a password that isn't the one the app is open with.</summary>
    Task<bool> NeedsPasswordAsync(string path);

    /// <summary>
    /// Checks a backup and puts it in place of the database. The database it replaces is kept in the backups folder. If the
    /// app is open with a password, that password stays; otherwise the restored database keeps the one it was backed up with.
    /// </summary>
    /// <param name="secret">The backup's password or recovery code, if <see cref="NeedsPasswordAsync"/>.</param>
    /// <returns>Where the replaced database was kept, or null if there was none.</returns>
    Task<string?> RestoreAsync(string path, string? secret, DateTime now);
}

/// <param name="Taken">When it was made.</param>
/// <param name="IsProtected">Whether it needs a password.</param>
/// <param name="WasReplaced">True for a database that was set aside when a backup was restored.</param>
public sealed record BackupFileDto(string Path, DateTime Taken, bool IsProtected, bool WasReplaced);
