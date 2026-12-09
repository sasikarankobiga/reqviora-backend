using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Services;

/// <summary>Two free projects per owner, ranked by persisted creation time and ID.</summary>
public static class ProjectQuota
{
    public const int FreeLimit = 2;

    public static int RemainingForCount(int projectCount) => Math.Max(0, FreeLimit - projectCount);

    public sealed record Allowance(int ProjectCount, int FreeProjectLimit, int FreeProjectsRemaining);
    public sealed record Access(Guid ProjectId, int ProjectNumber, bool Free,
        bool Paid, bool Pending, bool PaymentRequired);

    public static async Task<Allowance> ReadAllowanceAsync(ReqvioraDbContext db, Guid ownerId, CancellationToken ct)
    {
        var count = await db.Projects.AsNoTracking().CountAsync(p => p.OwnerId == ownerId, ct);
        return new(count, FreeLimit, RemainingForCount(count));
    }

    public static async Task<Access?> ReadAccessAsync(ReqvioraDbContext db, Guid projectId,
        Guid actorId, CancellationToken ct, bool includeSimulated = false)
    {
        var ownerId = await db.Projects.AsNoTracking()
            .Where(p => p.Id == projectId && (p.OwnerId == actorId ||
                db.ProjectMembers.Any(m => m.ProjectId == p.Id && m.UserId == actorId)))
            .Select(p => (Guid?)p.OwnerId).SingleOrDefaultAsync(ct);
        if (ownerId is null) return null;

        // Materialize only identity/order metadata so SQLite, PostgreSQL and SQL Server
        // use the same DateTimeOffset and Guid comparison for simultaneous creations.
        var owned = await db.Projects.AsNoTracking().Where(p => p.OwnerId == ownerId.Value)
            .Select(p => new { p.Id, p.CreatedAt }).ToArrayAsync(ct);
        var ordered = owned.OrderBy(p => p.CreatedAt).ThenBy(p => p.Id).Select(p => p.Id).ToArray();
        var number = Array.IndexOf(ordered, projectId) + 1;
        if (number == 0) return null;

        var paid = await db.ProjectEntitlements.AsNoTracking()
            .AnyAsync(e => e.ProjectId == projectId && e.Status == "Active", ct) ||
            includeSimulated && await db.ProjectPaymentOrders.AsNoTracking().AnyAsync(o => o.ProjectId == projectId &&
                o.Status == ProjectPaymentStatus.Succeeded && o.GatewayPaymentId != null &&
                o.GatewayPaymentId.StartsWith(ProjectPaymentOrder.SimulatedPaymentPrefix), ct);
        var pending = !paid && await db.PaymentOrders.AsNoTracking()
            .AnyAsync(o => o.ProjectId == projectId &&
                (o.Status == PaymentStatuses.Pending || o.Status == PaymentStatuses.Processing), ct);
        var free = number <= FreeLimit;
        return new(projectId, number, free, paid, pending, !free && !paid);
    }
}
