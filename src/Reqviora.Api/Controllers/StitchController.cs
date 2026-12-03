using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Reqviora.Api.Features.Authentication;
using Reqviora.Api.Features.ProjectWorkflow;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Api.Controllers;

[ApiController, Authorize, Route("api/projects/{projectId:guid}/stitch")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StitchController(ReqvioraDbContext db, IConfiguration config, StitchCandidateService stitch) : ControllerBase
{
    public sealed record GenerateStitchCandidateRequest([Required, StringLength(12000)] string Prompt,
        [Required, RegularExpression("^(MOBILE|DESKTOP|TABLET)$")] string DeviceType,
        bool ConfirmExternalProcessing);

    [HttpPost("generate")]
    [EnableRateLimiting("stitch")]
    public async Task<IActionResult> Generate(Guid projectId, GenerateStitchCandidateRequest request, CancellationToken ct)
    {
        var userId = ProjectApiAccess.RequireUserId(User);
        await ProjectApiAccess.RequireWriteAsync(db, projectId, userId, ct);
        if (!stitch.Enabled) return StatusCode(503, new { code = "stitch_unavailable" });
        if (!request.ConfirmExternalProcessing || !await ExternalAiConsent.HasCurrentAsync(db, config, userId, ct))
            return StatusCode(403, new { code = "external_processing_consent_required" });
        try
        {
            var candidate = await stitch.GenerateAsync(request.Prompt, request.DeviceType, ct);
            await ProjectApiAccess.RequireWriteAsync(db, projectId, userId, ct);
            if (!await ExternalAiConsent.HasCurrentAsync(db, config, userId, ct))
                return StatusCode(403, new { code = "external_processing_consent_required" });
            return Ok(new { provider = "stitch", status = "candidate", requiresUserConfirmation = true,
                candidate.ProviderProjectId, candidate.Screens });
        }
        catch (ExternalProviderException error) when (error.Code == "STITCH_TIMEOUT")
        {
            return StatusCode(504, new { code = "stitch_timeout_outcome_unknown" });
        }
        catch (ExternalProviderException error) when (error.Code == "STITCH_HTTP_429")
        {
            return StatusCode(429, new { code = "stitch_rate_limited" });
        }
        catch (Exception e) when (e is ExternalProviderException or InvalidDataException)
        {
            return StatusCode(502, new { code = "stitch_provider_failed" });
        }
    }
}
