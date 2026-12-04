using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Reqviora.Api.Features.ProjectWorkflow;
using Reqviora.Api.Features.Authentication;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Api.Controllers;

[ApiController, Authorize, EnableRateLimiting("stitch")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/projects/{projectId:guid}/stitch/designs")]
public sealed class StitchDesignsController(ReqvioraDbContext db, StitchDesignService designs,
    ProjectDraftService drafts, IConfiguration config) : ControllerBase
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    public sealed record StitchDesignGenerateRequest([Required, StringLength(8000)] string Prompt,
        string DeviceType, bool ConsentGranted);
    public sealed record RegenerateRequest([Required, StringLength(2048)] string DesignRef,
        [Required, StringLength(8000)] string Prompt, string DeviceType, bool ConsentGranted);
    public sealed record DesignRequest([Required, StringLength(2048)] string DesignRef);
    public sealed record ImportRequest([Required, StringLength(2048)] string DesignRef, Guid ExpectedConcurrencyToken);

    [HttpPost("generate")]
    public Task<ActionResult<StitchScreen[]>> Generate(Guid projectId, StitchDesignGenerateRequest request, CancellationToken ct) =>
        UseAsync(projectId,
            token => designs.GenerateAsync(projectId, request.Prompt, request.DeviceType, token), ct,
            () => Validate(request.Prompt, request.DeviceType, request.ConsentGranted));

    [HttpPost("regenerate")]
    public Task<ActionResult<StitchScreen[]>> Regenerate(Guid projectId, RegenerateRequest request, CancellationToken ct) =>
        UseAsync(projectId,
            token => designs.RegenerateAsync(projectId, request.DesignRef, request.Prompt, request.DeviceType, token), ct,
            () => Validate(request.Prompt, request.DeviceType, request.ConsentGranted));

    [HttpPost("retrieve")]
    public Task<ActionResult<StitchScreen>> Retrieve(Guid projectId, DesignRequest request, CancellationToken ct) =>
        UseAsync(projectId, token => designs.RetrieveAsync(projectId, request.DesignRef, token), ct);

    [HttpPost("import-preview")]
    public Task<ActionResult<StitchStudioScreen>> ImportPreview(Guid projectId, DesignRequest request, CancellationToken ct) =>
        UseAsync(projectId, token => designs.ImportAsync(projectId, request.DesignRef, token), ct);

    [HttpPost("import")]
    public Task<ActionResult<ProjectDraftResponse>> Import(Guid projectId, ImportRequest request, CancellationToken ct) =>
        UseAsync(projectId, async token =>
        {
            if (request.ExpectedConcurrencyToken == Guid.Empty)
                throw new ArgumentException("A current draft token is required.");
            var userId = ProjectApiAccess.RequireUserId(User);
            var draft = await drafts.ResumeAsync(projectId, userId, token) ?? throw new KeyNotFoundException();
            if (draft.ConcurrencyToken != request.ExpectedConcurrencyToken)
                throw new DbUpdateConcurrencyException();
            if (draft.ApprovedRevisionId is not null)
                throw new InvalidOperationException("Fork an editable draft before importing.");
            if (JsonNode.Parse(draft.DraftJson) is not JsonObject root || root["studioV7"] is not JsonObject studio ||
                studio["screens"] is not JsonArray screens)
                throw new InvalidOperationException("Initialize Studio before importing.");

            var screen = await designs.ImportAsync(projectId, request.DesignRef, token);
            if (screens.OfType<JsonObject>().Any(item => item["id"] is JsonValue value &&
                value.TryGetValue<string>(out var id) && id == screen.Id))
                return ProjectApiAccess.ToResponse(draft);
            await ProjectApiAccess.RequireWriteAsync(db, projectId, userId, token);
            if (!await ExternalAiConsent.HasCurrentAsync(db, config, userId, token))
                throw new ExternalProviderException("STITCH_CONSENT_REQUIRED", "Current external AI policy acceptance is required.");
            screens.Add(JsonSerializer.SerializeToNode(screen, Web));
            var saved = await drafts.SaveAsync(projectId, userId, root.ToJsonString(), request.ExpectedConcurrencyToken, token);
            return ProjectApiAccess.ToResponse(saved);
        }, ct);

    private async Task<ActionResult<T>> UseAsync<T>(Guid projectId, Func<CancellationToken, Task<T>> operation,
        CancellationToken ct, Action? validate = null)
    {
        var userId = ProjectApiAccess.RequireUserId(User);
        await ProjectApiAccess.RequireWriteAsync(db, projectId, userId, ct);
        validate?.Invoke();
        if (!await ExternalAiConsent.HasCurrentAsync(db, config, userId, ct))
            return Problem(statusCode: 403, title: "Current external AI policy acceptance is required.");
        try
        {
            var result = await operation(ct);
            await ProjectApiAccess.RequireWriteAsync(db, projectId, userId, ct);
            if (!await ExternalAiConsent.HasCurrentAsync(db, config, userId, ct))
                return Problem(statusCode: 403, title: "Current external AI policy acceptance is required.");
            return Ok(result);
        }
        catch (ExternalProviderException error)
        {
            var status = error.Code switch
            {
                "STITCH_UNAVAILABLE" or "STITCH_HTTP_401" or "STITCH_HTTP_403" => 503,
                "STITCH_HTTP_429" => 429,
                "STITCH_CONSENT_REQUIRED" => 403,
                "STITCH_TIMEOUT" => 504,
                _ => 502
            };
            return Problem(statusCode: status, title: error.Message,
                extensions: new Dictionary<string, object?> { ["code"] = error.Code });
        }
    }

    private static void Validate(string prompt, string device, bool consent)
    {
        if (string.IsNullOrWhiteSpace(prompt) || !consent ||
            device is not ("MOBILE" or "DESKTOP" or "TABLET" or "AGNOSTIC"))
            throw new ArgumentException("A prompt, supported device type and AI processing consent are required.");
    }
}
