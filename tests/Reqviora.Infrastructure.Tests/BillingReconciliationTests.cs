using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Services;
using Xunit;

namespace Reqviora.Infrastructure.Tests;

public sealed partial class BillingServiceTests
{
    [Theory]
    [MemberData(nameof(Providers))]
    public async Task Reconciliation_needs_verified_evidence_and_applies_only_the_selected_entitlement_fix(string provider)
    {
        await using var fixture = await BillingFixture.CreateAsync(provider: provider);
        var checkout = await fixture.Service.CreateCheckoutAsync(fixture.Project.Id, fixture.Owner.Id, Contact(), default);
        var review = new BillingReconciliation(fixture.Db, TimeProvider.System);
        var pending = (await review.FindAsync(checkout.PaymentId, default))!;
        Assert.Contains("pending_payment", pending.Findings);
        Assert.Equal("review_required", await review.ApplyAsync(pending.OrderId, fixture.Admin.Id,
            pending.Revision, BillingReconciliation.Restore, default));
        await fixture.Service.ProcessNotificationAsync(fixture.Notification(checkout.OrderId, "PAY-RECON", "125.00", "2"), default);
        // Create a missing entitlement in the disposable test database only.
        await fixture.Db.ProjectEntitlements.ExecuteDeleteAsync();
        fixture.Db.ChangeTracker.Clear();
        var missing = (await review.FindAsync(checkout.PaymentId, default))!;
        Assert.Equal(BillingReconciliation.Restore, Assert.Single(missing.AvailableActions));
        Assert.Equal("review_required", await review.ApplyAsync(missing.OrderId, fixture.Admin.Id,
            pending.Revision, BillingReconciliation.Restore, default));
        Assert.Equal("applied", await review.ApplyAsync(missing.OrderId, fixture.Admin.Id,
            missing.Revision, BillingReconciliation.Restore, default));
        Assert.Equal("already_applied", await review.ApplyAsync(missing.OrderId, fixture.Admin.Id,
            missing.Revision, BillingReconciliation.Restore, default));
        Assert.Single(await fixture.Db.ProjectEntitlements.Where(x => x.Status == "Active").ToArrayAsync());
        await using var callbackDb = fixture.OpenDb();
        await fixture.ServiceFor(callbackDb, TimeProvider.System).ProcessNotificationAsync(
            fixture.Notification(checkout.OrderId, "PAY-RECON", "125.00", "-3"), default);
        // Model a stale entitlement that was left active by an older deployment.
        await fixture.Db.ProjectEntitlements.ExecuteUpdateAsync(x => x.SetProperty(row => row.Status, "Active"));
        var disputed = (await review.FindAsync(checkout.PaymentId, default))!;
        Assert.Equal(BillingReconciliation.Revoke, Assert.Single(disputed.AvailableActions));
        Assert.Equal("applied", await review.ApplyAsync(disputed.OrderId, fixture.Admin.Id,
            disputed.Revision, BillingReconciliation.Revoke, default));
        Assert.Equal("already_applied", await review.ApplyAsync(disputed.OrderId, fixture.Admin.Id,
            disputed.Revision, BillingReconciliation.Revoke, default));
        Assert.Empty(await fixture.Db.ProjectEntitlements.Where(x => x.Status == "Active").ToArrayAsync());
        Assert.Equal(2, await fixture.Db.PaymentTransactions.CountAsync());
        Assert.Equal(2, await fixture.Db.PaymentAuditRecords.CountAsync(x => x.Action == "ReconciliationApplied"));
        Assert.Equal(checkout.OrderId, (await review.FindAsync(checkout.PaymentId, default))!.OrderNumber);
    }

    [NativeBillingDatabaseFact]
    public async Task Reconciliation_racing_a_verified_dispute_cannot_leave_an_active_entitlement()
    {
        foreach (var provider in Providers().Select(row => (string)row[0]).Where(name => name != "sqlite"))
        {
            await using var f = await BillingFixture.CreateAsync(provider: provider);
            var checkout = await f.Service.CreateCheckoutAsync(f.Project.Id, f.Owner.Id, Contact(), default);
            await f.Service.ProcessNotificationAsync(f.Notification(checkout.OrderId, "PAY-RACE", "125.00", "2"), default);
            await f.Db.ProjectEntitlements.ExecuteDeleteAsync();
            var prior = (await new BillingReconciliation(f.Db, TimeProvider.System).FindAsync(checkout.PaymentId, default))!;
            var dispute = f.Notification(checkout.OrderId, "PAY-RACE", "125.00", "-3");
            await using var repairDb = f.OpenDb();
            await using var callbackDb = f.OpenDb();
            var repair = new BillingReconciliation(repairDb, TimeProvider.System)
                .ApplyAsync(prior.OrderId, f.Admin.Id, prior.Revision, BillingReconciliation.Restore, default);
            var callback = f.ServiceFor(callbackDb, TimeProvider.System).ProcessNotificationAsync(dispute, default);
            try { await Task.WhenAll(repair, callback); }
            catch (DbUpdateConcurrencyException) when (callback.IsFaulted)
            {
                await using var retryDb = f.OpenDb();
                await f.ServiceFor(retryDb, TimeProvider.System).ProcessNotificationAsync(dispute, default);
            }
            var current = (await new BillingReconciliation(f.Db, TimeProvider.System).FindAsync(checkout.PaymentId, default))!;
            Assert.Equal(PaymentStatuses.Disputed, current.Status);
            Assert.DoesNotContain(await f.Db.ProjectEntitlements.AsNoTracking().ToArrayAsync(), x => x.Status == "Active");
        }
    }
}
