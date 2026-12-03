using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Application.Features.AIOrchestration;
using Reqviora.Infrastructure.Services;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Api.Features.Authentication;
using Reqviora.Api.Features.ProjectWorkflow;

namespace Reqviora.Api.Controllers;

[ApiController, Authorize, Route("api/ai/jobs")]
public sealed class AIJobsController(IAIJobQueue jobs, IOptions<AiOptions> options,
    ReqvioraDbContext db, IConfiguration config) : ControllerBase
{
    private const string BuilderKeyPrefix = "builder-assist/";
    public sealed record CreateAiJob(
        Guid ProjectId,
        [Required, StringLength(100_000, MinimumLength = 1)] string Prompt);

    public sealed record CreateBuilderAssistJob(Guid ProjectId,
        [Required, StringLength(20_000, MinimumLength = 1)] string Context, bool ConsentGranted);

    [HttpPost("builder-assist")]
    [EnableRateLimiting("ai-submit")]
    public Task<IActionResult> CreateBuilderAssist(CreateBuilderAssistJob request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken cancellationToken)
    {
        if (!request.ConsentGranted || string.IsNullOrWhiteSpace(request.Context))
            return Task.FromResult<IActionResult>(BadRequest("Builder context and AI processing consent are required."));
        if (string.IsNullOrWhiteSpace(idempotencyKey) ||
            idempotencyKey.Trim().Length > 128 - BuilderKeyPrefix.Length)
            return Task.FromResult<IActionResult>(BadRequest("A valid builder Idempotency-Key is required."));
        return EnqueueAsync(request.ProjectId, BuilderAssistContract.JobPrefix + request.Context,
            BuilderKeyPrefix + idempotencyKey.Trim(), cancellationToken);
    }

    [HttpPost]
    [EnableRateLimiting("ai-submit")]
    public async Task<IActionResult> Create(
        CreateAiJob request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (request.Prompt.TrimStart().StartsWith(BuilderAssistContract.JobPrefix.TrimEnd(), StringComparison.Ordinal))
            return BadRequest("This prompt prefix is reserved.");
        if (idempotencyKey?.TrimStart().StartsWith(BuilderKeyPrefix, StringComparison.OrdinalIgnoreCase) == true)
            return BadRequest("This Idempotency-Key prefix is reserved.");
        return await EnqueueAsync(request.ProjectId, request.Prompt, idempotencyKey, cancellationToken);
    }

    private async Task<IActionResult> EnqueueAsync(Guid projectId, string prompt, string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled)
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "AI provider approval is pending.");
        if (!UserId(out var ownerId)) return Unauthorized();
        if (projectId == Guid.Empty || string.IsNullOrWhiteSpace(idempotencyKey))
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                [projectId == Guid.Empty ? "projectId" : "Idempotency-Key"] =
                    [projectId == Guid.Empty
                        ? "A project is required."
                        : "The Idempotency-Key header is required."]
            }));
        await ProjectApiAccess.RequireWriteAsync(db, projectId, ownerId, cancellationToken);
        if (!await ExternalAiConsent.HasCurrentAsync(db, config, ownerId, cancellationToken))
            return Problem(statusCode: 403, title: "Current external AI policy acceptance is required.");
        var result = await jobs.EnqueueAsync(
            ownerId, projectId, prompt, idempotencyKey, cancellationToken);
        return AcceptedAtAction(nameof(Get), new { id = result.Job.Id }, new
        {
            id = result.Job.Id,
            state = result.Job.State,
            referenceId = result.Job.ReferenceId,
            created = result.Created
        });
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled)
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "AI provider approval is pending.");
        if (!UserId(out var ownerId)) return Unauthorized();
        return await jobs.GetAsync(id, ownerId, cancellationToken) is { } job ? Ok(job) : NotFound();
    }

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled)
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "AI provider approval is pending.");
        if (!UserId(out var ownerId)) return Unauthorized();
        return await jobs.CancelAsync(id, ownerId, cancellationToken) is { } job
            ? AcceptedAtAction(nameof(Get), new { id }, job)
            : NotFound();
    }

    private bool UserId(out Guid id) => Guid.TryParse(
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out id);
}
