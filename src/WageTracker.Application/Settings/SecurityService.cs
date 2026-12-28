using WageTracker.Application.Abstractions;
using WageTracker.Application.History;
using WageTracker.Domain.Common;

namespace WageTracker.Application.Settings;

/// <summary>The optional password that encrypts the database and its backups.</summary>
public sealed class SecurityService(IDatabaseProtection protection, ChangeRecorder recorder)
{
    public const int MinPasswordLength = 8;

    private const string About = "Security", Password = "Password";

    public bool IsProtected => protection.IsProtected;

    public bool IsUnlocked => protection.IsUnlocked;

    /// <summary>Checks a password or recovery code, and opens the database with it if it is right.</summary>
    public Task<UnlockResult> UnlockAsync(string secret) => protection.UnlockAsync(secret);

    public async Task<ProtectionResult> AddPasswordAsync(string password, string repeated)
    {
        EnsureGood(password, repeated);
        var result = await protection.ProtectAsync(password);
        await recorder.RecordAsync(About, Password, null, "Added");
        return result;
    }

    /// <param name="current">The current password, or the recovery code if it was forgotten.</param>
    public async Task ChangePasswordAsync(string current, string password, string repeated)
    {
        await RequireAsync(current);
        EnsureGood(password, repeated);
        await protection.ChangePasswordAsync(password);
        await recorder.RecordAsync(About, Password, null, "Changed");
    }

    public async Task<string> ReplaceRecoveryCodeAsync(string current)
    {
        await RequireAsync(current);
        var code = await protection.ReplaceRecoveryCodeAsync();
        await recorder.RecordAsync(About, "Recovery code", null, "Replaced");
        return code;
    }

    public async Task RemovePasswordAsync(string current)
    {
        await RequireAsync(current);
        await protection.RemoveAsync();
        await recorder.RecordAsync(About, Password, "In use", null);
    }

    private async Task RequireAsync(string current)
    {
        if (await protection.UnlockAsync(current) == UnlockResult.Wrong)
            throw new DomainException("That isn't the current password.");
    }

    private static void EnsureGood(string password, string repeated)
    {
        if (password.Length < MinPasswordLength)
            throw new DomainException($"Use at least {MinPasswordLength} characters. A few unrelated words are easy to remember and hard to guess.");
        if (password != repeated)
            throw new DomainException("The two passwords aren't the same. Type the new password again.");
    }
}
