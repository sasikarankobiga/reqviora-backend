using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Repositories;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Infrastructure.Tests;

public sealed class AiJobPersistenceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);
    private const string PolicyText = "Synthetic external AI consent fixture.";
    private static readonly string PolicyTarget = JsonSerializer.Serialize(new[]
    {
        "external-ai", "fixture-v1", Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(PolicyText)))
    });

    [Fact]
    public async Task Enqueue_is_durable_idempotent_and_project_scoped()
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        await using var db = database.Open();
        var (owner, project) = await SeedProjectAsync(db);
        var service = Service(db, Now);

        var first = await service.EnqueueAsync(owner.Id, project.Id, "Generate requirements", "request-1");
        var replay = await service.EnqueueAsync(owner.Id, project.Id, "A different retry body", "request-1");

        Assert.True(first.Created);
        Assert.False(replay.Created);
        Assert.Equal(first.Job.Id, replay.Job.Id);
        Assert.Equal("pending", replay.Job.State);
        await using var restarted = database.Open();
        Assert.Equal("Generate requirements", (await restarted.AiJobs.FindAsync(first.Job.Id))!.Prompt);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            Service(db, Now).EnqueueAsync(Guid.NewGuid(), project.Id, "Denied", "request-2"));
    }

    [Fact]
    public async Task Lease_is_exclusive_and_an_expired_running_job_recovers_after_restart()
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        Guid jobId;
        await using (var seed = database.Open())
        {
            var (owner, project) = await SeedProjectAsync(seed);
            var job = NewJob(owner.Id, project.Id, "restart", maxAttempts: 3);
            job.State = AiJobState.Running;
            job.AttemptCount = 1;
            job.LeaseOwner = "stopped-worker";
            job.LeaseExpiresAtUnixTimeMilliseconds = Now.AddMinutes(-1).ToUnixTimeMilliseconds();
            seed.AiJobs.Add(job);
            await seed.SaveChangesAsync();
            jobId = job.Id;
        }

        await using var firstDb = database.Open();
        await using var secondDb = database.Open();
        var recovered = await new AiJobRepository(firstDb).TryLeaseNextAsync(
            "worker-b", Now, TimeSpan.FromSeconds(30));
        var duplicate = await new AiJobRepository(secondDb).TryLeaseNextAsync(
            "worker-c", Now, TimeSpan.FromSeconds(30));

        Assert.NotNull(recovered);
        Assert.Equal(jobId, recovered.Id);
        Assert.Equal(2, recovered.AttemptCount);
        Assert.Equal("worker-b", recovered.LeaseOwner);
        Assert.Null(duplicate);
    }

    [Fact]
    public async Task Failure_uses_bounded_backoff_and_the_last_attempt_is_terminal()
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        await using var db = database.Open();
        var (owner, project) = await SeedProjectAsync(db);
        var job = NewJob(owner.Id, project.Id, "retry", maxAttempts: 2);
        db.AiJobs.Add(job);
        await db.SaveChangesAsync();
        var repository = new AiJobRepository(db);

        var first = await repository.TryLeaseNextAsync("worker", Now, TimeSpan.FromSeconds(30));
        Assert.NotNull(first);
        Assert.Equal(AiJobFailureDisposition.Retrying, await repository.FailAsync(
            first.Id, "worker", "provider_error", "AI provider request failed.",
            Now, TimeSpan.FromSeconds(4)));
        var waiting = await repository.GetOwnedAsync(job.Id, owner.Id);
        Assert.Equal(AiJobState.Pending, waiting!.State);
        Assert.Equal(Now.AddSeconds(4).ToUnixTimeMilliseconds(), waiting.AvailableAtUnixTimeMilliseconds);
        Assert.Null(await repository.TryLeaseNextAsync("other", Now.AddSeconds(3), TimeSpan.FromSeconds(30)));

        var second = await repository.TryLeaseNextAsync("other", Now.AddSeconds(4), TimeSpan.FromSeconds(30));
        Assert.NotNull(second);
        Assert.Equal(2, second.AttemptCount);
        Assert.Equal(AiJobFailureDisposition.Failed, await repository.FailAsync(
            second.Id, "other", "provider_error", "AI provider request failed.",
            Now.AddSeconds(4), TimeSpan.FromSeconds(8)));
        var failed = await repository.GetOwnedAsync(job.Id, owner.Id);
        Assert.Equal(AiJobState.Failed, failed!.State);
        Assert.Equal("provider_error", failed.ErrorCode);
        Assert.Equal("AI provider request failed.", failed.ErrorMessage);
    }

    [Fact]
    public async Task Pending_and_running_jobs_support_persistent_cancellation()
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        await using var db = database.Open();
        var (owner, project) = await SeedProjectAsync(db);
        var pending = NewJob(owner.Id, project.Id, "pending");
        var running = NewJob(owner.Id, project.Id, "running");
        db.AiJobs.AddRange(pending, running);
        await db.SaveChangesAsync();
        var repository = new AiJobRepository(db);

        var cancelled = await repository.RequestCancellationAsync(pending.Id, owner.Id, Now);
        Assert.Equal(AiJobState.Cancelled, cancelled!.State);
        Assert.NotNull(cancelled.CompletedAt);

        var lease = await repository.TryLeaseNextAsync("worker", Now, TimeSpan.FromSeconds(30));
        Assert.Equal(running.Id, lease!.Id);
        var requested = await repository.RequestCancellationAsync(running.Id, owner.Id, Now.AddSeconds(1));
        Assert.Equal(AiJobState.Running, requested!.State);
        Assert.NotNull(requested.CancellationRequestedAt);
        Assert.True(await repository.CancelLeasedAsync(running.Id, "worker", Now.AddSeconds(2)));
        Assert.Equal(AiJobState.Cancelled, (await repository.GetOwnedAsync(running.Id, owner.Id))!.State);
    }

    [Fact]
    public async Task Worker_persists_success_and_timeout_retry_without_provider_details()
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        Guid successfulId;
        Guid timeoutId;
        Guid ownerId;
        await using (var seed = database.Open())
        {
            var (owner, project) = await SeedProjectAsync(seed);
            ownerId = owner.Id;
            var successful = NewJob(owner.Id, project.Id, "success");
            var timeout = NewJob(owner.Id, project.Id, "timeout");
            timeout.AvailableAtUnixTimeMilliseconds = Now.AddMinutes(1).ToUnixTimeMilliseconds();
            seed.AiJobs.AddRange(successful, timeout);
            await seed.SaveChangesAsync();
            successfulId = successful.Id;
            timeoutId = timeout.Id;
        }

        await using (var provider = Provider(database, new FakeAiService("generated")))
        {
            var worker = Worker(provider, Now);
            Assert.True(await worker.ProcessOneAsync(CancellationToken.None));
        }
        await using (var check = database.Open())
        {
            var completed = await new AiJobRepository(check).GetOwnedAsync(successfulId, ownerId);
            Assert.Equal(AiJobState.Completed, completed!.State);
            Assert.Equal("generated", completed.Result);
            var timeout = await check.AiJobs.FindAsync(timeoutId);
            timeout!.AvailableAtUnixTimeMilliseconds = Now.ToUnixTimeMilliseconds();
            await check.SaveChangesAsync();
        }

        await using (var provider = Provider(database, new FakeAiService(cancel: true)))
        {
            var worker = Worker(provider, Now);
            Assert.True(await worker.ProcessOneAsync(CancellationToken.None));
        }
        await using (var check = database.Open())
        {
            var retry = await new AiJobRepository(check).GetOwnedAsync(timeoutId, ownerId);
            Assert.Equal(AiJobState.Pending, retry!.State);
            Assert.Equal("timeout", retry.ErrorCode);
            Assert.Equal("AI processing timed out.", retry.ErrorMessage);
            Assert.DoesNotContain("provider", retry.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Gemini_worker_records_reported_usage_or_exhausts_only_the_transport_budget(bool quota)
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        await using var db = database.Open();
        var (owner, project) = await SeedProjectAsync(db);
        var job = NewJob(owner.Id, project.Id, "gemini-usage");
        db.AiJobs.Add(job);
        await db.SaveChangesAsync();
        using var handler = new GeminiUsageHandler(quota);
        using var http = new HttpClient(handler);
        await using var provider = Provider(database, new GeminiAiService(http, Options.Create(new AiOptions
        {
            Enabled = true, GeminiModel = "fixture", GeminiApiKey = "fixture",
            MaxAttempts = 2, BaseRetryMilliseconds = 10
        })));
        var worker = Worker(provider, Now);
        Assert.True(await worker.ProcessOneAsync(default));
        Assert.False(await worker.ProcessOneAsync(default));
        Assert.Equal(quota ? 2 : 1, handler.Calls);
        var stored = await db.AiJobs.AsNoTracking().SingleAsync(x => x.Id == job.Id);
        Assert.Equal("gemini", stored.CompletionProvider);
        Assert.Equal(quota ? AiJobState.Failed : AiJobState.Completed, stored.State);
        Assert.Equal(quota ? null : (int?)12, stored.InputTokens);
        Assert.Null(stored.OutputTokens);
        Assert.Equal(quota ? null : (int?)20, stored.TotalTokens);
        Assert.Equal(1, stored.AttemptCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Builder_suggestions_are_validated_before_durable_completion(bool valid)
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        await using var seed = database.Open();
        var (owner, project) = await SeedProjectAsync(seed);
        var job = NewJob(owner.Id, project.Id, "builder-assist");
        job.Prompt = Reqviora.Application.Features.AIOrchestration.BuilderAssistContract.JobPrefix + "Library";
        job.MaxAttempts = 1;
        seed.AiJobs.Add(job);
        await seed.SaveChangesAsync();
        var output = valid
            ? """{"schemaVersion":"1.0","audiences":["Readers"],"roles":[],"features":[],"screens":["Home","Search"],"navigation":[{"from":"Home","to":"Search","trigger":"Search button"}],"nextSteps":[]}"""
            : """{"schemaVersion":"1.0","audiences":[],"roles":[],"features":[],"screens":[],"navigation":[],"nextSteps":[],"approved":true}""";
        await using var provider = Provider(database, new FakeAiService(output));
        Assert.True(await Worker(provider, Now).ProcessOneAsync(default));
        await using var check = database.Open();
        var result = await new AiJobRepository(check).GetOwnedAsync(job.Id, owner.Id);
        Assert.Equal(valid ? AiJobState.Completed : AiJobState.Failed, result!.State);
        Assert.Equal(valid ? output : null, result.Result);
    }

    [Fact]
    public async Task Worker_honors_cancellation_that_arrives_with_the_provider_result()
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        Guid jobId;
        Guid ownerId;
        await using (var seed = database.Open())
        {
            var (owner, project) = await SeedProjectAsync(seed);
            ownerId = owner.Id;
            var job = NewJob(owner.Id, project.Id, "completion-race");
            seed.AiJobs.Add(job);
            await seed.SaveChangesAsync();
            jobId = job.Id;
        }

        var ai = new CallbackAiService(async () =>
        {
            await using var cancellationDb = database.Open();
            await new AiJobRepository(cancellationDb).RequestCancellationAsync(jobId, ownerId, Now);
        });
        await using (var provider = Provider(database, ai))
            Assert.True(await Worker(provider, Now).ProcessOneAsync(CancellationToken.None));

        await using var check = database.Open();
        var cancelled = await new AiJobRepository(check).GetOwnedAsync(jobId, ownerId);
        Assert.Equal(AiJobState.Cancelled, cancelled!.State);
        Assert.Null(cancelled.Result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Revoked_editor_cannot_read_cancel_or_persist_a_queued_result(bool revokeDuringCall)
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        await using var db = database.Open();
        var (_, project) = await SeedProjectAsync(db);
        var (editor, _) = await SeedProjectAsync(db);
        db.ProjectMembers.Add(new ProjectMember
        {
            ProjectId = project.Id, UserId = editor.Id, Role = ProjectMemberRoles.Editor
        });
        await db.SaveChangesAsync();
        var job = (await Service(db, Now).EnqueueAsync(editor.Id, project.Id, "Synthetic", "revoked")).Job;

        async Task RevokeAsync()
        {
            await using var scope = database.Open();
            await scope.ProjectMembers.Where(member => member.ProjectId == project.Id && member.UserId == editor.Id)
                .ExecuteDeleteAsync();
        }

        var providerCalls = 0;
        var ai = new CallbackAiService(async () =>
        {
            providerCalls++;
            await RevokeAsync();
        });
        if (!revokeDuringCall)
            await RevokeAsync();

        await using (var provider = Provider(database, ai))
            Assert.True(await Worker(provider, Now).ProcessOneAsync(CancellationToken.None));

        Assert.Equal(revokeDuringCall ? 1 : 0, providerCalls);
        Assert.Null(await Service(db, Now).GetAsync(job.Id, editor.Id));
        Assert.Null(await Service(db, Now).CancelAsync(job.Id, editor.Id));
        var stored = await db.AiJobs.AsNoTracking().SingleAsync(item => item.Id == job.Id);
        Assert.Equal(AiJobState.Cancelled, stored.State);
        Assert.Null(stored.Result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Withdrawn_policy_cancels_job_without_persisting_provider_result(bool withdrawDuringCall)
    {
        await using var database = await PersistenceDatabase.CreateAsync("sqlite");
        await using var db = database.Open();
        var (owner, project) = await SeedProjectAsync(db);
        var job = NewJob(owner.Id, project.Id, "consent-withdrawal");
        db.AiJobs.Add(job);
        await db.SaveChangesAsync();

        async Task WithdrawAsync()
        {
            await using var scope = database.Open();
            scope.AccountActionTokens.Add(PolicyDecision(owner.Id, false));
            await scope.SaveChangesAsync();
        }

        var calls = 0;
        if (!withdrawDuringCall) await WithdrawAsync();
        var ai = new CallbackAiService(async () =>
        {
            calls++;
            await WithdrawAsync();
        });
        await using (var provider = Provider(database, ai))
            Assert.True(await Worker(provider, Now).ProcessOneAsync(default));

        Assert.Equal(withdrawDuringCall ? 1 : 0, calls);
        var stored = await db.AiJobs.AsNoTracking().SingleAsync(item => item.Id == job.Id);
        Assert.Equal(AiJobState.Cancelled, stored.State);
        Assert.Null(stored.Result);
    }

    private static AccountActionToken PolicyDecision(Guid ownerId, bool accepted) => new()
    {
        UserId = ownerId,
        Purpose = accepted ? AccountActionPurpose.PolicyAcceptance : AccountActionPurpose.ConsentWithdrawal,
        TargetValue = PolicyTarget,
        TokenHash = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)),
        CreatedAt = accepted ? Now.AddMinutes(-1) : Now,
        ConsumedAt = accepted ? Now.AddMinutes(-1) : Now,
        ExpiresAt = accepted ? Now.AddMinutes(-1) : Now
    };

    private static PersistentAiJobService Service(ReqvioraDbContext db, DateTimeOffset now) => new(
        new AiJobRepository(db),
        db,
        Options.Create(new AiOptions { TimeoutSeconds = 120 }),
        Options.Create(new AiJobOptions()),
        new FixedClock(now));

    private static ServiceProvider Provider(PersistenceDatabase database, IAIService ai)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => database.Open());
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Policies:external-ai:Published"] = "true",
                ["Policies:external-ai:Version"] = "fixture-v1",
                ["Policies:external-ai:Text"] = PolicyText
            }).Build());
        services.AddScoped<IAiJobRepository, AiJobRepository>();
        services.AddSingleton(ai);
        return services.BuildServiceProvider();
    }

    private static AiJobWorker Worker(ServiceProvider provider, DateTimeOffset now) => new(
        provider.GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new AiJobOptions
        {
            LeaseSeconds = 30,
            BaseRetrySeconds = 2,
            MaxRetrySeconds = 8
        }),
        new FixedClock(now),
        NullLogger<AiJobWorker>.Instance);

    private static AiJob NewJob(Guid ownerId, Guid projectId, string key, int maxAttempts = 3) => new()
    {
        OwnerId = ownerId,
        ProjectId = projectId,
        Prompt = key,
        IdempotencyKey = key,
        MaxAttempts = maxAttempts,
        TimeoutSeconds = 10,
        AvailableAtUnixTimeMilliseconds = Now.ToUnixTimeMilliseconds(),
        CreatedAt = Now
    };

    private static async Task<(User Owner, Project Project)> SeedProjectAsync(ReqvioraDbContext db)
    {
        var owner = new User
        {
            Email = $"{Guid.NewGuid():N}@example.test",
            NormalizedEmail = $"{Guid.NewGuid():N}@EXAMPLE.TEST",
            DisplayName = "AI job owner",
            PasswordHash = "not-used"
        };
        var project = new Project { OwnerId = owner.Id, Name = "AI project", PrimaryPlatform = "web" };
        db.AddRange(owner, project, PolicyDecision(owner.Id, true));
        await db.SaveChangesAsync();
        return (owner, project);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeAiService(string result = "", bool cancel = false) : IAIService
    {
        public Task<string> CompleteAsync(string prompt, CancellationToken cancellationToken = default) =>
            cancel ? Task.FromCanceled<string>(new CancellationToken(canceled: true)) : Task.FromResult(result);
    }

    private sealed class GeminiUsageHandler(bool quota) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(quota ? new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests) :
                new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent("""
                        {"candidates":[{"finishReason":"STOP","content":{"parts":[{"text":"done"}]}}],
                         "usageMetadata":{"promptTokenCount":12,"candidatesTokenCount":-2,"totalTokenCount":20}}
                        """, Encoding.UTF8, "application/json")
                });
        }
    }

    private sealed class CallbackAiService(Func<Task> callback) : IAIService
    {
        public async Task<string> CompleteAsync(string prompt, CancellationToken cancellationToken = default)
        {
            await callback();
            return "must-not-be-persisted";
        }
    }
}
