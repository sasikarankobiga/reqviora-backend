using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Services;
using Xunit;

namespace Reqviora.Infrastructure.Tests;

public sealed class SimulatedBillingTests
{
    [Fact]
    public async Task Simulation_preserves_private_receipts_and_only_grants_one_isolated_entitlement()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new ReqvioraDbContext(
            new DbContextOptionsBuilder<ReqvioraDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var owner = new User
        {
            Email = "owner@example.test", NormalizedEmail = "OWNER@EXAMPLE.TEST",
            DisplayName = "Owner", PasswordHash = "fixture", EmailVerified = true
        };
        var project = new Project { OwnerId = owner.Id, Name = "Simulated checkout fixture" };
        db.AddRange(owner, project);
        await db.SaveChangesAsync();
        var settings = Options.Create(new BillingOptions
        {
            SimulatedCheckoutEnabled = true, DefaultProjectPriceUsdMinor = 1299
        });
        var clock = TimeProvider.System;
        var service = new SimulatedBillingService(db, new BillingService(db, settings, clock, null!), settings, clock);
        var other = Guid.NewGuid();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.CheckoutAsync(project.Id, other, Guid.NewGuid(), "approved", default));

        var failed = await service.CheckoutAsync(project.Id, owner.Id, Guid.NewGuid(), "declined", default);
        var cancelled = await service.CheckoutAsync(project.Id, owner.Id, Guid.NewGuid(), "cancelled", default);
        Assert.Equal("failed", failed.Status);
        Assert.Equal("cancelled", cancelled.Status);
        Assert.False(failed.ReceiptAvailable);
        Assert.False((await ProjectQuota.ReadAccessAsync(db, project.Id, owner.Id, default, true))!.Paid);

        var attempt = Guid.NewGuid();
        var receipt = await service.CheckoutAsync(project.Id, owner.Id, attempt, "approved", default);
        Assert.Equal(receipt, await service.CheckoutAsync(project.Id, owner.Id, attempt, "approved", default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CheckoutAsync(project.Id, owner.Id, attempt, "cancelled", default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CheckoutAsync(project.Id, owner.Id, Guid.NewGuid(), "approved", default));
        Assert.True(receipt.ReceiptAvailable);
        Assert.Equal(12.99m, receipt.Amount);
        Assert.True((await ProjectQuota.ReadAccessAsync(db, project.Id, owner.Id, default, true))!.Paid);
        Assert.False((await ProjectQuota.ReadAccessAsync(db, project.Id, owner.Id, default))!.Paid);
        var history = new ProjectPaymentHistoryService(db);
        Assert.Null(await history.FindAsync(project.Id, other, receipt.PaymentId));
        var admin = await new AdminBillingService(db).ListAsync(1, 20, project.Id);
        Assert.Equal(3, admin.Total);
        Assert.All(admin.Items, row => Assert.True(row.Simulated));
        Assert.Empty(await db.PaymentTransactions.ToListAsync());
    }
}
