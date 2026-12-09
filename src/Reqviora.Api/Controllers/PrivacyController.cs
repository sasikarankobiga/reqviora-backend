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
    PersonalExport exports, TimeProvider clock, IConfiguration configuration,
    IAccountDeletionPreflight deletionPreflight,
    AccountDeletionNotifications deletionNotifications) : ControllerBase
{
    public sealed record ExportBody([Required, StringLength(1024)] string CurrentPassword);
    public sealed record DeleteBody([Required, StringLength(1024)] string CurrentPassword,
        [Required, StringLength(40)] string Confirmation);
    public sealed record TransitionBody(Guid ExpectedRevision);
    public sealed record OwnershipTransferBody(Guid ProjectId, Guid RecipientId, Guid ExpectedRevision);
    public sealed record OwnershipTransferReceipt(Guid Id, Guid PrivacyRequestId, Guid ProjectId,
        Guid CurrentOwnerId, Guid RecipientId, string Status, string ProjectName, DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt, Guid Revision);

    [HttpGet("deletion-readiness")]
    public async Task<ActionResult<AccountDeletionReadiness>> DeletionReadiness(CancellationToken ct)
    {
        var actor = Actor;
        var requestId = await db.PrivacyRequests.AsNoTracking()
            .Where(x => x.UserId == actor && x.Kind == PrivacyRequestKind.Deletion && x.Slot == Guid.Empty &&
                x.ExecutionAttempts == 0 && (x.State == PrivacyRequestState.PendingReview ||
                    x.State == PrivacyRequestState.ApprovedHold || x.State == PrivacyRequestState.Scheduled))
            .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
        return Ok(await deletionPreflight.InspectAsync(actor, requestId, ct));
    }

    [HttpPost("deletions/{id:guid}/ownership-transfers")]
    public async Task<ActionResult<OwnershipTransferReceipt>> ProposeOwnershipTransfer(
        Guid id, OwnershipTransferBody body, CancellationToken ct)
    {
        var actor = Actor;
        var request = await db.PrivacyRequests.SingleOrDefaultAsync(x => x.Id == id && x.UserId == actor &&
            x.Kind == PrivacyRequestKind.Deletion && x.Slot == Guid.Empty, ct);
        if (request is null) return NotFound();
        if (request.Revision != body.ExpectedRevision || !CanPlan(request))
            return Conflict(new { code = "privacy_request_changed" });
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(
            x => x.Id == body.ProjectId && x.OwnerId == actor, ct);
        if (project is null)
            return Problem(statusCode: 409, title: "The project is no longer owned by this account.");
        if (actor == body.RecipientId || !await EligibleMemberAsync(body.ProjectId, body.RecipientId, ct))
            return Problem(statusCode: 409, title: "Choose a verified active project member.");

        var now = Now;
        var plan = await db.AccountDeletionOwnershipTransfers.SingleOrDefaultAsync(
            x => x.PrivacyRequestId == id && x.ProjectId == body.ProjectId, ct);
        if (plan is { State: OwnershipTransferPlanState.Accepted } && plan.RecipientId != body.RecipientId)
            return Conflict(new { code = "ownership_transfer_already_accepted" });
        if (plan is not null && plan.RecipientId == body.RecipientId && plan.State != OwnershipTransferPlanState.Cancelled)
            return Ok(ToReceipt(plan, project.Name));
        if (plan is null)
        {
            plan = new AccountDeletionOwnershipTransfer
            {
                PrivacyRequestId = id, ProjectId = body.ProjectId, CurrentOwnerId = actor,
                RecipientId = body.RecipientId, CreatedUnix = now, ChangedUnix = now
            };
            db.AccountDeletionOwnershipTransfers.Add(plan);
        }
        else if (plan.RecipientId != body.RecipientId || plan.State == OwnershipTransferPlanState.Cancelled)
        {
            plan.RecipientId = body.RecipientId;
            plan.State = OwnershipTransferPlanState.Proposed;
            plan.AcceptedUnix = null;
            plan.ChangedUnix = now;
            plan.Revision = Guid.NewGuid();
        }
        request.Revision = Guid.NewGuid();
        db.AuditEvents.Add(PrivacyReceipt.Audit(actor, id, "ownership-transfer-proposed", 200, now));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            if (await db.PrivacyRequests.AnyAsync(x => x.Id == id && x.Revision != body.ExpectedRevision, ct))
                return Conflict(new { code = "privacy_request_changed" });
            throw;
        }
        return Ok(ToReceipt(plan, project.Name));
    }

    [HttpGet("ownership-transfers/incoming")]
    public async Task<ActionResult<OwnershipTransferReceipt[]>> IncomingOwnershipTransfers(CancellationToken ct)
    {
        var actor = Actor;
        var plans = await (from plan in db.AccountDeletionOwnershipTransfers.AsNoTracking()
            join request in db.PrivacyRequests on plan.PrivacyRequestId equals request.Id
            join project in db.Projects on plan.ProjectId equals project.Id
            where plan.RecipientId == actor && plan.State == OwnershipTransferPlanState.Proposed &&
                request.Slot == Guid.Empty && request.ExecutionAttempts == 0 &&
                (request.State == PrivacyRequestState.PendingReview ||
                    request.State == PrivacyRequestState.Scheduled || request.State == PrivacyRequestState.ApprovedHold) &&
                project.OwnerId == plan.CurrentOwnerId &&
                request.UserId == plan.CurrentOwnerId && request.Kind == PrivacyRequestKind.Deletion &&
                db.ProjectMembers.Any(x => x.ProjectId == project.Id && x.UserId == actor &&
                    (x.Role == ProjectMemberRoles.Viewer || x.Role == ProjectMemberRoles.Editor)) &&
                db.Users.Any(user => user.Id == actor && user.EmailVerified && !user.IsDisabled)
            orderby plan.CreatedUnix, plan.Id
            select new { Plan = plan, project.Name }).ToArrayAsync(ct);
        return Ok(plans.Select(x => ToReceipt(x.Plan, x.Name)).ToArray());
    }

    [HttpPost("ownership-transfers/{id:guid}/accept")]
    public async Task<ActionResult<OwnershipTransferReceipt>> AcceptOwnershipTransfer(
        Guid id, TransitionBody body, CancellationToken ct)
    {
        var actor = Actor;
        var row = await (from transfer in db.AccountDeletionOwnershipTransfers
            join request in db.PrivacyRequests on transfer.PrivacyRequestId equals request.Id
            join project in db.Projects on transfer.ProjectId equals project.Id
            where transfer.Id == id && transfer.RecipientId == actor
            select new { Plan = transfer, Request = request, project.Name, project.OwnerId }).SingleOrDefaultAsync(ct);
        if (row is null) return NotFound();
        var plan = row.Plan;
        if (plan.State != OwnershipTransferPlanState.Proposed || plan.Revision != body.ExpectedRevision)
            return Conflict(new { code = "ownership_transfer_changed" });
        if (row.Request.Slot != Guid.Empty || !CanPlan(row.Request) ||
            row.OwnerId != plan.CurrentOwnerId || !await EligibleMemberAsync(plan.ProjectId, actor, ct))
            return Problem(statusCode: 409, title: "This ownership proposal is no longer eligible.");
        var now = Now;
        plan.State = OwnershipTransferPlanState.Accepted;
        plan.AcceptedUnix = now;
        plan.ChangedUnix = now;
        plan.Revision = Guid.NewGuid();
        row.Request.Revision = Guid.NewGuid();
        db.AuditEvents.Add(PrivacyReceipt.Audit(actor, plan.PrivacyRequestId, "ownership-transfer-accepted", 200, now));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { code = "ownership_transfer_changed" }); }
        return Ok(ToReceipt(plan, row.Name));
    }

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
        if (request.Revision != body.ExpectedRevision || !CanPlan(request))
            return Conflict(new { code = "privacy_request_changed" });
        request.State = PrivacyRequestState.Cancelled;
        request.Slot = request.Id;
        request.ChangedUnix = Now;
        request.Revision = Guid.NewGuid();
        var plans = await db.AccountDeletionOwnershipTransfers.Where(x => x.PrivacyRequestId == request.Id &&
            x.State != OwnershipTransferPlanState.Cancelled).ToArrayAsync(ct);
        foreach (var plan in plans)
        {
            plan.State = OwnershipTransferPlanState.Cancelled;
            plan.ChangedUnix = request.ChangedUnix;
            plan.Revision = Guid.NewGuid();
        }
        db.AuditEvents.Add(PrivacyReceipt.Audit(actor, id, "cancelled", 200, request.ChangedUnix));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { code = "privacy_request_changed" }); }
        await deletionNotifications.SendAsync(actor, "cancelled", null, ct);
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
        if (request.Kind == PrivacyRequestKind.Deletion)
            await deletionNotifications.SendAsync(request.UserId, "requested", null, ct);
        return CreatedAtAction(nameof(Get), new { id = request.Id }, PrivacyReceipt.From(request, Now, DeletionExecutionEnabled));
    }

    private async Task<bool> ValidPasswordAsync(Guid actor, string password, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == actor && x.EmailVerified && !x.IsDisabled, ct);
        return user is not null && passwords.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
    }

    private ObjectResult ReauthenticationRequired() =>
        Problem(statusCode: 403, title: "Verify your account and re-enter the current password.");

    private static bool CanPlan(PrivacyRequest request) => request.ExecutionAttempts == 0 &&
        request.State is PrivacyRequestState.PendingReview or PrivacyRequestState.ApprovedHold or PrivacyRequestState.Scheduled;

    private Task<bool> EligibleMemberAsync(Guid projectId, Guid userId, CancellationToken ct) =>
        db.ProjectMembers.AnyAsync(x => x.ProjectId == projectId && x.UserId == userId &&
            (x.Role == ProjectMemberRoles.Viewer || x.Role == ProjectMemberRoles.Editor) &&
            db.Users.Any(user => user.Id == userId && user.EmailVerified && !user.IsDisabled), ct);

    private static OwnershipTransferReceipt ToReceipt(AccountDeletionOwnershipTransfer row, string projectName) => new(
        row.Id, row.PrivacyRequestId, row.ProjectId, row.CurrentOwnerId, row.RecipientId,
        row.State.ToString().ToLowerInvariant(), projectName, DateTimeOffset.FromUnixTimeSeconds(row.CreatedUnix),
        DateTimeOffset.FromUnixTimeSeconds(row.ChangedUnix), row.Revision);

    // The registered production executor is policy-blocked until owner/legal approval.
    private bool DeletionExecutionEnabled => false;
}
