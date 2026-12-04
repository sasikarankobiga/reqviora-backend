using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Services;
using Xunit;

namespace Reqviora.Infrastructure.Tests;

public sealed class ProjectQuotaTests
{
    [Fact]
    public async Task First_two_owned_projects_are_free_and_third_requires_payment()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ReqvioraDbContext>().UseSqlite(connection).Options;
        await using var db = new ReqvioraDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var owner = new User { Email = "quota-owner@example.invalid", NormalizedEmail = "QUOTA-OWNER@EXAMPLE.INVALID",
            DisplayName = "Owner", PasswordHash = "fixture" };
        var other = new User { Email = "quota-other@example.invalid", NormalizedEmail = "QUOTA-OTHER@EXAMPLE.INVALID",
            DisplayName = "Other", PasswordHash = "fixture" };
        var time = DateTimeOffset.UtcNow;
        var first = new Project { OwnerId = owner.Id, Name = "First", CreatedAt = time };
        var second = new Project { OwnerId = owner.Id, Name = "Second", CreatedAt = time.AddSeconds(1) };
        var third = new Project { OwnerId = owner.Id, Name = "Third", CreatedAt = time.AddSeconds(2) };
        db.AddRange(owner, other, first, second, third);
        await db.SaveChangesAsync();
        var allowance = await ProjectQuota.ReadAllowanceAsync(db, owner.Id, default);
        Assert.Equal(3, allowance.ProjectCount);
        Assert.Equal(0, allowance.FreeProjectsRemaining);
        Assert.Equal(2, (await ProjectQuota.ReadAllowanceAsync(db, other.Id, default)).FreeProjectsRemaining);
        Assert.True((await ProjectQuota.ReadAccessAsync(db, first.Id, owner.Id, default))!.Free);
        Assert.True((await ProjectQuota.ReadAccessAsync(db, second.Id, owner.Id, default))!.Free);
        var locked = await ProjectQuota.ReadAccessAsync(db, third.Id, owner.Id, default);
        Assert.NotNull(locked);
        Assert.Equal(3, locked.ProjectNumber);
        Assert.True(locked.PaymentRequired);
        Assert.Null(await ProjectQuota.ReadAccessAsync(db, third.Id, other.Id, default));
    }
}
