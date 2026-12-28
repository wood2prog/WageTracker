using WageTracker.Domain.Common;

namespace WageTracker.Domain.Company;

/// <summary>The company's name and logo, shown at the top of its reports. Both are optional.</summary>
public sealed class CompanyProfile
{
    public const int MaxNameLength = 100;
    public const int MaxLogoBytes = 2 * 1024 * 1024;

    /// <param name="name">Blank means no name.</param>
    /// <param name="logo">A PNG or JPEG image of at most 2 MB, or null for no logo.</param>
    public CompanyProfile(string? name, byte[]? logo)
    {
        Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        if (Name?.Length > MaxNameLength)
            throw new DomainException($"The company name can be at most {MaxNameLength} characters.");

        if (logo is null)
            return;
        if (logo.Length > MaxLogoBytes)
            throw new DomainException("The logo image can be at most 2 MB.");
        if (!IsPng(logo) && !IsJpeg(logo))
            throw new DomainException("The logo must be a PNG or JPEG image.");
        Logo = logo.ToArray();
    }

    public static CompanyProfile Empty { get; } = new(null, null);

    public string? Name { get; }

    public byte[]? Logo { get; }

    private static bool IsPng(byte[] image) =>
        image.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

    private static bool IsJpeg(byte[] image) =>
        image.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]);
}
