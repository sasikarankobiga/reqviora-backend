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
[Route("api/admin/billing/reconciliation")]
public sealed class BillingReconciliationController(BillingReconciliation reconciliation) : ControllerBase
{
    public sealed record ApplyBody(Guid ExpectedRevision,
        [Required, RegularExpression("^(restore_missing_entitlement|revoke_reversed_entitlement)$")] string Action);

    [HttpGet]
    public Task<ReconciliationReport[]> List(Guid? projectId,
        [FromQuery, Range(0, 1_000_000)] int offset = 0,
        [FromQuery, Range(1, 25)] int limit = 15, CancellationToken ct = default) =>
        reconciliation.ListAsync(projectId, offset, limit, ct);

    [HttpGet("legacy")]
    public Task<LegacyReconciliationReport[]> Legacy(Guid? projectId,
        [FromQuery, Range(0, 1_000_000)] int offset = 0,
        [FromQuery, Range(1, 25)] int limit = 15, CancellationToken ct = default) =>
        reconciliation.ListLegacyAsync(projectId, offset, limit, ct);

    [HttpGet("{orderId:guid}")]
    public async Task<ActionResult<ReconciliationReport>> Get(Guid orderId, CancellationToken ct)
    {
        var report = await reconciliation.FindAsync(orderId, ct);
        return report is null ? NotFound() : Ok(report);
    }

    [HttpPost("{orderId:guid}/apply"), EnableRateLimiting("authentication")]
    public async Task<IActionResult> Apply(Guid orderId, ApplyBody body, CancellationToken ct)
    {
        var code = await reconciliation.ApplyAsync(orderId, ProjectApiAccess.RequireUserId(User),
            body.ExpectedRevision, body.Action, ct);
        return code switch
        {
            "not_found" => NotFound(),
            "review_required" => Conflict(new { code }),
            _ => Ok(new { code })
        };
    }
}
