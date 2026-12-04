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
                .OrderBy(x => x.Id).Select(x => new { x.Id, x.ReferenceId, x.Name, x.CreatedAt }), ct);
            await AddRowsAsync(zip, "memberships", db.ProjectMembers.AsNoTracking().Where(x => x.UserId == actor)
                .OrderBy(x => x.Id).Select(x => new { x.ProjectId, x.Role, x.JoinedAtUtc }), ct);
            await AddRowsAsync(zip, "billing-orders", db.PaymentOrders.AsNoTracking().Where(x => x.RequestedBy == actor)
                .OrderBy(x => x.Id).Select(x => new { x.Id, x.ReferenceId, x.ProjectId, x.AmountMinor,
                    x.Currency, x.Status, x.CreatedAt }), ct);
            await AddRowsAsync(zip, "legacy-billing-orders", db.ProjectPaymentOrders.AsNoTracking().Where(x => x.PayerId == actor)
                .OrderBy(x => x.Id).Select(x => new { x.Id, x.ReferenceId, x.ProjectId, x.Amount, x.Currency,
                    Status = x.Status, x.CreatedAt }), ct);
            await AddRowsAsync(zip, "login-history", db.LoginAudits.AsNoTracking().Where(x => x.UserId == actor)
                .OrderBy(x => x.Id).Select(x => new { x.Succeeded, x.OtpRequired, x.OccurredAt }), ct);
            await AddRowsAsync(zip, "policy-decisions", db.AccountActionTokens.AsNoTracking().Where(x => x.UserId == actor &&
                x.ConsumedAt != null && (x.Purpose == AccountActionPurpose.PolicyAcceptance ||
                    x.Purpose == AccountActionPurpose.ConsentWithdrawal))
                .OrderBy(x => x.Id).Select(x => new { x.TargetValue,
                    Accepted = x.Purpose == AccountActionPurpose.PolicyAcceptance, x.CreatedAt }), ct);
            await AddRowsAsync(zip, "ai-usage", db.AiUsageAttempts.AsNoTracking().Where(x => x.UserId == actor)
                .OrderBy(x => x.Id).Select(x => new { x.Id, x.ProjectId, x.RequestId, x.Provider, x.Operation,
                    x.Outcome, x.StartedUnix, x.FinishedUnix, x.InputTokens, x.OutputTokens, x.TotalTokens }), ct);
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
