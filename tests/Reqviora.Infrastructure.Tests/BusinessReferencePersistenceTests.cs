using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Xunit;

namespace Reqviora.Infrastructure.Tests;

public sealed class BusinessReferencePersistenceTests
{
    [NativeRegistrationDatabaseFact]
    public async Task Migration_backfills_existing_rows_and_protects_unique_references()
    {
        foreach (var provider in NativeRegistrationDatabaseFactAttribute.Providers())
        {
            var baseline = provider == "postgres" ? "20261126122434_AddPaymentRefundRequests"
                : "20261126122438_AddPaymentRefundRequests";
            await using var database = await PersistenceDatabase.CreateAsync(provider, baseline);
            await using var db = database.Open();
            var sqlServer = db.Database.IsSqlServer();
            var legacyId = Guid.NewGuid();
            var legacyEmail = "legacy-reference@example.test";
            var insert = sqlServer
                ? "INSERT INTO [Users] ([Id], [Email], [NormalizedEmail], [DisplayName], [PasswordHash], [CreatedAt]) VALUES ({0}, {1}, {2}, {3}, {4}, {5})"
                : """
                  INSERT INTO "Users" ("Id", "Email", "NormalizedEmail", "DisplayName", "PasswordHash", "CreatedAt")
                  VALUES ({0}, {1}, {2}, {3}, {4}, {5})
                  """;
            await db.Database.ExecuteSqlRawAsync(
                insert,
                legacyId, legacyEmail, legacyEmail.ToUpperInvariant(), "Legacy reference", "fixture", DateTimeOffset.UtcNow);

            await db.Database.MigrateAsync();
            var legacy = await db.Users.AsNoTracking().SingleAsync(user => user.Id == legacyId);
            Assert.Equal("USR-000001", legacy.ReferenceId);

            async Task<string?> CreateAsync(int ordinal)
            {
                await using var scope = database.Open();
                var email = $"reference-{ordinal}@example.test";
                var user = new User
                {
                    Email = email, NormalizedEmail = email.ToUpperInvariant(),
                    DisplayName = "Concurrent reference test", PasswordHash = "fixture"
                };
                scope.Users.Add(user);
                await scope.SaveChangesAsync();
                return user.ReferenceId;
            }

            var added = await Task.WhenAll(Enumerable.Range(1, 8).Select(CreateAsync));
            Assert.Equal(8, added.Distinct().Count());
            Assert.All(added, value =>
            {
                Assert.NotNull(value);
                Assert.Matches(@"^USR-[0-9]{6,}$", value);
                Assert.NotEqual(legacy.ReferenceId, value);
            });

            var project = new Project { OwnerId = legacyId, Name = "Reference project" };
            db.Projects.Add(project);
            await db.SaveChangesAsync();
            Assert.Equal("PRJ-000001", project.ReferenceId);

            await Assert.ThrowsAnyAsync<DbException>(() => db.Users.Where(user => user.Id == legacyId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(
                    user => EF.Property<long>(user, "ReferenceNumber"), 999L)));
            Assert.Equal("USR-000001", await db.Users.Where(user => user.Id == legacyId)
                .Select(user => user.ReferenceId).SingleAsync());
            db.Projects.Entry(project).Property(item => item.Name).CurrentValue = "Updated project";
            await db.SaveChangesAsync();
            Assert.Equal("PRJ-000001", project.ReferenceId);
        }
    }
}
