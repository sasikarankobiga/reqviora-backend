using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Services;

public sealed record AiUsageContext(Guid UserId, Guid ProjectId, Guid RequestId, string Operation, Guid? JobId = null)
{
    private static readonly AsyncLocal<AiUsageContext?> Scope = new();
    internal static AiUsageContext? Current => Scope.Value;

    public IDisposable Enter()
    {
        var previous = Scope.Value;
        Scope.Value = this;
        return new Restore(previous);
    }

    private sealed class Restore(AiUsageContext? previous) : IDisposable
    {
        public void Dispose() => Scope.Value = previous;
    }
}

public sealed class AiUsageRecorder(IServiceScopeFactory scopes, TimeProvider clock, ILogger<AiUsageRecorder> logger)
{
    public async Task<Attempt?> StartAsync(string provider, CancellationToken ct)
    {
        if (AiUsageContext.Current is not { } context) return null;
        var record = new AiUsageAttempt
        {
            UserId = context.UserId, ProjectId = context.ProjectId, RequestId = context.RequestId,
            JobId = context.JobId, Operation = context.Operation, Provider = provider,
            StartedUnix = clock.GetUtcNow().ToUnixTimeSeconds()
        };
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
        db.AiUsageAttempts.Add(record);
        await db.SaveChangesAsync(ct);
        return new Attempt(this, record.Id);
    }

    public sealed class Attempt(AiUsageRecorder owner, Guid id) : IAsyncDisposable
    {
        private int _disposed;
        public int? HttpStatus { get; set; }
        public AiTokenUsage? Tokens { get; set; }
        public bool BodyRead { get; set; }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            await owner.FinishAsync(id, HttpStatus, Tokens, BodyRead);
        }
    }

    private async Task FinishAsync(Guid id, int? status, AiTokenUsage? tokens, bool bodyRead)
    {
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
            var finished = clock.GetUtcNow().ToUnixTimeSeconds();
            var outcome = status is null ? "unknown" : status is < 200 or >= 300 ? "http_error" :
                bodyRead ? "http_succeeded" : "unreadable";
            var input = tokens?.InputTokens;
            var output = tokens?.OutputTokens;
            var total = tokens?.TotalTokens;
            await db.AiUsageAttempts.Where(x => x.Id == id && x.FinishedUnix == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.FinishedUnix, finished)
                    .SetProperty(x => x.Outcome, outcome).SetProperty(x => x.HttpStatus, status)
                    .SetProperty(x => x.InputTokens, input).SetProperty(x => x.OutputTokens, output)
                    .SetProperty(x => x.TotalTokens, total), deadline.Token);
        }
        catch (Exception ex) when (ex is DbUpdateException or System.Data.Common.DbException or
                                   Microsoft.EntityFrameworkCore.Storage.RetryLimitExceededException or OperationCanceledException)
        {
            // Leave the durable "started" record visible. A write failure after dispatch
            // must not trigger a duplicate billable request.
            logger.LogWarning("AI attempt {AttemptId} could not be finalized.", id);
        }
    }
}
