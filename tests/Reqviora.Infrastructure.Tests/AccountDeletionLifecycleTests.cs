using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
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
    public async Task Enabled_flag_with_policy_blocked_executor_never_leases_due_request()
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        await using var db = database.Open();
        var request = DueRequest();
        await AddAsync(db, request);

        var processor = Processor(db, enabled: true, new PolicyBlockedAccountDeletionExecutor());

        Assert.False(await processor.ProcessOneAsync(default));
        var stored = await db.PrivacyRequests.FindAsync(request.Id);
        Assert.Equal(PrivacyRequestState.Scheduled, stored!.State);
        Assert.Equal(0, stored.ExecutionAttempts);
        Assert.Null(stored.LeaseOwner);
        Assert.Null(stored.LastFailureCode);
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
    public async Task Two_workers_cannot_execute_the_same_live_lease()
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        Guid requestId;
        await using (var setup = database.Open())
        {
            var request = DueRequest();
            requestId = request.Id;
            await AddAsync(setup, request);
        }
        await using var firstDb = database.Open();
        await using var secondDb = database.Open();
        var executor = new CoordinatedExecutor();

        var first = Processor(firstDb, enabled: true, executor).ProcessOneAsync(default);
        await executor.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var second = await Processor(secondDb, enabled: true, executor).ProcessOneAsync(default);
        executor.Release.TrySetResult();

        Assert.True(await first);
        Assert.False(second);
        Assert.Equal(1, executor.Calls);
        await using var verify = database.Open();
        Assert.Equal(PrivacyRequestState.Completed,
            (await verify.PrivacyRequests.FindAsync(requestId))!.State);
    }

    [Fact]
    public async Task Cancellation_racing_a_worker_lease_loses_by_revision_and_does_not_duplicate_execution()
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        Guid requestId;
        await using (var setup = database.Open())
        {
            var request = DueRequest();
            requestId = request.Id;
            await AddAsync(setup, request);
        }
        await using var workerDb = database.Open();
        await using var cancellationDb = database.Open();
        var staleCancellation = await cancellationDb.PrivacyRequests.SingleAsync(x => x.Id == requestId);
        var executor = new CoordinatedExecutor();

        var worker = Processor(workerDb, enabled: true, executor).ProcessOneAsync(default);
        await executor.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        staleCancellation.State = PrivacyRequestState.Cancelled;
        staleCancellation.Slot = staleCancellation.Id;
        staleCancellation.Revision = Guid.NewGuid();

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => cancellationDb.SaveChangesAsync());
        executor.Release.TrySetResult();
        Assert.True(await worker);
        Assert.Equal(1, executor.Calls);
        await using var verify = database.Open();
        Assert.Equal(PrivacyRequestState.Completed,
            (await verify.PrivacyRequests.FindAsync(requestId))!.State);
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
    public async Task Retryable_failure_stops_after_the_configured_attempt_limit()
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        await using var db = database.Open();
        var request = DueRequest();
        request.ExecutionAttempts = 2;
        await AddAsync(db, request);
        var processor = Processor(db, enabled: true,
            new StubExecutor(AccountDeletionExecutionResult.Retry("storage_unavailable")));

        Assert.True(await processor.ProcessOneAsync(default));

        var stored = await db.PrivacyRequests.FindAsync(request.Id);
        Assert.Equal(PrivacyRequestState.Failed, stored!.State);
        Assert.Equal(request.Id, stored.Slot);
        Assert.Equal(3, stored.ExecutionAttempts);
        Assert.Equal("retry_exhausted", stored.LastFailureCode);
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
    public async Task Restarted_worker_waits_for_live_lease_then_recovers_it_after_expiry()
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        await using var db = database.Open();
        var request = DueRequest();
        request.State = PrivacyRequestState.Running;
        request.LeaseOwner = "stopped-worker";
        request.LeaseExpiresUnix = Now.AddMinutes(1).ToUnixTimeSeconds();
        await AddAsync(db, request);
        var clock = new MutableClock(Now);
        var executor = new StubExecutor(AccountDeletionExecutionResult.Completed());
        var processor = Processor(db, enabled: true, executor, clock);

        Assert.False(await processor.ProcessOneAsync(default));
        clock.Advance(TimeSpan.FromSeconds(61));
        Assert.True(await processor.ProcessOneAsync(default));

        Assert.Equal(1, executor.Calls);
        Assert.Equal(PrivacyRequestState.Completed,
            (await db.PrivacyRequests.FindAsync(request.Id))!.State);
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
        IAccountDeletionExecutor executor,
        TimeProvider? clock = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["Privacy:DeletionExecutionEnabled"] = enabled.ToString(),
            ["Privacy:DeletionLeaseSeconds"] = "60",
            ["Privacy:DeletionRetryMinutes"] = "5",
            ["Privacy:DeletionMaxAttempts"] = "3"
        };
        return new AccountDeletionProcessor(db, executor,
            new ConfigurationBuilder().AddInMemoryCollection(values).Build(), clock ?? new FixedClock(Now));
    }

    private sealed class StubExecutor(AccountDeletionExecutionResult result) : IAccountDeletionExecutor
    {
        public bool IsExecutionAvailable => true;
        public int Calls { get; private set; }
        public Task<AccountDeletionExecutionResult> ExecuteAsync(Guid requestId, Guid userId, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(result);
        }
    }

    private sealed class CoordinatedExecutor : IAccountDeletionExecutor
    {
        private int calls;
        public bool IsExecutionAvailable => true;
        public int Calls => calls;
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<AccountDeletionExecutionResult> ExecuteAsync(
            Guid requestId, Guid userId, CancellationToken ct)
        {
            Interlocked.Increment(ref calls);
            Entered.TrySetResult();
            await Release.Task.WaitAsync(ct);
            return AccountDeletionExecutionResult.Completed();
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset current = now;
        public override DateTimeOffset GetUtcNow() => current;
        public void Advance(TimeSpan value) => current = current.Add(value);
    }
}

