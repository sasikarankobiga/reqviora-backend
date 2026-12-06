using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace Reqviora.Api.IntegrationTests;

public sealed partial class AccountSecurityEndpointsTests
{
    [Fact]
    public async Task Expired_reset_does_not_change_the_account_or_revoke_its_session()
    {
        using var factory = new AccountApiFactory();
        using var session = factory.AuthenticatedClient();
        using var requested = await session.PostAsJsonAsync("/api/account-security/password/forgot",
            new { email = factory.User.Email });
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        factory.ExpireAccountTokens();
        var before = factory.ReadSecurityState();

        using var reset = await session.PostAsJsonAsync("/api/account-security/password/reset",
            new { token = factory.Email.LastToken(), newPassword = "Rejected-Password-Fixture123!" });

        Assert.Equal(HttpStatusCode.BadRequest, reset.StatusCode);
        var after = factory.ReadSecurityState();
        Assert.True(before.User.PasswordHash == after.User.PasswordHash);
        Assert.Equal(before.User.SessionVersion, after.User.SessionVersion);
        Assert.Null(after.RefreshToken.RevokedAt);
        using var profile = await session.GetAsync("/api/users/me");
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
    }
}
