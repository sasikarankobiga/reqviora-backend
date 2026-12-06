using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Reqviora.Api.Features.ProjectWorkflow;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Api.Controllers;

[ApiController, Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ProjectQuotaController(ReqvioraDbContext db, IConfiguration configuration) : ControllerBase
{
    [HttpGet("api/billing/quota")]
    public async Task<IActionResult> Quota(CancellationToken ct)
    {
        var allowance = await ProjectQuota.ReadAllowanceAsync(db, ProjectApiAccess.RequireUserId(User), ct);
        return Ok(new { allowance.ProjectCount, allowance.FreeProjectLimit, allowance.FreeProjectsRemaining,
            enforcementEnabled = configuration.GetValue("Billing:TwoFreeProjectsEnabled", false) });
    }

    [HttpGet("api/projects/{projectId:guid}/billing/access")]
    public async Task<IActionResult> Access(Guid projectId, CancellationToken ct)
    {
        var access = await ProjectQuota.ReadAccessAsync(db, projectId, ProjectApiAccess.RequireUserId(User), ct,
            includeSimulated: configuration.GetValue<bool>("Billing:SimulatedCheckoutEnabled"));
        if (access is null) return NotFound();
        var enabled = configuration.GetValue("Billing:TwoFreeProjectsEnabled", false);
        return Ok(new { access.ProjectId, access.ProjectNumber, access.Free, access.Paid, access.Pending,
            paymentRequired = enabled && access.PaymentRequired, enforcementEnabled = enabled });
    }
}
