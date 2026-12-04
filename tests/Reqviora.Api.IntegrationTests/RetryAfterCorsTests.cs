using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace Reqviora.Api.IntegrationTests;

public sealed partial class AccountSecurityEndpointsTests
{
    [Fact]
    public async Task Rate_limited_browser_response_exposes_retry_after_only_to_allowed_origin()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.CreateClient();
        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var response = await ForgotPassword("https://app.example.test");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var limited = await ForgotPassword("https://app.example.test");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        Assert.Contains("Retry-After", limited.Headers.GetValues("Access-Control-Expose-Headers"));

        using var denied = await ForgotPassword("https://other.example.test");
        Assert.False(denied.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(denied.Headers.Contains("Access-Control-Expose-Headers"));

        async Task<HttpResponseMessage> ForgotPassword(string origin)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/account-security/password/forgot")
            {
                Content = JsonContent.Create(new { email = "missing@example.test" })
            };
            request.Headers.Add("Origin", origin);
            return await client.SendAsync(request);
        }
    }
}
