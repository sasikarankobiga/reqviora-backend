using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Reqviora.Api.Configuration;
using Reqviora.Api.Features.AIUsage;
using Reqviora.Api.Features.ProjectWorkflow;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Api.Controllers;

[ApiController, Authorize(Policy = AuthorizationPolicies.Administrator), Route("api/admin/ai-usage")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminAiUsageController(AiAttemptQueries usage) : ControllerBase
{
    [HttpGet("summary")]
    public Task<UsageWindow> Summary(Guid? projectId, [FromQuery, Range(1, 90)] int days = 30,
        CancellationToken ct = default) => usage.SummaryAsync(projectId, days, ct);

    [HttpGet("attempts")]
    public Task<UsageAttempt[]> Attempts(Guid? projectId, [FromQuery, Range(1, 90)] int days = 30,
        [FromQuery, Range(0, 100_000)] int offset = 0, [FromQuery, Range(1, 100)] int limit = 50,
        CancellationToken ct = default) => usage.ListAsync(projectId, days, offset, limit, ct);
}

[ApiController, Authorize, Route("api/projects/{projectId:guid}/ai-usage")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ProjectAiUsageController(ReqvioraDbContext db, AiAttemptQueries usage,
    IConfiguration configuration) : ControllerBase
{
    public sealed record QuotaContract(string Partition, int WindowSeconds, int ApiRequests, int AiSubmissions,
        int StitchRequests, string RateLimitMode, long? ProjectTokenLimit, long? RemainingProjectTokens);

    [HttpGet]
    public async Task<UsageWindow> Summary(Guid projectId, [FromQuery, Range(1, 90)] int days = 30,
        CancellationToken ct = default)
    {
        await RequireOwnerAsync(projectId, ct);
        return await usage.SummaryAsync(projectId, days, ct);
    }

    [HttpGet("quota")]
    public async Task<QuotaContract> Quota(Guid projectId, CancellationToken ct)
    {
        await RequireOwnerAsync(projectId, ct);
        return new("account", 60, 120, configuration.GetValue("RateLimiting:AiRequestsPerMinute", 10),
            configuration.GetValue("RateLimiting:StitchRequestsPerMinute", 6),
            configuration.GetValue("RateLimiting:Mode", "Local"), null, null);
    }

    private Task RequireOwnerAsync(Guid projectId, CancellationToken ct) =>
        ProjectApiAccess.RequireOwnerAsync(db, projectId, ProjectApiAccess.RequireUserId(User), ct);
}
