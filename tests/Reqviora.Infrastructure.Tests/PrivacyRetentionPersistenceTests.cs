using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Infrastructure.Tests;

public sealed class PrivacyRetentionPersistenceTests
{
    [Theory]
    [MemberData(nameof(PersistenceDatabase.Providers), MemberType = typeof(PersistenceDatabase))]
    public async Task Expiry_releases_only_the_generated_package_and_blocks_duplicate_active_requests(string provider)
    {
        await using var database = await PersistenceDatabase.CreateAsync(provider,
            provider == "sqlite" ? null : "RecordAiJobProviderUsage");
        await using var db = database.Open();
        var actor = new User { Email = "privacy-test@example.test", NormalizedEmail = "PRIVACY-TEST@EXAMPLE.TEST" };
        db.Add(actor);
        await db.SaveChangesAsync();
        if (provider != "sqlite") await db.Database.MigrateAsync();
        var request = new PrivacyRequest
        {
            UserId = actor.Id, Kind = PrivacyRequestKind.Export, State = PrivacyRequestState.Ready,
            CreatedUnix = 100, ChangedUnix = 100, ExpiresUnix = 200, Package = [1, 2]
        };
        var hold = new PrivacyRequest
        {
            UserId = actor.Id, Kind = PrivacyRequestKind.Deletion, State = PrivacyRequestState.ApprovedHold,
            CreatedUnix = 100, ChangedUnix = 120
        };
        db.AddRange(request, hold);
        await db.SaveChangesAsync();
        Assert.Equal(0, await PrivacyRetention.ExpirePackagesAsync(db, 199, default));
        await using (var competing = database.Open())
        {
            competing.PrivacyRequests.Add(new PrivacyRequest { UserId = actor.Id, Kind = PrivacyRequestKind.Export });
            await Assert.ThrowsAsync<DbUpdateException>(() => competing.SaveChangesAsync());
        }
        Assert.Equal(1, await PrivacyRetention.ExpirePackagesAsync(db, 200, default));
        Assert.Equal(0, await PrivacyRetention.ExpirePackagesAsync(db, 201, default));
        var purged = await db.PrivacyRequests.AsNoTracking().SingleAsync(x => x.Id == request.Id);
        Assert.Equal(request.Id, purged.Slot);
        Assert.Null(purged.Package);
        Assert.True(await db.Users.AnyAsync(x => x.Id == actor.Id && !x.IsDisabled));
        Assert.True(await db.PrivacyRequests.AnyAsync(x => x.Id == hold.Id && x.State == PrivacyRequestState.ApprovedHold));
    }
}
