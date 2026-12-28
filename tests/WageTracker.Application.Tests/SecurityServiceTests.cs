using WageTracker.Domain.Common;

namespace WageTracker.Application.Tests;

public class SecurityServiceTests
{
    [Theory]
    [InlineData("short", "short")]
    [InlineData("long enough", "long enuogh")]
    public async Task A_new_password_is_long_enough_and_typed_twice(string password, string repeated)
    {
        var app = new TestApp();

        await Assert.ThrowsAsync<DomainException>(() => app.SecurityService.AddPasswordAsync(password, repeated));
        Assert.False(app.SecurityService.IsProtected);
    }

    [Fact]
    public async Task Changing_or_removing_the_password_needs_the_current_one_or_the_recovery_code()
    {
        var app = new TestApp();
        await app.SecurityService.AddPasswordAsync("first password", "first password");

        await Assert.ThrowsAsync<DomainException>(() => app.SecurityService.ChangePasswordAsync("wrong", "second password", "second password"));
        await Assert.ThrowsAsync<DomainException>(() => app.SecurityService.RemovePasswordAsync("wrong"));
        await Assert.ThrowsAsync<DomainException>(() => app.SecurityService.ReplaceRecoveryCodeAsync("wrong"));
        await app.SecurityService.ChangePasswordAsync("CODE", "second password", "second password");
        Assert.Equal("second password", app.Protection.Password);
        await app.SecurityService.RemovePasswordAsync("second password");

        Assert.False(app.SecurityService.IsProtected);
        Assert.Equal(["Added", "Changed", null], app.ChangeLog.Changes.Select(c => c.After));
        Assert.DoesNotContain(app.ChangeLog.Changes, c => $"{c.Before}{c.After}".Contains("password"));
    }
}
