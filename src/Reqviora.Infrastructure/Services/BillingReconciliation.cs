using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Services;

public sealed record ReconciliationReport(Guid OrderId, string OrderNumber, Guid ProjectId, string Status,
    long AmountMinor, string Currency, Guid Revision, string[] Findings, string[] AvailableActions);
public sealed record LegacyReconciliationReport(Guid OrderId, string OrderNumber, Guid ProjectId,
    string Status, decimal Amount, string Currency, string[] Findings);

public sealed class BillingReconciliation(ReqvioraDbContext db, TimeProvider clock)
{
    private const int EvidenceLimit = 100;
    public const string Restore = "restore_missing_entitlement";
    public const string Revoke = "revoke_reversed_entitlement";

    public async Task<ReconciliationReport[]> ListAsync(Guid? projectId, int offset, int limit, CancellationToken ct)
    {
        var orders = db.PaymentOrders.AsNoTracking();
        if (projectId.HasValue) orders = orders.Where(x => x.ProjectId == projectId);
        var records = await orders.OrderBy(x => x.Id).Skip(offset).Take(limit).ToArrayAsync(ct);
        var reports = new List<ReconciliationReport>();
        foreach (var order in records) reports.Add(await AssessAsync(order, ct));
        return reports.ToArray();
    }

