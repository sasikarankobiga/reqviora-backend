using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Reqviora.Api.Configuration;
using Reqviora.Application.Features.AIOrchestration;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Api.Controllers;

[ApiController, Authorize(Policy = AuthorizationPolicies.Administrator), Route("api/admin/ai-jobs")]
public sealed class AdminAiJobsController(IAiQueueMonitoring monitoring) : ControllerBase
{
    [HttpGet]
    public Task<AdminAiJobPage> List([FromQuery, Range(1, 1_000_000)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 50, string? status = null, string? type = null,
        DateTimeOffset? from = null, DateTimeOffset? to = null, CancellationToken ct = default) =>
        monitoring.ListAsync(page, pageSize, status, type, from, to, ct);

    [HttpGet("{jobId:guid}")]
    public async Task<ActionResult<AdminAiJob>> Get(Guid jobId, CancellationToken ct)
    {
        var job = await monitoring.FindAsync(jobId, ct);
        return job is null ? NotFound() : Ok(job);
    }

    [HttpGet("{jobId:guid}/usage")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<AdminAiJobUsage>> Usage(Guid jobId, CancellationToken ct)
    {
        var usage = await monitoring.FindUsageAsync(jobId, ct);
        return usage is null ? NotFound() : Ok(usage);
    }

    [HttpGet("usage/summary")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<AdminAiUsageSummary[]> UsageSummary(CancellationToken ct) => monitoring.UsageSummaryAsync(ct);

    [HttpGet("summary")]
    [HttpGet("statistics")]
    public Task<AiQueueStatistics> Statistics(string? type, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) =>
        monitoring.StatisticsAsync(type, from, to, ct);

    [HttpGet("health")]
    public Task<AiQueueHealth> Health(CancellationToken ct) => monitoring.HealthAsync(ct);

    [HttpGet("capabilities")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public AdminAiCapabilities Capabilities([FromServices] IOptions<AiOptions> options,
        [FromServices] IOptions<StitchOptions> stitch)
    {
        var settings = options.Value;
        var configured = settings.UsesGemini
            ? GeminiAiService.IsConfigured(settings)
            : !string.IsNullOrWhiteSpace(settings.ApiKey) && !string.IsNullOrWhiteSpace(settings.Model);
        return new(
            new(settings.UsesGemini ? "gemini" : "openai_compatible",
                !settings.Enabled ? "disabled" : configured ? "configured" : "missing_configuration",
                ["durable_text_completion", "requirement_extraction", "document_summary", "blueprint_screen_suggestion",
                 "durable_builder_assist"]),
            new("stitch", stitch.Value.Configured ? "configured" : "unavailable",
                stitch.Value.Configured ? ["generate", "regenerate", "retrieve", "import_preview", "import"] : []));
    }
    [HttpGet("capabilities/stitch-probe")]
    [EnableRateLimiting("stitch")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<AiCapabilityProvider> ProbeStitch([FromServices] StitchDesignService stitch, CancellationToken ct)
    {
        if (!stitch.Configured) return new("stitch", "unavailable", []);
        try { return new("stitch", "reachable", await stitch.ProbeAsync(ct)); }
        catch (ExternalProviderException error)
        {
            return new("stitch", error.Code == "STITCH_HTTP_429" ? "rate_limited" : "unavailable", []);
        }
    }
}

public sealed record AiCapabilityProvider(string Provider, string Status, string[] SupportedOperations);
public sealed record AdminAiCapabilities(AiCapabilityProvider Completion, AiCapabilityProvider ScreenDesign);
