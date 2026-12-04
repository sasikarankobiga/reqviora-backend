using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Infrastructure.Tests;

public sealed class AccountTokenRetentionTests
{
    [Theory]
    [MemberData(nameof(PersistenceDatabase.Providers), MemberType = typeof(PersistenceDatabase))]
    public async Task Expired_credential_cleanup_preserves_policy_history(string provider)
    {
        await using var sqlite = new SqliteConnection("Data Source=:memory:");
        await using var database = provider == "sqlite" ? null : await PersistenceDatabase.CreateAsync(provider);
        if (database is null) await sqlite.OpenAsync();
        await using var db = database?.Open() ?? new SqliteRetentionContext(
            new DbContextOptionsBuilder<SqliteRetentionContext>().UseSqlite(sqlite).Options);
        if (database is null) await db.Database.EnsureCreatedAsync();
        var user = new User { Email = "fixture@example.test", NormalizedEmail = "FIXTURE@EXAMPLE.TEST" };
        db.Users.Add(user);
        var now = DateTimeOffset.UtcNow;
        foreach (var purpose in new[] { AccountActionPurpose.PasswordReset, AccountActionPurpose.EmailVerification,
                     AccountActionPurpose.PolicyAcceptance, AccountActionPurpose.ConsentWithdrawal })
        {
            var recordedAt = purpose == AccountActionPurpose.EmailVerification ? now : now.AddDays(-3);
            db.AccountActionTokens.Add(new AccountActionToken
            {
                UserId = user.Id, Purpose = purpose, TokenHash = Guid.NewGuid().ToString("N"),
                CreatedAt = recordedAt, ExpiresAt = recordedAt, ConsumedAt = recordedAt
            });
        }
        await db.SaveChangesAsync();

        var removed = await RetentionWorker.RemoveExpiredAuthenticationTokensAsync(db, now.AddDays(-1), default);
        Assert.Equal(1, removed);
        var remaining = await db.AccountActionTokens.AsNoTracking().Select(x => x.Purpose).ToArrayAsync();
        Assert.Equal(new[] { AccountActionPurpose.EmailVerification, AccountActionPurpose.PolicyAcceptance,
            AccountActionPurpose.ConsentWithdrawal }, remaining.Order());
    }

    // SQLite is a fixture database. Convert this timestamp to an orderable value
    // so that the ordinary relational cleanup query is exercised locally as well.
    private sealed class SqliteRetentionContext(DbContextOptions<SqliteRetentionContext> options)
        : ReqvioraDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<AccountActionToken>().Property(x => x.ExpiresAt)
                .HasConversion<DateTimeOffsetToBinaryConverter>();
        }
    }
}
