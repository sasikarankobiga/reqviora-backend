using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Services;

public sealed record AccountDeletionProjectReadiness(
    Guid ProjectId, string ProjectName, bool Shared, string? TransferStatus,
    IReadOnlyList<AccountDeletionTransferCandidate> Candidates);

public sealed record AccountDeletionTransferCandidate(Guid UserId, string DisplayName, string Role);
public sealed record AccountDeletionReadiness(
    bool IdentityEligible, bool CanExecute, IReadOnlyList<string> BlockingReasons,
    IReadOnlyList<AccountDeletionProjectReadiness> OwnedProjects, Guid? ActiveRequestId);

public interface IAccountDeletionPreflight
{
    Task<AccountDeletionReadiness> InspectAsync(Guid userId, Guid? requestId, CancellationToken ct);
}

public sealed class AccountDeletionPreflight(ReqvioraDbContext db) : IAccountDeletionPreflight
{
    public async Task<AccountDeletionReadiness> InspectAsync(Guid userId, Guid? requestId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().Where(x => x.Id == userId)
            .Select(x => new { x.EmailVerified, x.IsDisabled }).SingleOrDefaultAsync(ct);
        var identityEligible = user is { EmailVerified: true, IsDisabled: false };
        var blockers = new List<string>();
        if (!identityEligible) blockers.Add("account_identity_not_eligible");

        var projects = await db.Projects.AsNoTracking().Where(x => x.OwnerId == userId)
            .OrderBy(x => x.Name).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.Name, x.WorkspaceId }).ToArrayAsync(ct);
        var projectIds = projects.Select(x => x.Id).ToArray();
        var members = await db.ProjectMembers.AsNoTracking()
            .Where(x => projectIds.Contains(x.ProjectId) && x.UserId != userId)
            .Join(db.Users.AsNoTracking(),
                member => member.UserId, candidate => candidate.Id,
                (member, candidate) => new { member.ProjectId, member.UserId, candidate.DisplayName, member.Role,
                    candidate.EmailVerified, candidate.IsDisabled })
            .ToArrayAsync(ct);
        var invitedProjectIds = await db.ProjectInvitations.AsNoTracking()
            .Where(x => projectIds.Contains(x.ProjectId) && x.Status == ProjectInvitationStatuses.Pending)
            .Select(x => x.ProjectId).Distinct().ToArrayAsync(ct);
        var plans = requestId.HasValue
            ? await db.AccountDeletionOwnershipTransfers.AsNoTracking()
                .Where(x => x.PrivacyRequestId == requestId && x.CurrentOwnerId == userId &&
                    x.State != OwnershipTransferPlanState.Cancelled).ToArrayAsync(ct)
            : [];

        var owned = projects.Select(project =>
        {
            var candidates = members.Where(x => x.ProjectId == project.Id && x.EmailVerified && !x.IsDisabled &&
                    (x.Role == ProjectMemberRoles.Viewer || x.Role == ProjectMemberRoles.Editor))
                .OrderBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.UserId)
                .Select(x => new AccountDeletionTransferCandidate(x.UserId, x.DisplayName, x.Role)).ToArray();
            var plan = plans.SingleOrDefault(x => x.ProjectId == project.Id &&
                candidates.Any(candidate => candidate.UserId == x.RecipientId));
            var shared = project.WorkspaceId.HasValue || members.Any(x => x.ProjectId == project.Id) ||
                invitedProjectIds.Contains(project.Id);
            if (shared)
            {
                if (plan?.State != OwnershipTransferPlanState.Accepted) blockers.Add("ownership_transfer_required");
                blockers.Add("ownership_transfer_rules_unapproved");
            }
            else blockers.Add("personal_project_cleanup_rules_unapproved");
            return new AccountDeletionProjectReadiness(
                project.Id, project.Name, shared, plan?.State.ToString().ToLowerInvariant(), candidates);
        }).ToArray();

        if (await db.Workspaces.AsNoTracking().AnyAsync(x => x.OwnerUserId == userId, ct))
            blockers.Add("workspace_ownership_rules_unapproved");
        if (await db.PaymentOrders.AsNoTracking().AnyAsync(x => x.RequestedBy == userId ||
                projectIds.Contains(x.ProjectId), ct))
            blockers.Add("billing_retention_rules_unapproved");
        // These checks cannot clear until the actual policy and sources are implemented.
        blockers.Add("legal_hold_rules_unapproved");
        blockers.Add("provider_deletion_rules_unapproved");
        blockers.Add("object_deletion_rules_unapproved");

        var distinct = blockers.Distinct(StringComparer.Ordinal).ToArray();
        return new(identityEligible, distinct.Length == 0, distinct, owned, requestId);
    }
}

// The policy-blocked executor has no dependency on this step.
public sealed class RevokeAccountAccessStep(
    ReqvioraDbContext db, IAccountDeletionPreflight preflight, TimeProvider clock)
{
    private const string Step = "revoke_account_access";

    public async Task ExecuteAsync(Guid requestId, Guid userId, string leaseOwner, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(leaseOwner) || !(await preflight.InspectAsync(userId, requestId, ct)).CanExecute)
            throw new InvalidOperationException("Account deletion readiness checks did not pass.");

        var now = clock.GetUtcNow();
        var unix = now.ToUnixTimeSeconds();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var fenced = await db.PrivacyRequests.Where(x => x.Id == requestId && x.UserId == userId &&
                x.Kind == PrivacyRequestKind.Deletion && x.State == PrivacyRequestState.Running &&
                x.ApprovedBy != null && x.ApprovedBy != userId && x.LeaseOwner == leaseOwner &&
                x.LeaseExpiresUnix > unix)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.ChangedUnix, x => x.ChangedUnix), ct);
        if (fenced != 1) throw new InvalidOperationException("Account deletion execution lease is no longer valid.");
        if (await db.AccountDeletionCheckpoints.AnyAsync(x => x.PrivacyRequestId == requestId && x.Step == Step &&
                x.State == AccountDeletionCheckpointState.Completed, ct))
        {
            await transaction.CommitAsync(ct);
            return;
        }

        await db.RefreshTokens.Where(x => x.UserId == userId && x.RevokedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.RevokedAt, now), ct);
        await db.McpAccessGrants.Where(x => x.OwnerId == userId && x.RevokedAt == null)
            .ExecuteUpdateAsync(update => update
                .SetProperty(x => x.RevokedAt, now)
                .SetProperty(x => x.RevokedBy, userId)
                .SetProperty(x => x.RevocationReason, "account_deletion_execution"), ct);
        await db.Users.Where(x => x.Id == userId)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.SessionVersion, x => x.SessionVersion + 1), ct);
        db.AccountDeletionCheckpoints.Add(new AccountDeletionCheckpoint
        {
            PrivacyRequestId = requestId, Step = Step, State = AccountDeletionCheckpointState.Completed,
            Attempts = 1, ChangedUnix = unix
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
