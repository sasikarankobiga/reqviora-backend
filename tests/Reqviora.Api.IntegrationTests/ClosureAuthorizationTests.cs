using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Infrastructure.Services;
using Xunit;

namespace Reqviora.Api.IntegrationTests;

public sealed partial class AccountSecurityEndpointsTests
{
    [Fact]
    public async Task Closure_routes_require_an_authenticated_administrator()
    {
        using var factory = new AccountApiFactory(admin: true);
        factory.EnableSeedMfa();
        var (regular, _) = factory.AddRegularUserWithRefresh();
        using var derived = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IPrivateObjectInventory>();
            services.AddSingleton<IPrivateObjectInventory, EmptyInventory>();
        }));
        using var anonymous = derived.CreateClient();
        using var owner = factory.AuthenticatedClient(regular);
        using var admin = derived.CreateClient();
        using (var scope = derived.Services.CreateScope())
        {
            var tokens = scope.ServiceProvider.GetRequiredService<ITokenService>();
            admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                tokens.CreateAccessToken(factory.ReadUser()).Token);
        }
        const string billing = "/api/admin/billing/reconciliation";
        const string storage = "/api/admin/storage/orphans/inspect";
        var body = new { day = "2026-10-01" };
        using var noLogin = await anonymous.GetAsync(billing);
        using var noPrivilege = await owner.PostAsJsonAsync(storage, body);
        using var billingList = await admin.GetAsync(billing);
        using var inspection = await admin.PostAsJsonAsync(storage, body);
        Assert.Equal(HttpStatusCode.Unauthorized, noLogin.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, noPrivilege.StatusCode);
        Assert.Equal(HttpStatusCode.OK, billingList.StatusCode);
        var report = (await inspection.Content.ReadFromJsonAsync<StorageInspectionReport>())!;
        Assert.False(report.DeletionEnabled);
        Assert.False(report.QuarantineRecorded);
    }

    private sealed class EmptyInventory : IPrivateObjectInventory
    {
        public Task<PrivateInventoryPage> ListAsync(DateOnly day, CancellationToken ct) =>
            Task.FromResult(new PrivateInventoryPage(new string('F', 64), [], 0, false));
    }
}
