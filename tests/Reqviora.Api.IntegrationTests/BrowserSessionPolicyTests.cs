using Microsoft.AspNetCore.Http;
using Reqviora.Api.Features.Authentication;
using Xunit;

namespace Reqviora.Api.IntegrationTests;

public sealed class BrowserSessionPolicyTests
{
    [Theory]
    [InlineData("https", "https://app.example.test", "1", true)]
    [InlineData("http", "https://app.example.test", "1", false)]
    [InlineData("https", "https://evil.example.test", "1", false)]
    [InlineData("https", "https://app.example.test", "", false)]
    [InlineData("https", "null", "1", false)]
    [InlineData("https", "https://app.example.test/path", "1", false)]
    public void Browser_requests_require_secure_exact_origin_and_csrf_header(
        string scheme, string origin, string header, bool allowed)
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = scheme;
        context.Request.Headers.Origin = origin;
        context.Request.Headers["X-Reqviora-Browser"] = header;
        Assert.Equal(allowed, BrowserSessionPolicy.Allows(context.Request, ["https://app.example.test"]));
    }

    [Fact]
    public void Refresh_cookie_is_secure_host_only_and_not_script_readable()
    {
        var expiry = DateTimeOffset.UtcNow.AddDays(1);
        var cookie = BrowserSessionPolicy.Cookie(expiry);
        Assert.True(cookie.HttpOnly);
        Assert.True(cookie.Secure);
        Assert.Equal(SameSiteMode.Strict, cookie.SameSite);
        Assert.Equal("/", cookie.Path);
        Assert.Null(cookie.Domain);
        Assert.Equal(expiry, cookie.Expires);
    }
}
