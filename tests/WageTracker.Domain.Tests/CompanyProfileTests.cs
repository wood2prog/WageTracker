using WageTracker.Domain.Common;
using WageTracker.Domain.Company;

namespace WageTracker.Domain.Tests;

public class CompanyProfileTests
{
    /// <summary>A valid 1×1 PNG.</summary>
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    [Fact]
    public void The_name_is_trimmed_and_blank_means_none()
    {
        Assert.Equal("Acme Tools", new CompanyProfile("  Acme Tools  ", null).Name);
        Assert.Null(new CompanyProfile("   ", null).Name);
    }

    [Fact]
    public void The_name_has_a_maximum_length() =>
        Assert.Throws<DomainException>(() => new CompanyProfile(new string('x', 101), null));

    [Fact]
    public void The_logo_can_be_a_png_or_a_jpeg()
    {
        Assert.Equal(Png, new CompanyProfile(null, Png).Logo);
        Assert.NotNull(new CompanyProfile(null, [0xFF, 0xD8, 0xFF, 0xE0, 0x00]).Logo);
        Assert.Throws<DomainException>(() => new CompanyProfile(null, "GIF89a"u8.ToArray()));
    }

    [Fact]
    public void The_logo_can_be_at_most_2_MB()
    {
        var huge = new byte[CompanyProfile.MaxLogoBytes + 1];
        Png.CopyTo(huge, 0);

        Assert.Throws<DomainException>(() => new CompanyProfile(null, huge));
    }

    [Fact]
    public void The_logo_is_copied_so_later_changes_to_the_array_do_not_leak_in()
    {
        var image = Png.ToArray();
        var profile = new CompanyProfile(null, image);

        image[^1] = 0;

        Assert.Equal(Png, profile.Logo);
    }
}
