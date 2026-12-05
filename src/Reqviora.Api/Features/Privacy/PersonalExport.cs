using System.IO.Compression;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Api.Features.Privacy;

public sealed class PersonalExport(ReqvioraDbContext db, IDataProtectionProvider protection)
{
    private const int MaxRows = 2_000;
    private const int MaxBytes = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<byte[]> BuildAsync(PrivacyRequest request, CancellationToken ct)
    {
        var actor = request.UserId;
        using var package = new MemoryStream();
        using (var zip = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            await AddAsync(zip, "manifest", new { schemaVersion = "1.0", requestId = request.Id,
                userId = actor, requestedAt = DateTimeOffset.FromUnixTimeSeconds(request.CreatedUnix) }, ct);
            await AddAsync(zip, "profile", await db.Users.AsNoTracking().Where(x => x.Id == actor)
                .Select(x => new { x.Id, x.ReferenceId, x.Email, x.DisplayName, x.EmailVerified, x.CreatedAt })
                .SingleAsync(ct), ct);
            await AddRowsAsync(zip, "owned-projects", db.Projects.AsNoTracking().Where(x => x.OwnerId == actor)
                .OrderBy(x => x.Id).Select(x => new
                {
                    x.Id, x.ReferenceId, x.Name, x.Description, x.Industry, x.TargetAudience, x.ProjectType,
                    x.PrimaryPlatform, x.TechnologyPreferences, x.Constraints, x.Integrations, x.WorkspaceId, x.CreatedAt
                }), ct);
            await AddRowsAsync(zip, "memberships", db.ProjectMembers.AsNoTracking().Where(x => x.UserId == actor)
                .OrderBy(x => x.Id).Select(x => new { x.ProjectId, x.Role, x.JoinedAtUtc }), ct);
            await AddRowsAsync(zip, "owned-requirements", db.Requirements.AsNoTracking()
                .Where(x => db.Projects.Any(project => project.Id == x.ProjectId && project.OwnerId == actor))
                .OrderBy(x => x.Id).Select(x => new
                {
                    x.Id, x.ReferenceId, x.ProjectId, x.Title, x.Description, x.CreatedAt, x.LastModifiedAt
                }), ct);
            await AddRowsAsync(zip, "owned-documents", db.ProjectDocuments.AsNoTracking()
                .Where(x => db.Projects.Any(project => project.Id == x.ProjectId && project.OwnerId == actor))
                .OrderBy(x => x.Id).Select(x => new
                {
                    x.Id, x.ReferenceId, x.ProjectId, x.FileName, x.MediaType, x.SizeBytes, x.Sha256,
                    x.ParsingStatus, x.ParseErrorCode, x.ParsingWarningsJson, x.ParsedAt, x.CreatedAt
                }), ct);
            await AddRowsAsync(zip, "owned-document-segments", db.ProjectDocumentSegments.AsNoTracking()
                .Where(x => db.ProjectDocuments.Any(document => document.Id == x.ProjectDocumentId &&
                    db.Projects.Any(project => project.Id == document.ProjectId && project.OwnerId == actor)))
                .OrderBy(x => x.Id).Select(x => new
                {
                    x.Id, x.ProjectDocumentId, x.Sequence, x.Text, x.SourceId, x.Locator,
                    x.PageNumber, x.StartOffset, x.EndOffset
                }), ct);
            await AddRowsAsync(zip, "billing-orders", db.PaymentOrders.AsNoTracking().Where(x => x.RequestedBy == actor)
                .OrderBy(x => x.Id).Select(x => new { x.Id, x.ReferenceId, x.ProjectId, x.AmountMinor,
                    x.Currency, x.Status, x.CreatedAt }), ct);
            await AddRowsAsync(zip, "legacy-billing-orders", db.ProjectPaymentOrders.AsNoTracking().Where(x => x.PayerId == actor)
                .OrderBy(x => x.Id).Select(x => new { x.Id, x.ReferenceId, x.ProjectId, x.Amount, x.Currency,
                    Status = x.Status, x.CreatedAt }), ct);
            await AddRowsAsync(zip, "login-history", db.LoginAudits.AsNoTracking().Where(x => x.UserId == actor)
                .OrderBy(x => x.Id).Select(x => new { x.Succeeded, x.OtpRequired, x.OccurredAt }), ct);
            await AddRowsAsync(zip, "security-audit", db.AuditEvents.AsNoTracking().Where(x => x.UserId == actor)
                .OrderBy(x => x.Id).Select(x => new
                {
                    x.Id, x.Method, x.Path, x.StatusCode, x.IpAddress, x.OccurredAt
                }), ct);
            await AddRowsAsync(zip, "policy-decisions", db.AccountActionTokens.AsNoTracking().Where(x => x.UserId == actor &&
                x.ConsumedAt != null && (x.Purpose == AccountActionPurpose.PolicyAcceptance ||
                    x.Purpose == AccountActionPurpose.ConsentWithdrawal))
                .OrderBy(x => x.Id).Select(x => new { x.TargetValue,
                    Accepted = x.Purpose == AccountActionPurpose.PolicyAcceptance, x.CreatedAt }), ct);
            await AddRowsAsync(zip, "ai-usage", db.AiUsageAttempts.AsNoTracking().Where(x => x.UserId == actor)
                .OrderBy(x => x.Id).Select(x => new { x.Id, x.ProjectId, x.RequestId, x.Provider, x.Operation,
                    x.Outcome, x.StartedUnix, x.FinishedUnix, x.InputTokens, x.OutputTokens, x.TotalTokens }), ct);
            var previousPrivacyRequests = await db.PrivacyRequests.AsNoTracking()
                .Where(x => x.UserId == actor && x.Id != request.Id).OrderBy(x => x.Id)
                .Select(x => new
                {
                    x.Id, x.Kind, x.State, x.CreatedUnix, x.ChangedUnix, x.ExpiresUnix, x.Revision
                }).Take(MaxRows + 1).ToArrayAsync(ct);
            if (previousPrivacyRequests.Length >= MaxRows) throw new PrivacyExportSizeException();
            await AddAsync(zip, "privacy-requests", previousPrivacyRequests.Append(new
            {
                request.Id, request.Kind, request.State, request.CreatedUnix, request.ChangedUnix,
                request.ExpiresUnix, request.Revision
            }).ToArray(), ct);
        }
        if (package.Length > MaxBytes) throw new PrivacyExportSizeException();
        return Protector(request).Protect(package.ToArray());
    }

    public byte[] Open(PrivacyRequest request) => Protector(request).Unprotect(request.Package!);

    private IDataProtector Protector(PrivacyRequest request) =>
        protection.CreateProtector("Reqviora.Privacy.Export.v1", request.UserId.ToString("N"), request.Id.ToString("N"));

    private static async Task AddRowsAsync<T>(ZipArchive zip, string name, IQueryable<T> query, CancellationToken ct)
    {
        var rows = await query.Take(MaxRows + 1).ToArrayAsync(ct);
        if (rows.Length > MaxRows) throw new PrivacyExportSizeException();
        await AddAsync(zip, name, rows, ct);
    }

    private static async Task AddAsync<T>(ZipArchive zip, string name, T contents, CancellationToken ct)
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(contents, Json);
        if (data.Length > MaxBytes) throw new PrivacyExportSizeException();
        await using var stream = zip.CreateEntry(name + ".json").Open();
        await stream.WriteAsync(data, ct);
    }
}

public sealed class PrivacyExportSizeException : Exception;
