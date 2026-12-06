using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Reqviora.Application.Features.Billing;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Services;

public sealed class SimulatedBillingService(ReqvioraDbContext db, IBillingService billing,
    IOptions<BillingOptions> options, TimeProvider clock)
{
    public async Task<PaymentHistoryItem> CheckoutAsync(Guid projectId, Guid actorId, Guid attemptId,
        string testCard, CancellationToken ct)
    {
        if (!options.Value.SimulatedCheckoutEnabled || options.Value.Enabled)
            throw new KeyNotFoundException("Simulated checkout is unavailable.");
        if (attemptId == Guid.Empty)
            throw new ArgumentException("A checkout attempt is required.");
        var status = testCard switch
        {
            "approved" => ProjectPaymentStatus.Succeeded,
            "declined" => ProjectPaymentStatus.Failed,
            "cancelled" => ProjectPaymentStatus.Cancelled,
            _ => throw new ArgumentException("Unknown simulation scenario.")
        };

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Claim the owned project row before reading or adding checkout attempts.
        var owned = await db.Projects.Where(project => project.Id == projectId && project.OwnerId == actorId)
            .ExecuteUpdateAsync(update => update.SetProperty(project => project.OwnerId, project => project.OwnerId), ct);
        if (owned != 1 || !await db.Users.AsNoTracking()
            .AnyAsync(user => user.Id == actorId && user.EmailVerified && !user.IsDisabled, ct))
            throw new UnauthorizedAccessException("Verified project owner access is required.");

        var orderId = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"reqviora-simulation/{projectId:N}/{actorId:N}/{attemptId:N}")).AsSpan(0, 16));
        var existing = await db.ProjectPaymentOrders.SingleOrDefaultAsync(order => order.Id == orderId, ct);
        if (existing is not null)
        {
            if (!existing.IsSimulated || existing.ProjectId != projectId || existing.PayerId != actorId ||
                existing.Status != status)
                throw new InvalidOperationException("The checkout attempt was already used.");
            return ProjectPaymentHistoryService.Map(existing);
        }

        if (await db.ProjectPaymentOrders.AnyAsync(order => order.ProjectId == projectId &&
            (order.Status == ProjectPaymentStatus.Succeeded || order.Status == ProjectPaymentStatus.Pending), ct) ||
            await db.ProjectEntitlements.AnyAsync(entitlement =>
                entitlement.ProjectId == projectId && entitlement.Status == "Active", ct))
            throw new InvalidOperationException("The project already has payment or an active checkout.");

        var price = await billing.GetPricingAsync(projectId, actorId, ct);
        if (!price.SimulatedCheckoutEnabled)
            throw new InvalidOperationException("Simulated checkout pricing is unavailable.");
        var order = ProjectPaymentOrder.CreateSimulated(orderId, projectId, actorId,
            price.AmountMinor / 100m, status, clock.GetUtcNow());
        db.ProjectPaymentOrders.Add(order);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return ProjectPaymentHistoryService.Map(order);
    }
}