    public async Task<ReconciliationReport?> FindAsync(Guid orderId, CancellationToken ct)
    {
        var order = await db.PaymentOrders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == orderId, ct);
        return order is null ? null : await AssessAsync(order, ct);
    }

    public async Task<LegacyReconciliationReport[]> ListLegacyAsync(Guid? projectId, int offset, int limit, CancellationToken ct)
    {
        var orders = db.ProjectPaymentOrders.AsNoTracking();
        if (projectId.HasValue) orders = orders.Where(x => x.ProjectId == projectId);
        var rows = await orders.OrderBy(x => x.Id).Skip(offset).Take(limit).ToArrayAsync(ct);
        return rows.Select(x => new LegacyReconciliationReport(x.Id, x.OrderReference, x.ProjectId, x.Status.ToString(),
            x.Amount, x.Currency, x.Status switch
            {
                ProjectPaymentStatus.Pending => ["pending_payment", "legacy_evidence_limited"],
                ProjectPaymentStatus.Succeeded when string.IsNullOrWhiteSpace(x.GatewayPaymentId) =>
                    ["missing_provider_reference", "legacy_evidence_limited"],
                _ => ["legacy_evidence_limited"]
            })).ToArray();
    }

    public async Task<string> ApplyAsync(Guid orderId, Guid actor, Guid expectedRevision, string action, CancellationToken ct)
    {
        var before = await FindAsync(orderId, ct);
        if (before is null) return "not_found";
        if (await AlreadyAppliedAsync(before, action, ct)) return "already_applied";
        if (before.Revision != expectedRevision || !before.AvailableActions.Contains(action)) return "review_required";

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // Use the same order-row concurrency token as the verified callback.
            var claimed = await db.PaymentOrders.Where(x => x.Id == orderId && x.ConcurrencyToken == expectedRevision)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.ConcurrencyToken, Guid.NewGuid()), ct);
            if (claimed != 1) return "review_required";
            var current = await FindAsync(orderId, ct);
            if (current is null || !current.AvailableActions.Contains(action)) return "review_required";

            var now = clock.GetUtcNow();
            if (action == Restore)
            {
                db.ProjectEntitlements.Add(new ProjectEntitlement
                    { ProjectId = current.ProjectId, PaymentOrderId = orderId, GrantedAt = now, Status = "Active" });
            }
            else
            {
                var changed = await db.ProjectEntitlements
                    .Where(x => x.ProjectId == current.ProjectId && x.PaymentOrderId == orderId && x.Status == "Active")
                    .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Status, "Revoked")
                        .SetProperty(x => x.RevokedAt, now), ct);
                if (changed != 1) return "review_required";
            }
            db.PaymentAuditRecords.Add(new PaymentAuditRecord { PaymentOrderId = orderId, ActorId = actor,
                Action = "ReconciliationApplied", Outcome = "Applied", Details = action, OccurredAt = now });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return "applied";
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            return "review_required";
        }
    }

    private async Task<ReconciliationReport> AssessAsync(PaymentOrder order, CancellationToken ct)
    {
        var tx = await db.PaymentTransactions.AsNoTracking().Where(x => x.PaymentOrderId == order.Id)
            .Take(EvidenceLimit + 1).ToArrayAsync(ct);
        var refund = await db.PaymentRefunds.AsNoTracking().SingleOrDefaultAsync(x => x.PaymentOrderId == order.Id, ct);
        var entitlements = await db.ProjectEntitlements.AsNoTracking()
            .Where(x => x.ProjectId == order.ProjectId || x.PaymentOrderId == order.Id).ToArrayAsync(ct);
        var exactEntitlement = entitlements.SingleOrDefault(x => x.ProjectId == order.ProjectId && x.PaymentOrderId == order.Id);
        var findings = new List<string>();
        var actions = new List<string>();
        var expired = order.ExpiresAt <= clock.GetUtcNow();
        if (order.Status is PaymentStatuses.Pending or PaymentStatuses.Processing)
            findings.Add(expired ? "pending_past_expiry" : "pending_payment");
        if (refund?.Status is "Requested" or "Processing") findings.Add("pending_refund");
        if (tx.Length == 0 && order.Status is not PaymentStatuses.Pending) findings.Add("missing_notification_evidence");
        if (tx.Length > EvidenceLimit) findings.Add("evidence_limit_exceeded");

        bool Matches(PaymentTransaction item) => item.Provider == "PayHere" &&
            !string.IsNullOrWhiteSpace(order.ProviderPaymentId) &&
            item.ProviderPaymentId == order.ProviderPaymentId && item.Currency == order.Currency &&
            item.AmountMinor == order.AmountMinor && item.EventKey.Length == 64 && item.EventKey == item.PayloadSha256;

        var mismatched = tx.Any(x => !Matches(x));
        var success = tx.Count(x => Matches(x) && x.Status == PaymentStatuses.Succeeded && x.ProviderStatusCode == "2");
        var disputed = tx.Any(x => Matches(x) && x.Status == PaymentStatuses.Disputed && x.ProviderStatusCode == "-3");
        var successAudit = await HasNotificationAuditAsync(order.Id, PaymentStatuses.Succeeded, "2", ct);
        var disputeAudit = await HasNotificationAuditAsync(order.Id, PaymentStatuses.Disputed, "-3", ct);
        var validRefund = refund is { Status: "Succeeded", CompletedAt: not null } &&
            !string.IsNullOrWhiteSpace(refund.ProviderRefundId) && refund.Currency == order.Currency &&
            refund.AmountMinor == order.AmountMinor &&
            await db.PaymentAuditRecords.AsNoTracking().AnyAsync(x => x.PaymentOrderId == order.Id &&
                x.Action == "RefundCompleted" && x.Outcome == "Succeeded", ct);
        if (mismatched) findings.Add("transaction_mismatch");
        if (success > 1) findings.Add("duplicate_settlement_evidence");
        if (order.Status is PaymentStatuses.Pending or PaymentStatuses.Processing && (success > 0 || disputed))
            findings.Add("inconsistent_pending_order");
        if (order.Status == PaymentStatuses.Succeeded && (success != 1 || !successAudit || disputed))
            findings.Add("inconsistent_settlement");
        if ((order.Status == PaymentStatuses.Refunded && !validRefund) ||
            (refund is { Status: "Succeeded" } && (order.Status != PaymentStatuses.Refunded || !validRefund)))
            findings.Add("inconsistent_refund");
        if (order.Status == PaymentStatuses.Disputed && (!disputed || !disputeAudit)) findings.Add("inconsistent_dispute");
        if (entitlements.Length > (exactEntitlement is null ? 0 : 1)) findings.Add("entitlement_assigned_elsewhere");

        var multiplePaidOrders = await db.PaymentOrders.AsNoTracking().AnyAsync(x => x.ProjectId == order.ProjectId &&
            x.Id != order.Id && x.Status == PaymentStatuses.Succeeded, ct);
        if (multiplePaidOrders) findings.Add("another_settled_order");
        if (order.Status == PaymentStatuses.Succeeded && exactEntitlement?.Status != "Active")
        {
            findings.Add("missing_active_entitlement");
            if (entitlements.Length == 0 && !multiplePaidOrders && !mismatched && !disputed && success == 1 &&
                successAudit && refund is null && tx.Length <= EvidenceLimit)
                actions.Add(Restore);
        }
        if (exactEntitlement?.Status == "Active" && order.Status != PaymentStatuses.Succeeded)
        {
            findings.Add("active_entitlement_for_unsettled_order");
            if (!mismatched && tx.Length <= EvidenceLimit &&
                ((order.Status == PaymentStatuses.Refunded && validRefund) ||
                 (order.Status == PaymentStatuses.Disputed && disputed && disputeAudit)))
                actions.Add(Revoke);
        }
        return new(order.Id, order.OrderNumber, order.ProjectId, order.Status, order.AmountMinor, order.Currency,
            order.ConcurrencyToken, findings.ToArray(), actions.ToArray());
    }

    private Task<bool> HasNotificationAuditAsync(Guid id, string outcome, string code, CancellationToken ct) =>
        db.PaymentAuditRecords.AsNoTracking().AnyAsync(x => x.PaymentOrderId == id &&
            x.Action == "NotificationProcessed" && x.Outcome == outcome && x.Details == code, ct);

    private async Task<bool> AlreadyAppliedAsync(ReconciliationReport order, string action, CancellationToken ct)
    {
        if (!await db.PaymentAuditRecords.AsNoTracking().AnyAsync(x => x.PaymentOrderId == order.OrderId &&
                x.Action == "ReconciliationApplied" && x.Details == action, ct)) return false;
        var state = action == Restore ? "Active" : "Revoked";
        return await db.ProjectEntitlements.AsNoTracking().AnyAsync(x => x.ProjectId == order.ProjectId &&
            x.PaymentOrderId == order.OrderId && x.Status == state, ct);
    }
}
