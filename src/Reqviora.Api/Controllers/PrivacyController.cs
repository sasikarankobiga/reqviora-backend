using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Reqviora.Api.Features.Privacy;
using Reqviora.Api.Features.ProjectWorkflow;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Api.Controllers;

[ApiController, Authorize, Route("api/privacy")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PrivacyController(ReqvioraDbContext db, IPasswordHasher<User> passwords,
    PersonalExport exports, TimeProvider clock, IConfiguration configuration) : ControllerBase
{
    public sealed record ExportBody([Required, StringLength(1024)] string CurrentPassword);
    public sealed record DeleteBody([Required, StringLength(1024)] string CurrentPassword,
        [Required, StringLength(40)] string Confirmation);
    public sealed record TransitionBody(Guid ExpectedRevision);

    [HttpGet("requests")]
    public async Task<ActionResult<PrivacyReceipt[]>> List([FromQuery, Range(0, 1_000_000)] int offset = 0,
        [FromQuery, Range(1, 100)] int limit = 50, CancellationToken ct = default)
    {
        var requests = await Owned().OrderByDescending(x => x.CreatedUnix).ThenByDescending(x => x.Id)
            .Skip(offset).Take(limit).Select(x => new PrivacyReceipt.Row(x.Id, x.UserId, x.Kind, x.State,
                x.CreatedUnix, x.ChangedUnix, x.ExpiresUnix, x.ExecuteAfterUnix, x.ExecutionAttempts,
                x.LastFailureCode, x.Revision)).ToArrayAsync(ct);
        return Ok(requests.Select(x => PrivacyReceipt.From(x, Now, DeletionExecutionEnabled)).ToArray());
    }

    [HttpGet("requests/{id:guid}")]
    public async Task<ActionResult<PrivacyReceipt>> Get(Guid id, CancellationToken ct)
    {
        var row = await Owned().Where(x => x.Id == id)
            .Select(x => new PrivacyReceipt.Row(x.Id, x.UserId, x.Kind, x.State,
                x.CreatedUnix, x.ChangedUnix, x.ExpiresUnix, x.ExecuteAfterUnix, x.ExecutionAttempts,
                x.LastFailureCode, x.Revision)).SingleOrDefaultAsync(ct);
        return row is null ? NotFound() : Ok(PrivacyReceipt.From(row, Now, DeletionExecutionEnabled));
    }

    [HttpPost("exports"), EnableRateLimiting("authentication")]
    public async Task<ActionResult<PrivacyReceipt>> Export(ExportBody body, CancellationToken ct)
    {
        var actor = Actor;
        if (!await ValidPasswordAsync(actor, body.CurrentPassword, ct)) return ReauthenticationRequired();
        var now = Now;
        await PrivacyRetention.ExpirePackagesAsync(db, now, ct, actor);
        var current = await FindActiveAsync(actor, PrivacyRequestKind.Export, ct);
        if (current is not null) return Ok(PrivacyReceipt.From(current, now, DeletionExecutionEnabled));
        var hours = Math.Clamp(configuration.GetValue("Privacy:ExportLifetimeHours", 24), 1, 168);
        var request = new PrivacyRequest { UserId = actor, Kind = PrivacyRequestKind.Export,
            State = PrivacyRequestState.Ready, CreatedUnix = now, ChangedUnix = now,
            ExpiresUnix = checked(now + hours * 3600L) };
        try { request.Package = await exports.BuildAsync(request, ct); }
        catch (PrivacyExportSizeException)
        {
            return Problem(statusCode: 422, title: "This account exceeds the self-service export size. Contact support.");
        }
        return await SaveNewAsync(request, ct);
    }

    [HttpGet("exports/{id:guid}/download")]
    public async Task<IActionResult> Download(Guid id, CancellationToken ct)
    {
        var request = await Owned().SingleOrDefaultAsync(x => x.Id == id && x.Kind == PrivacyRequestKind.Export, ct);
        if (request is null) return NotFound();
        if (request.Package is null || request.ExpiresUnix <= Now)
            return Problem(statusCode: 410, title: "This export has expired.");
        var content = exports.Open(request);
        db.AuditEvents.Add(PrivacyReceipt.Audit(Actor, id, "download", 200, Now));
        await db.SaveChangesAsync(ct);
        return File(content, "application/zip", "reqviora-personal-data.zip");
    }

    [HttpPost("deletions"), EnableRateLimiting("authentication")]
    public async Task<ActionResult<PrivacyReceipt>> RequestDeletion(DeleteBody body, CancellationToken ct)
    {
        if (body.Confirmation != "DELETE MY ACCOUNT")
            return Problem(statusCode: 400, title: "Explicit account deletion confirmation is required.");
        var actor = Actor;
        if (!await ValidPasswordAsync(actor, body.CurrentPassword, ct)) return ReauthenticationRequired();
        var current = await FindActiveAsync(actor, PrivacyRequestKind.Deletion, ct);
        if (current is not null) return Ok(PrivacyReceipt.From(current, Now, DeletionExecutionEnabled));
        var now = Now;
        return await SaveNewAsync(new PrivacyRequest { UserId = actor, Kind = PrivacyRequestKind.Deletion,
            State = PrivacyRequestState.PendingReview, CreatedUnix = now, ChangedUnix = now }, ct);
    }

    [HttpPost("deletions/{id:guid}/cancel")]
    public async Task<ActionResult<PrivacyReceipt>> CancelDeletion(Guid id, TransitionBody body, CancellationToken ct)
    {
        var actor = Actor;
        var request = await db.PrivacyRequests.SingleOrDefaultAsync(x => x.Id == id && x.UserId == actor &&
            x.Kind == PrivacyRequestKind.Deletion, ct);
        if (request is null) return NotFound();
        if (request.Revision != body.ExpectedRevision ||
            request.State is not (PrivacyRequestState.PendingReview or PrivacyRequestState.ApprovedHold or PrivacyRequestState.Scheduled))
            return Conflict(new { code = "privacy_request_changed" });
        request.State = PrivacyRequestState.Cancelled;
        request.Slot = request.Id;
        request.ChangedUnix = Now;
        request.Revision = Guid.NewGuid();
        db.AuditEvents.Add(PrivacyReceipt.Audit(actor, id, "cancelled", 200, request.ChangedUnix));
        await db.SaveChangesAsync(ct);
        return Ok(PrivacyReceipt.From(request, Now, DeletionExecutionEnabled));
    }

    private Guid Actor => ProjectApiAccess.RequireUserId(User);
    private long Now => clock.GetUtcNow().ToUnixTimeSeconds();
    private IQueryable<PrivacyRequest> Owned()
    {
        var actor = Actor;
        return db.PrivacyRequests.AsNoTracking().Where(x => x.UserId == actor);
    }

    private Task<PrivacyReceipt.Row?> FindActiveAsync(Guid actor, PrivacyRequestKind kind, CancellationToken ct) =>
        db.PrivacyRequests.AsNoTracking().Where(x => x.UserId == actor && x.Kind == kind && x.Slot == Guid.Empty)
            .Select(x => new PrivacyReceipt.Row(x.Id, x.UserId, x.Kind, x.State,
                x.CreatedUnix, x.ChangedUnix, x.ExpiresUnix, x.ExecuteAfterUnix, x.ExecutionAttempts,
                x.LastFailureCode, x.Revision)).SingleOrDefaultAsync(ct);

    private async Task<ActionResult<PrivacyReceipt>> SaveNewAsync(PrivacyRequest request, CancellationToken ct)
    {
        var audit = PrivacyReceipt.Audit(request.UserId, request.Id,
            request.Kind == PrivacyRequestKind.Export ? "export-created" : "deletion-requested", 201, request.CreatedUnix);
        db.AddRange(request, audit);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            db.Entry(request).State = EntityState.Detached;
            db.Entry(audit).State = EntityState.Detached;
            var existing = await FindActiveAsync(request.UserId, request.Kind, ct);
            if (existing is null) throw;
            return Ok(PrivacyReceipt.From(existing, Now, DeletionExecutionEnabled));
        }
        return CreatedAtAction(nameof(Get), new { id = request.Id }, PrivacyReceipt.From(request, Now, DeletionExecutionEnabled));
    }

    private async Task<bool> ValidPasswordAsync(Guid actor, string password, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == actor && x.EmailVerified && !x.IsDisabled, ct);
        return user is not null && passwords.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
    }

    private ObjectResult ReauthenticationRequired() =>
        Problem(statusCode: 403, title: "Verify your account and re-enter the current password.");

    // The registered production executor is policy-blocked until owner/legal approval.
    private bool DeletionExecutionEnabled => false;
}
