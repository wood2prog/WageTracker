using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WageTracker.Infrastructure.Persistence;

/// <summary>
/// The database's key, sealed twice: once with the password and once with the recovery code. Either opens it, and changing one
/// doesn't affect the other or the database. It is safe to store next to the database, because it is useless without one of them.
/// </summary>
internal sealed record KeyEnvelope(int Version, KeyEnvelope.Seal Password, KeyEnvelope.Seal Recovery)
{
    public const int KeyBytes = 32;

    private const int CurrentVersion = 1;
    private const int SaltBytes = 16;
    private const int TagBytes = 16;
    private const int CodeLength = 25; // 125 bits

    /// <summary>OWASP's recommendation for PBKDF2 with SHA-256. It is stored with each seal, so it can be raised later.</summary>
    private const int Iterations = 600_000;

    /// <summary>No I, L, O, or U, which are easily misread.</summary>
    private const string CodeLetters = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <param name="Data">The nonce, the encrypted key, and the tag, one after the other.</param>
    internal sealed record Seal(int Iterations, byte[] Salt, byte[] Data);

    public static KeyEnvelope Create(byte[] key, string password, string recoveryCode) =>
        new(CurrentVersion, Close(key, Normalize(password)), Close(key, NormalizeCode(recoveryCode)));

    public KeyEnvelope WithPassword(byte[] key, string password) => this with { Password = Close(key, Normalize(password)) };

    public KeyEnvelope WithRecoveryCode(byte[] key, string code) => this with { Recovery = Close(key, NormalizeCode(code)) };

    /// <summary>Opens the envelope with a password or recovery code.</summary>
    /// <returns>Null if it is neither.</returns>
    public (byte[] Key, bool WithRecoveryCode)? Open(string secret)
    {
        if (Open(Password, Normalize(secret)) is { } key)
            return (key, false);
        var code = NormalizeCode(secret);
        return code.Length == CodeLength && Open(Recovery, code) is { } recovered ? (recovered, true) : null;
    }

    /// <summary>A random code such as "7KQ2M-X4T9B-…".</summary>
    public static string NewRecoveryCode() =>
        string.Join('-', RandomNumberGenerator.GetString(CodeLetters, CodeLength).Chunk(5).Select(c => new string(c)));

    public byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(this);

    public static KeyEnvelope FromBytes(byte[] bytes)
    {
        try
        {
            if (JsonSerializer.Deserialize<KeyEnvelope>(bytes) is { Password: not null, Recovery: not null } envelope)
            {
                return envelope.Version == CurrentVersion
                    ? envelope
                    : throw new InvalidDataException("The password information was made by a newer version of WageTracker.");
            }
        }
        catch (JsonException)
        {
        }
        throw new InvalidDataException("The password information is damaged.");
    }

    private static Seal Close(byte[] key, string secret)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var nonceLength = AesGcm.NonceByteSizes.MaxSize;
        var data = new byte[nonceLength + key.Length + TagBytes];
        var nonce = data.AsSpan(0, nonceLength);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(Derive(secret, salt, Iterations), TagBytes);
        aes.Encrypt(nonce, key, data.AsSpan(nonceLength, key.Length), data.AsSpan(nonceLength + key.Length));
        return new Seal(Iterations, salt, data);
    }

    private static byte[]? Open(Seal seal, string secret)
    {
        var nonceLength = AesGcm.NonceByteSizes.MaxSize;
        if (seal.Data.Length != nonceLength + KeyBytes + TagBytes || seal.Iterations < 1)
            throw new InvalidDataException("The password information is damaged.");
        var key = new byte[KeyBytes];
        using var aes = new AesGcm(Derive(secret, seal.Salt, seal.Iterations), TagBytes);
        try
        {
            aes.Decrypt(seal.Data.AsSpan(0, nonceLength), seal.Data.AsSpan(nonceLength, KeyBytes), seal.Data.AsSpan(nonceLength + KeyBytes), key);
            return key;
        }
        catch (AuthenticationTagMismatchException)
        {
            return null;
        }
    }

    private static byte[] Derive(string secret, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(secret), salt, iterations, HashAlgorithmName.SHA256, KeyBytes);

    /// <summary>The same password typed on another keyboard can arrive as different characters.</summary>
    private static string Normalize(string password) => password.Normalize(NormalizationForm.FormKC);

    /// <summary>Codes are read from paper, so dashes, spaces, case, and lookalike letters don't matter.</summary>
    private static string NormalizeCode(string code) => new(code.ToUpperInvariant()
        .Select(c => c switch { 'O' => '0', 'I' or 'L' => '1', _ => c })
        .Where(CodeLetters.Contains).ToArray());
}
