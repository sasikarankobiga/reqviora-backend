using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Xunit;

namespace Reqviora.Infrastructure.Tests;

public sealed class ClosureMigrationTests
{
    [NativeRegistrationDatabaseFact]
    public async Task Upgrade_from_the_previous_release_preserves_existing_user_project_and_payment()
    {
        foreach (var provider in PersistenceDatabase.Providers().Select(x => (string)x[0]).Where(x => x != "sqlite"))
        {
            await using var database = await PersistenceDatabase.CreateAsync(provider, "AddPrivacyUsageAndRateWindows");
            await using var db = database.Open();
            var account = new User { Email = "migration-closure@example.test", NormalizedEmail = "MIGRATION-CLOSURE@EXAMPLE.TEST" };
            var project = new Project { OwnerId = account.Id, Name = "Existing project", PrimaryPlatform = "web" };
            var payment = new PaymentOrder { OrderNumber = "REQ-CLOSURE-FIXTURE", ProjectId = project.Id,
                RequestedBy = account.Id, AmountMinor = 1234, Status = PaymentStatuses.Succeeded };
            db.AddRange(account, project, payment);
            await db.SaveChangesAsync();
            await db.Database.MigrateAsync();
            db.ChangeTracker.Clear();
            Assert.Equal(account.Id, (await db.Users.SingleAsync(x => x.Id == account.Id)).Id);
            Assert.Equal(account.Id, (await db.Projects.SingleAsync(x => x.Id == project.Id)).OwnerId);
            var saved = await db.PaymentOrders.SingleAsync(x => x.Id == payment.Id);
            Assert.Equal(project.Id, saved.ProjectId);
            Assert.Equal(account.Id, saved.RequestedBy);
            Assert.Equal(payment.OrderNumber, saved.OrderNumber);
            Assert.Equal(payment.AmountMinor, saved.AmountMinor);
            Assert.Empty(await db.StorageOrphanObservations.ToArrayAsync());
        }
    }
}
