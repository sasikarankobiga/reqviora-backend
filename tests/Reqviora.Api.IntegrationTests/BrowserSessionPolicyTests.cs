using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;
using Xunit;

namespace Reqviora.Api.IntegrationTests;

public sealed partial class AccountSecurityEndpointsTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Browser_restore_rejects_expired_sessions_and_requires_fresh_admin_mfa(bool administrator)
    {
        using var factory = new AccountApiFactory(admin: administrator);
        factory.VerifySeedUser();
        if (administrator) factory.EnableSeedMfa();
        using var session = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = false,
            BaseAddress = new Uri("https://localhost")
        });
        using var scope = factory.Services.CreateScope();
        var token = scope.ServiceProvider.GetRequiredService<ITokenService>().CreateRefreshToken();
        var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = factory.User.Id,
            TokenHash = token.TokenHash,
            ExpiresAt = administrator ? token.ExpiresAt : DateTimeOffset.UtcNow.AddMinutes(-1)
        });
        await db.SaveChangesAsync();
        var csrf = new string('a', 64);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/browser/refresh");
        request.Headers.Add("Cookie", $"__Host-reqviora.refresh={token.Token}; __Host-reqviora.csrf={csrf}");
        request.Headers.Add("X-CSRF-Token", csrf);

        using var response = await session.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain("accessToken", await response.Content.ReadAsStringAsync(),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"),
            header => header.StartsWith("__Host-reqviora.refresh=;", StringComparison.Ordinal));
    }
}
