using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Api.Features.AIUsage;

public sealed record UsageGroup(string Provider, string Operation, long Attempts, long SuccessfulHttpResponses,
    long Unresolved, long AttemptsWithReportedTotal, long? ReportedTotalTokens);

public sealed record UsageAttempt(Guid Id, Guid UserId, Guid ProjectId, Guid RequestId, Guid? JobId, string Provider,
    string Operation, string Outcome, int? HttpStatus, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt,
    int? InputTokens, int? OutputTokens, int? TotalTokens);

public sealed record UsageWindow(DateTimeOffset From, DateTimeOffset To, UsageGroup[] Groups);

public sealed class AiAttemptQueries(ReqvioraDbContext db, TimeProvider clock)
{
    public async Task<UsageWindow> SummaryAsync(Guid? project, int days, CancellationToken ct)
    {
        var to = clock.GetUtcNow();
        var from = to.AddDays(-days);
        var results = await Query(project, from.ToUnixTimeSeconds(), to.ToUnixTimeSeconds())
            .GroupBy(x => new { x.Provider, x.Operation })
            .Select(x => new
            {
                x.Key.Provider, x.Key.Operation, Count = x.LongCount(),
                Successful = x.LongCount(row => row.Outcome == "http_succeeded"),
                Unresolved = x.LongCount(row => row.Outcome == "started" || row.Outcome == "unknown"),
                Measured = x.LongCount(row => row.TotalTokens != null),
                Total = x.Sum(row => (long?)row.TotalTokens)
            }).ToArrayAsync(ct);
        return new(from, to, results.OrderBy(x => x.Provider).ThenBy(x => x.Operation)
            .Select(x => new UsageGroup(x.Provider, x.Operation, x.Count, x.Successful,
                x.Unresolved, x.Measured, x.Measured == 0 ? null : x.Total)).ToArray());
    }

    public async Task<UsageAttempt[]> ListAsync(Guid? project, int days, int offset, int limit, CancellationToken ct)
    {
        var to = clock.GetUtcNow();
        var rows = await Query(project, to.AddDays(-days).ToUnixTimeSeconds(), to.ToUnixTimeSeconds())
            .OrderByDescending(x => x.StartedUnix).ThenByDescending(x => x.Id)
            .Skip(offset).Take(limit).ToArrayAsync(ct);
        return rows.Select(x => new UsageAttempt(x.Id, x.UserId, x.ProjectId, x.RequestId, x.JobId, x.Provider,
            x.Operation, x.Outcome, x.HttpStatus, DateTimeOffset.FromUnixTimeSeconds(x.StartedUnix),
            x.FinishedUnix.HasValue ? DateTimeOffset.FromUnixTimeSeconds(x.FinishedUnix.Value) : null,
            x.InputTokens, x.OutputTokens, x.TotalTokens)).ToArray();
    }

    private IQueryable<AiUsageAttempt> Query(Guid? project, long from, long to)
    {
        var query = db.AiUsageAttempts.AsNoTracking().Where(x => x.StartedUnix >= from && x.StartedUnix <= to);
        return project.HasValue ? query.Where(x => x.ProjectId == project.Value) : query;
    }
}
