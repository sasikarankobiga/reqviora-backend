using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Reqviora.Api.Configuration;
using Reqviora.Api.Features.ProjectWorkflow;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Api.Controllers;

[ApiController, Authorize(Policy = AuthorizationPolicies.Administrator)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/storage/orphans"), EnableRateLimiting("authentication")]
public sealed class AdminStorageReviewController(StorageOrphanReview inspection) : ControllerBase
{
    public sealed record InspectBody(DateOnly Day, bool RecordQuarantine = false);

    [HttpPost("inspect")]
    public async Task<ActionResult<StorageInspectionReport>> Inspect(InspectBody body, CancellationToken ct)
    {
        if (body.Day == default) return BadRequest(new { code = "inventory_date_required" });
        var actor = ProjectApiAccess.RequireUserId(User);
        try { return Ok(await inspection.InspectAsync(body.Day, body.RecordQuarantine, actor, ct)); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or HttpRequestException or
                                           ExternalProviderException or System.Text.Json.JsonException ||
                                           (error is OperationCanceledException && !ct.IsCancellationRequested))
        {
            await inspection.RecordFailureAsync(actor, body.Day, "inventory_unavailable", 503, ct);
            return StatusCode(503, new { code = "storage_inventory_unavailable" });
        }
    }
}