public sealed class AccountDeletionNativeConcurrencyTests
{
    [NativeAccountDeletionDatabaseFact]
    public async Task Configured_native_providers_allow_only_one_worker_to_claim_a_due_request()
    {
        var providers = new List<string>();
        if (Environment.GetEnvironmentVariable("REQVIORA_TEST_POSTGRES") is not null) providers.Add("postgres");
        if (Environment.GetEnvironmentVariable("REQVIORA_TEST_SQLSERVER") is not null) providers.Add("sqlserver");
        foreach (var provider in providers)
            await VerifyProviderAsync(provider);
    }

    private static async Task VerifyProviderAsync(string provider)
    {
        await using var database = await PersistenceDatabase.CreateAsync(provider);
        var now = new DateTimeOffset(2026, 12, 5, 6, 0, 0, TimeSpan.Zero);
        var user = new User
        {
            Email = $"native-deletion-{provider}@example.test",
            NormalizedEmail = $"NATIVE-DELETION-{provider.ToUpperInvariant()}@EXAMPLE.TEST",
            DisplayName = "Native deletion fixture",
            PasswordHash = "fixture",
            EmailVerified = true
        };
        var request = new PrivacyRequest
        {
            UserId = user.Id,
            Kind = PrivacyRequestKind.Deletion,
            State = PrivacyRequestState.Scheduled,
            CreatedUnix = now.AddDays(-31).ToUnixTimeSeconds(),
            ChangedUnix = now.AddDays(-31).ToUnixTimeSeconds(),
            ExecuteAfterUnix = now.AddSeconds(-1).ToUnixTimeSeconds()
        };
        await using (var setup = database.Open())
        {
            setup.AddRange(user, request);
            await setup.SaveChangesAsync();
        }

        await using var firstDb = database.Open();
        await using var secondDb = database.Open();
        var executor = new NativeCountingExecutor();
        var results = await Task.WhenAll(
            Processor(firstDb, executor, now).ProcessOneAsync(default),
            Processor(secondDb, executor, now).ProcessOneAsync(default));

        Assert.Equal(1, results.Count(value => value));
        Assert.Equal(1, executor.Calls);
        await using var verify = database.Open();
        var stored = await verify.PrivacyRequests.SingleAsync(x => x.Id == request.Id);
        Assert.Equal(PrivacyRequestState.Completed, stored.State);
        Assert.Equal(1, stored.ExecutionAttempts);
    }

    private static AccountDeletionProcessor Processor(
        Reqviora.Infrastructure.Persistence.ReqvioraDbContext db,
        IAccountDeletionExecutor executor,
        DateTimeOffset now) => new(db, executor,
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Privacy:DeletionExecutionEnabled"] = "true",
            ["Privacy:DeletionLeaseSeconds"] = "60",
            ["Privacy:DeletionRetryMinutes"] = "5",
            ["Privacy:DeletionMaxAttempts"] = "3"
        }).Build(), new NativeFixedClock(now));

    private sealed class NativeCountingExecutor : IAccountDeletionExecutor
    {
        private int calls;
        public bool IsExecutionAvailable => true;
        public int Calls => calls;
        public Task<AccountDeletionExecutionResult> ExecuteAsync(Guid requestId, Guid userId, CancellationToken ct)
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(AccountDeletionExecutionResult.Completed());
        }
    }

    private sealed class NativeFixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}

public sealed class NativeAccountDeletionDatabaseFactAttribute : FactAttribute
{
    public NativeAccountDeletionDatabaseFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("REQVIORA_TEST_POSTGRES") is null &&
            Environment.GetEnvironmentVariable("REQVIORA_TEST_SQLSERVER") is null)
            Skip = "Native account-deletion concurrency requires a configured disposable database.";
    }
}
