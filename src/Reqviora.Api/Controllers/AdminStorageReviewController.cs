using System.ComponentModel.DataAnnotations;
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
    public sealed record InspectPageBody(DateOnly Day, bool RecordQuarantine = false,
        [Range(1, 250)] int PageSize = 100, [StringLength(4096)] string? Cursor = null);

    [HttpPost("inspect")]
    public async Task<ActionResult<StorageInspectionReport>> Inspect(InspectBody body, CancellationToken ct)
    {
        if (body.Day == default) return BadRequest(new { code = "inventory_date_required" });
        var actor = ProjectApiAccess.RequireUserId(User);
        try { return Ok(await inspection.InspectAsync(body.Day, body.RecordQuarantine, actor, ct)); }
        catch (Exception error) when (IsInventoryFailure(error, ct))
        {
            await inspection.RecordFailureAsync(actor, body.Day, "inventory_unavailable", 503, ct);
            return StatusCode(503, new { code = "storage_inventory_unavailable" });
        }
    }

    [HttpPost("inspect/page")]
    public async Task<ActionResult<StorageInspectionReviewPage>> Page(InspectPageBody body, CancellationToken ct)
    {
        if (body.Day == default) return BadRequest(new { code = "inventory_date_required" });
        var actor = ProjectApiAccess.RequireUserId(User);
        try { return Ok(await inspection.InspectPageAsync(body.Day, body.RecordQuarantine, body.PageSize, body.Cursor, actor, ct)); }
        catch (Exception error) when (IsInventoryFailure(error, ct))
        {
            await inspection.RecordFailureAsync(actor, body.Day, "inventory_page_unavailable", 503, ct);
            return StatusCode(503, new { code = "storage_inventory_unavailable" });
        }
    }

    [HttpGet("history/{objectId}")]
    public async Task<ActionResult<StorageQuarantineHistory>> History(
        [RegularExpression("^[a-fA-F0-9]{64}$")] string objectId,
        [FromQuery, Range(0, 1_000_000)] int offset = 0,
        [FromQuery, Range(1, 100)] int limit = 50, CancellationToken ct = default)
    {
        var history = await inspection.HistoryAsync(objectId.ToUpperInvariant(), offset, limit, ct);
        return history is null ? NotFound() : Ok(history);
    }

    private static bool IsInventoryFailure(Exception error, CancellationToken ct) =>
        error is IOException or InvalidDataException or UnauthorizedAccessException or HttpRequestException or
            ExternalProviderException or System.Text.Json.JsonException ||
        (error is OperationCanceledException && !ct.IsCancellationRequested);
}
