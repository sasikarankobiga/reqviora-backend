using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqviora.Api.Features.Privacy;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Services;
using Xunit;

namespace Reqviora.Api.IntegrationTests;

public sealed partial class AccountSecurityEndpointsTests
{
    [Fact]
    public async Task Privacy_export_is_encrypted_owned_audited_and_expired()
    {
        using var factory = new AccountApiFactory();
        factory.VerifySeedUser();
        var (other, _) = factory.AddRegularUserWithRefresh();
        using var anonymous = factory.CreateClient();
        using var owner = factory.AuthenticatedClient();
        using var outsider = factory.AuthenticatedClient(other);
        var body = new { currentPassword = "Initial-Password-123!" };
        using var unauthenticated = await anonymous.PostAsJsonAsync("/api/privacy/exports", body);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        using var badPassword = await owner.PostAsJsonAsync("/api/privacy/exports", new { currentPassword = "bad" });
        Assert.Equal(HttpStatusCode.Forbidden, badPassword.StatusCode);
        using var created = await owner.PostAsJsonAsync("/api/privacy/exports", body);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var receipt = (await created.Content.ReadFromJsonAsync<PrivacyReceipt>())!;
        using var replay = await owner.PostAsJsonAsync("/api/privacy/exports", body);
        Assert.Equal(receipt.Id, (await replay.Content.ReadFromJsonAsync<PrivacyReceipt>())!.Id);
        const string requests = "/api/privacy/requests";
        Assert.Equal(receipt.Id, Assert.Single((await owner.GetFromJsonAsync<PrivacyReceipt[]>(requests))!).Id);
        Assert.Empty((await outsider.GetFromJsonAsync<PrivacyReceipt[]>(requests))!);
        var download = $"/api/privacy/exports/{receipt.Id}/download";
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(download)).StatusCode);
        using var response = await owner.GetAsync(download);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/zip", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        using var zip = new ZipArchive(await response.Content.ReadAsStreamAsync());
        var members = new List<string>();
        foreach (var entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            members.Add(await reader.ReadToEndAsync());
        }
        Assert.Contains(members, value => value.Contains(factory.User.Email, StringComparison.Ordinal));
        Assert.DoesNotContain(members, value => value.Contains(other.Email, StringComparison.Ordinal) ||
            value.Contains(factory.User.PasswordHash, StringComparison.Ordinal) ||
            value.Contains(factory.RefreshToken.TokenHash, StringComparison.Ordinal));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
        var row = await db.PrivacyRequests.AsNoTracking().SingleAsync();
        Assert.NotNull(row.Package);
        Assert.False(row.Package.AsSpan().StartsWith("PK"u8));
        Assert.Equal(1, await PrivacyRetention.ExpirePackagesAsync(db, row.ExpiresUnix!.Value, default));
        Assert.Equal(HttpStatusCode.Gone, (await owner.GetAsync(download)).StatusCode);
        var expired = await db.PrivacyRequests.AsNoTracking().SingleAsync();
        Assert.Null(expired.Package);
        Assert.Equal(PrivacyRequestState.Expired, expired.State);
        Assert.Equal(2, await db.Users.CountAsync());
        Assert.Contains(await db.AuditEvents.ToListAsync(), x => x.Path.StartsWith("/internal/privacy/download/"));
    }

    [Fact]
    public async Task Privacy_deletion_requires_confirmation_and_approval_holds_the_account()
    {
        using var factory = new AccountApiFactory(admin: true);
        var (user, _) = factory.AddRegularUserWithRefresh();
        factory.EnableSeedMfa();
        using var authenticated = factory.AuthenticatedClient(user);
        using var admin = factory.AuthenticatedClient();
        const string path = "/api/privacy/deletions";
        using var unconfirmed = await authenticated.PostAsJsonAsync(path,
            new { currentPassword = "Regular-Password-123!", confirmation = "yes" });
        Assert.Equal(HttpStatusCode.BadRequest, unconfirmed.StatusCode);
        using var wrongPassword = await authenticated.PostAsJsonAsync(path,
            new { currentPassword = "wrong", confirmation = "DELETE MY ACCOUNT" });
        Assert.Equal(HttpStatusCode.Forbidden, wrongPassword.StatusCode);
        using var created = await authenticated.PostAsJsonAsync(path,
            new { currentPassword = "Regular-Password-123!", confirmation = "DELETE MY ACCOUNT" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var requested = (await created.Content.ReadFromJsonAsync<PrivacyReceipt>())!;
        Assert.Equal("pending_review", requested.Status);
        Assert.False(requested.ExecutionEnabled);
        var approval = $"/api/admin/privacy/deletions/{requested.Id}/approve";
        var transition = new { expectedRevision = requested.Revision };
        Assert.Equal(HttpStatusCode.Forbidden, (await authenticated.PostAsJsonAsync(approval, transition)).StatusCode);
        using var approved = await admin.PostAsJsonAsync(approval, transition);
        approved.EnsureSuccessStatusCode();
        var held = (await approved.Content.ReadFromJsonAsync<PrivacyReceipt>())!;
        Assert.Equal("approved_hold", held.Status);
        Assert.False(held.ExecutionEnabled);
        using var ownRequest = await admin.PostAsJsonAsync(path,
            new { currentPassword = "Initial-Password-123!", confirmation = "DELETE MY ACCOUNT" });
        ownRequest.EnsureSuccessStatusCode();
        var ownReceipt = (await ownRequest.Content.ReadFromJsonAsync<PrivacyReceipt>())!;
        using var selfApproval = await admin.PostAsJsonAsync($"/api/admin/privacy/deletions/{ownReceipt.Id}/approve",
            new { expectedRevision = ownReceipt.Revision });
        Assert.Equal(HttpStatusCode.Forbidden, selfApproval.StatusCode);
        var cancel = $"{path}/{held.Id}/cancel";
        Assert.Equal(HttpStatusCode.Conflict, (await authenticated.PostAsJsonAsync(cancel, transition)).StatusCode);
        using var cancelled = await authenticated.PostAsJsonAsync(cancel, new { expectedRevision = held.Revision });
        cancelled.EnsureSuccessStatusCode();
        Assert.Equal("cancelled", (await cancelled.Content.ReadFromJsonAsync<PrivacyReceipt>())!.Status);
        var security = factory.ReadUserAndToken(user.Id);
        Assert.False(security.User.IsDisabled);
        Assert.Null(security.RefreshToken.RevokedAt);
    }
}
