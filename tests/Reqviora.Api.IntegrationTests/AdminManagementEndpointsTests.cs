
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Reqviora.Api.IntegrationTests;

public sealed class AdminManagementEndpointsTests
{
    [Theory]
    [InlineData("/api/admin/users/search")]
    [InlineData("/api/admin/roles/list")]
    [InlineData("/api/admin/projects/search")]
    [InlineData("/api/admin/audit/search")]
    [InlineData("/api/admin/security/login-summary")]
    [InlineData("/api/admin/system/report")]
    [InlineData("/api/admin/system/health")]
    public async Task Anonymous_access_is_rejected(
        string endpoint)
    {
        using var factory = new AdminTestFactory();
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            endpoint,
            new { code = "123456" });

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            response.StatusCode);
    }

    [Theory]
    [InlineData("/api/admin/users/search")]
    [InlineData("/api/admin/roles/list")]
    [InlineData("/api/admin/projects/search")]
    [InlineData("/api/admin/audit/search")]
    [InlineData("/api/admin/security/login-summary")]
    [InlineData("/api/admin/system/report")]
    [InlineData("/api/admin/system/health")]
    public async Task Invalid_JWT_is_rejected(
        string endpoint)
    {
        using var factory = new AdminTestFactory();
        using var client = factory.CreateClient();

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers
                .AuthenticationHeaderValue(
                    "Bearer",
                    "invalid-jwt-token");

        using var response = await client.PostAsJsonAsync(
            endpoint,
            new { code = "123456" });

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            response.StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/admin/users")]
    [InlineData("GET", "/api/admin/settings")]
    [InlineData("GET", "/api/admin/incidents")]
    [InlineData("GET", "/api/admin/incidents/summary")]
    [InlineData("GET", "/api/admin/profile")]
    [InlineData("GET", "/api/admin/profile/security")]
    [InlineData("GET", "/api/admin/profile/sessions")]
    [InlineData("GET", "/api/admin/profile/login-history")]
    [InlineData("GET", "/api/admin/ai-jobs")]
    [InlineData("GET", "/api/admin/ai-jobs/summary")]
    [InlineData("GET", "/api/admin/ai-jobs/health")]
    [InlineData("GET", "/api/admin/ai-jobs/capabilities")]
    [InlineData("GET", "/api/admin/validation/summary")]
    [InlineData("GET", "/api/admin/validation/trends")]
    [InlineData("GET", "/api/admin/exports/jobs")]
    [InlineData("GET", "/api/admin/exports/summary")]
    [InlineData("GET", "/api/admin/mcp/grants")]
    [InlineData("POST", "/api/admin/overview")]
    [InlineData("POST", "/api/admin/billing/summary")]
    [InlineData("POST", "/api/admin/billing/transactions")]
    [InlineData("POST", "/api/admin/billing/refunds")]
    [InlineData("POST", "/api/admin/profile/sessions/revoke-others")]
    [InlineData("POST", "/api/admin/incidents")]
    [InlineData("PUT", "/api/admin/profile")]
    [InlineData("POST", "/api/security/admin-mfa/recovery/request")]
    public async Task Standalone_admin_client_routes_require_authentication(string method, string endpoint)
    {
        using var factory = new AdminTestFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), endpoint);
        if (method != "GET")
            request.Content = JsonContent.Create(new { });
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private sealed class AdminTestFactory
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(
            IWebHostBuilder builder)
        {
            builder.UseSetting(
                "ConnectionStrings:ReqvioraDatabase",
                "Host=localhost;Database=unused");

            builder.UseSetting(
                "Jwt:Key",
                "admin-management-test-key-at-least-32-characters");

            builder.UseSetting(
                "Security:AuditEnabled",
                "false");
        }
    }
}
