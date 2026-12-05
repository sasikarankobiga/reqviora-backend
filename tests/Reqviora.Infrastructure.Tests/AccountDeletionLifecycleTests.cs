using Microsoft.Extensions.Configuration;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Infrastructure.Tests;

public sealed class AccountDeletionLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 6, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Disabled_execution_never_leases_due_request()
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        await using var db = database.Open();
        var request = DueRequest();
        await AddAsync(db, request);

        var processor = Processor(db, enabled: false, new StubExecutor(AccountDeletionExecutionResult.Completed()));

        Assert.False(await processor.ProcessOneAsync(default));
        var stored = await db.PrivacyRequests.FindAsync(request.Id);
        Assert.Equal(PrivacyRequestState.Scheduled, stored!.State);
        Assert.Equal(0, stored.ExecutionAttempts);
    }

    [Fact]
    public async Task Successful_execution_is_completed_once()
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        await using var db = database.Open();
        var request = DueRequest();
        await AddAsync(db, request);
        var executor = new StubExecutor(AccountDeletionExecutionResult.Completed());
        var processor = Processor(db, enabled: true, executor);

        Assert.True(await processor.ProcessOneAsync(default));
        Assert.False(await processor.ProcessOneAsync(default));

        var stored = await db.PrivacyRequests.FindAsync(request.Id);
        Assert.Equal(PrivacyRequestState.Completed, stored!.State);
        Assert.Equal(request.Id, stored.Slot);
        Assert.Equal(1, stored.ExecutionAttempts);
        Assert.Equal(1, executor.Calls);
        Assert.NotNull(stored.CompletedUnix);
    }

    [Fact]
    public async Task Retryable_failure_is_rescheduled_with_sanitized_code()
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        await using var db = database.Open();
        var request = DueRequest();
        await AddAsync(db, request);
        var processor = Processor(db, enabled: true,
            new StubExecutor(AccountDeletionExecutionResult.Retry("storage_unavailable")));

        Assert.True(await processor.ProcessOneAsync(default));

        var stored = await db.PrivacyRequests.FindAsync(request.Id);
        Assert.Equal(PrivacyRequestState.Scheduled, stored!.State);
        Assert.Equal("storage_unavailable", stored.LastFailureCode);
        Assert.Equal(Now.AddMinutes(5).ToUnixTimeSeconds(), stored.ExecuteAfterUnix);
        Assert.Null(stored.LeaseOwner);
    }

    [Fact]
    public async Task Expired_lease_is_recovered_but_live_lease_is_not_stolen()
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        await using var db = database.Open();
        var expired = DueRequest();
        expired.State = PrivacyRequestState.Running;
        expired.LeaseOwner = "dead-worker";
        expired.LeaseExpiresUnix = Now.AddSeconds(-1).ToUnixTimeSeconds();
        var live = DueRequest();
        live.State = PrivacyRequestState.Running;
        live.LeaseOwner = "live-worker";
        live.LeaseExpiresUnix = Now.AddMinutes(1).ToUnixTimeSeconds();
        await AddAsync(db, expired, live);
        var executor = new StubExecutor(AccountDeletionExecutionResult.Completed());

        Assert.True(await Processor(db, enabled: true, executor).ProcessOneAsync(default));
        Assert.Equal(PrivacyRequestState.Completed, (await db.PrivacyRequests.FindAsync(expired.Id))!.State);
        Assert.Equal(PrivacyRequestState.Running, (await db.PrivacyRequests.FindAsync(live.Id))!.State);
        Assert.Equal(1, executor.Calls);
    }

    [Fact]
    public async Task Permanent_policy_block_fails_without_retry_or_exception_details()
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        await using var db = database.Open();
        var request = DueRequest();
        await AddAsync(db, request);
        var processor = Processor(db, enabled: true,
            new StubExecutor(AccountDeletionExecutionResult.Blocked("policy_not_approved")));

        Assert.True(await processor.ProcessOneAsync(default));

        var stored = await db.PrivacyRequests.FindAsync(request.Id);
        Assert.Equal(PrivacyRequestState.Failed, stored!.State);
        Assert.Equal(request.Id, stored.Slot);
        Assert.Equal("policy_not_approved", stored.LastFailureCode);
        Assert.Null(stored.LeaseOwner);
    }

    private static PrivacyRequest DueRequest() => new()
    {
        UserId = Guid.NewGuid(),
        Kind = PrivacyRequestKind.Deletion,
        State = PrivacyRequestState.Scheduled,
        CreatedUnix = Now.AddDays(-31).ToUnixTimeSeconds(),
        ChangedUnix = Now.AddDays(-31).ToUnixTimeSeconds(),
        ExecuteAfterUnix = Now.AddSeconds(-1).ToUnixTimeSeconds()
    };

    private static async Task AddAsync(
        Reqviora.Infrastructure.Persistence.ReqvioraDbContext db,
        params PrivacyRequest[] requests)
    {
        foreach (var request in requests)
        {
            var email = $"deletion-{request.Id:N}@example.test";
            var user = new User
            {
                Email = email,
                NormalizedEmail = email.ToUpperInvariant(),
                DisplayName = "Deletion Fixture",
                PasswordHash = "fixture",
                EmailVerified = true
            };
            request.UserId = user.Id;
            db.Users.Add(user);
            db.PrivacyRequests.Add(request);
        }
        await db.SaveChangesAsync();
    }

    private static AccountDeletionProcessor Processor(
        Reqviora.Infrastructure.Persistence.ReqvioraDbContext db,
        bool enabled,
        IAccountDeletionExecutor executor)
    {
        var values = new Dictionary<string, string?>
        {
            ["Privacy:DeletionExecutionEnabled"] = enabled.ToString(),
            ["Privacy:DeletionLeaseSeconds"] = "60",
            ["Privacy:DeletionRetryMinutes"] = "5"
        };
        return new AccountDeletionProcessor(db, executor,
            new ConfigurationBuilder().AddInMemoryCollection(values).Build(), new FixedClock(Now));
    }

    private sealed class StubExecutor(AccountDeletionExecutionResult result) : IAccountDeletionExecutor
    {
        public int Calls { get; private set; }
        public Task<AccountDeletionExecutionResult> ExecuteAsync(Guid requestId, Guid userId, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(result);
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
