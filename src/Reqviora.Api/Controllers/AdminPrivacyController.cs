using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Reqviora.Api.Configuration;
using Reqviora.Api.Features.Privacy;
using Reqviora.Api.Features.ProjectWorkflow;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Api.Controllers;

[ApiController, Authorize(Policy = AuthorizationPolicies.Administrator), Route("api/admin/privacy/deletions")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminPrivacyController(ReqvioraDbContext db, TimeProvider clock, IConfiguration configuration,
    Reqviora.Infrastructure.Services.AccountDeletionNotifications deletionNotifications) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PrivacyReceipt[]>> List([FromQuery, Range(0, 1_000_000)] int offset = 0,
        [FromQuery, Range(1, 100)] int limit = 50, CancellationToken ct = default)
    {
        var rows = await db.PrivacyRequests.AsNoTracking().Where(x => x.Kind == PrivacyRequestKind.Deletion &&
                x.State == PrivacyRequestState.PendingReview)
            .OrderBy(x => x.CreatedUnix).ThenBy(x => x.Id).Skip(offset).Take(limit)
            .Select(x => new PrivacyReceipt.Row(x.Id, x.UserId, x.Kind, x.State,
                x.CreatedUnix, x.ChangedUnix, x.ExpiresUnix, x.ExecuteAfterUnix, x.ExecutionAttempts,
                x.LastFailureCode, x.Revision)).ToArrayAsync(ct);
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        return Ok(rows.Select(x => PrivacyReceipt.From(x, now, ExecutionEnabled)).ToArray());
    }

    [HttpPost("{id:guid}/approve"), EnableRateLimiting("authentication")]
    public Task<ActionResult<PrivacyReceipt>> Approve(Guid id, PrivacyController.TransitionBody body, CancellationToken ct) =>
        Review(id, body, approve: true, ct);

    [HttpPost("{id:guid}/reject"), EnableRateLimiting("authentication")]
    public Task<ActionResult<PrivacyReceipt>> Reject(Guid id, PrivacyController.TransitionBody body, CancellationToken ct) =>
        Review(id, body, approve: false, ct);

    private async Task<ActionResult<PrivacyReceipt>> Review(
        Guid id, PrivacyController.TransitionBody body, bool approve, CancellationToken ct)
    {
        var actor = ProjectApiAccess.RequireUserId(User);
        var request = await db.PrivacyRequests.SingleOrDefaultAsync(x => x.Id == id &&
            x.Kind == PrivacyRequestKind.Deletion, ct);
        if (request is null) return NotFound();
        if (request.UserId == actor) return Forbid();
        if (request.State != PrivacyRequestState.PendingReview || request.Revision != body.ExpectedRevision)
            return Conflict(new { code = "privacy_request_changed" });
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var waitingDays = Math.Clamp(configuration.GetValue("Privacy:DeletionWaitingDays", 14), 1, 90);
        request.State = approve ? PrivacyRequestState.Scheduled : PrivacyRequestState.Rejected;
        if (approve)
        {
            request.ExecuteAfterUnix = checked(now + waitingDays * 86400L);
            request.ApprovedBy = actor;
        }
        else request.Slot = request.Id;
        request.ChangedUnix = now;
        request.Revision = Guid.NewGuid();
        db.AuditEvents.Add(PrivacyReceipt.Audit(actor, id,
            approve ? "approved-waiting" : "deletion-rejected", 200, now));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { code = "privacy_request_changed" }); }
        await deletionNotifications.SendAsync(request.UserId, approve ? "scheduled" : "rejected",
            request.ExecuteAfterUnix is long after ? DateTimeOffset.FromUnixTimeSeconds(after) : null, ct);
        return Ok(PrivacyReceipt.From(request, request.ChangedUnix, ExecutionEnabled));
    }

    // The registered production executor is policy-blocked until owner/legal approval.
    private bool ExecutionEnabled => false;
}
