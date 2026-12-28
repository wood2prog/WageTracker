namespace WageTracker.Application.Abstractions;

/// <summary>Encrypts the database with a password. Implemented by Infrastructure.</summary>
public interface IDatabaseProtection
{
    /// <summary>Whether the database is encrypted, so it can't be read without the password.</summary>
    bool IsProtected { get; }

    /// <summary>Whether the database can be read now.</summary>
    bool IsUnlocked { get; }

    /// <summary>Checks a password or recovery code, and opens the database with it if it is right.</summary>
    Task<UnlockResult> UnlockAsync(string secret);

    /// <summary>Encrypts the database and the backups made so far. The database must not be protected yet.</summary>
    Task<ProtectionResult> ProtectAsync(string password);

    /// <summary>Replaces the password. The recovery code stays.</summary>
    Task ChangePasswordAsync(string password);

    /// <summary>Makes a new recovery code. The one before stops working.</summary>
    Task<string> ReplaceRecoveryCodeAsync();

    /// <summary>Decrypts the database. Backups made while it was protected stay encrypted.</summary>
    Task RemoveAsync();
}

public enum UnlockResult
{
    Wrong,
    Password,

    /// <summary>It was the recovery code, so the password was probably forgotten.</summary>
    RecoveryCode,
}

/// <param name="RecoveryCode">Opens the database if the password is forgotten. It isn't kept anywhere, so show it now.</param>
/// <param name="BackupsNotEncrypted">Older backups that couldn't be encrypted and are still readable by anyone, and backup folders
/// that couldn't be reached.</param>
public sealed record ProtectionResult(string RecoveryCode, IReadOnlyList<string> BackupsNotEncrypted);
