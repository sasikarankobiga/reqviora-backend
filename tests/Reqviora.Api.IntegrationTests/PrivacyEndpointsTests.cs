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
    public async Task Privacy_export_covers_owned_requirements_documents_privacy_and_security_history()
    {
        using var factory = new AccountApiFactory();
        factory.VerifySeedUser();
        var (other, _) = factory.AddRegularUserWithRefresh();
        var ownedProject = new Project
        {
            OwnerId = factory.User.Id,
            Name = "Owned export project",
            Description = "Owned project description",
            Industry = "Health",
            TargetAudience = "Clinicians",
            ProjectType = "Portal",
            PrimaryPlatform = "web",
            TechnologyPreferences = "ASP.NET",
            Constraints = "Private data",
            Integrations = "Email"
        };
        var foreignProject = new Project
        {
            OwnerId = other.Id,
            Name = "Foreign private project",
            PrimaryPlatform = "web"
        };
        var ownedDocument = new ProjectDocument
        {
            ProjectId = ownedProject.Id,
            FileName = "owned-requirements.pdf",
            StoragePath = $"projects/{ownedProject.Id:N}/owned.pdf",
            MediaType = "application/pdf",
            SizeBytes = 123,
            ParsingStatus = "parsed"
        };
        var foreignDocument = new ProjectDocument
        {
            ProjectId = foreignProject.Id,
            FileName = "foreign-private.pdf",
            StoragePath = $"projects/{foreignProject.Id:N}/foreign.pdf",
            MediaType = "application/pdf",
            SizeBytes = 456,
            ParsingStatus = "parsed"
        };
        var previousDeletion = new PrivacyRequest
        {
            UserId = factory.User.Id,
            Kind = PrivacyRequestKind.Deletion,
            State = PrivacyRequestState.Cancelled,
            CreatedUnix = 100,
            ChangedUnix = 200
        };
        previousDeletion.Slot = previousDeletion.Id;
        var foreignDeletion = new PrivacyRequest
        {
            UserId = other.Id,
            Kind = PrivacyRequestKind.Deletion,
            State = PrivacyRequestState.Cancelled,
            CreatedUnix = 100,
            ChangedUnix = 200
        };
        foreignDeletion.Slot = foreignDeletion.Id;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
            db.AddRange(ownedProject, foreignProject,
                new Requirement { ProjectId = ownedProject.Id, Title = "Owned requirement", Description = "Export this" },
                new Requirement { ProjectId = foreignProject.Id, Title = "Foreign requirement", Description = "Never export" },
                ownedDocument, foreignDocument,
                new ProjectDocumentSegment
                {
                    ProjectDocumentId = ownedDocument.Id, Sequence = 0, Text = "Owned extracted text",
                    SourceId = "owned-source", Locator = "page:1", PageNumber = 1, StartOffset = 0, EndOffset = 20
                },
                new ProjectDocumentSegment
                {
                    ProjectDocumentId = foreignDocument.Id, Sequence = 0, Text = "Foreign extracted text",
                    SourceId = "foreign-source", Locator = "page:1", PageNumber = 1, StartOffset = 0, EndOffset = 22
                },
                previousDeletion, foreignDeletion,
                new AuditEvent
                {
                    UserId = factory.User.Id, Method = "PATCH", Path = "/api/users/me/profile",
                    StatusCode = 200, IpAddress = "127.0.0.1", OccurredAt = DateTimeOffset.UtcNow
                },
                new AuditEvent
                {
                    UserId = other.Id, Method = "GET", Path = "/api/foreign/private",
                    StatusCode = 200, IpAddress = "127.0.0.1", OccurredAt = DateTimeOffset.UtcNow
                });
            await db.SaveChangesAsync();
        }

        using var owner = factory.AuthenticatedClient();
        using var created = await owner.PostAsJsonAsync("/api/privacy/exports",
            new { currentPassword = "Initial-Password-123!" });
        created.EnsureSuccessStatusCode();
        var receipt = (await created.Content.ReadFromJsonAsync<PrivacyReceipt>())!;
        using var response = await owner.GetAsync($"/api/privacy/exports/{receipt.Id}/download");
        response.EnsureSuccessStatusCode();
        using var zip = new ZipArchive(await response.Content.ReadAsStreamAsync());
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            entries[entry.Name] = await reader.ReadToEndAsync();
        }

        Assert.Contains("Owned project description", entries["owned-projects.json"], StringComparison.Ordinal);
        Assert.Contains("Owned requirement", entries["owned-requirements.json"], StringComparison.Ordinal);
        Assert.DoesNotContain("Foreign requirement", entries["owned-requirements.json"], StringComparison.Ordinal);
        Assert.Contains("owned-requirements.pdf", entries["owned-documents.json"], StringComparison.Ordinal);
        Assert.DoesNotContain("foreign-private.pdf", entries["owned-documents.json"], StringComparison.Ordinal);
        Assert.Contains("Owned extracted text", entries["owned-document-segments.json"], StringComparison.Ordinal);
        Assert.DoesNotContain("Foreign extracted text", entries["owned-document-segments.json"], StringComparison.Ordinal);
        Assert.Contains(previousDeletion.Id.ToString(), entries["privacy-requests.json"], StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(foreignDeletion.Id.ToString(), entries["privacy-requests.json"], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/api/users/me/profile", entries["security-audit.json"], StringComparison.Ordinal);
        Assert.DoesNotContain("/api/foreign/private", entries["security-audit.json"], StringComparison.Ordinal);
    }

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
        Assert.Equal("approved_waiting", held.Status);
        Assert.NotNull(held.ExecuteAfterAt);
        Assert.InRange(held.ExecuteAfterAt.Value,
            DateTimeOffset.UtcNow.AddDays(29), DateTimeOffset.UtcNow.AddDays(31));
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
