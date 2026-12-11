
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Reqviora.Api.Features.Administration;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Security;
using Reqviora.Api.Configuration;

namespace Reqviora.Api.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.Administrator)]
[EnableRateLimiting("authentication")]
[Route("api/admin")]
public sealed class AdminOverviewController : ControllerBase
{
    private readonly ReqvioraDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly LoginSecurityService _security;

    public AdminOverviewController(
        ReqvioraDbContext db,
        IConfiguration configuration,
        LoginSecurityService security)
    {
        _db = db;
        _configuration = configuration;
        _security = security;
    }

    public sealed record OverviewRequest(string Code);

    public sealed record OverviewResponse(
        int Users,
        int Projects,
        int Drafts,
        int AuditEvents);

    [HttpPost("overview")]
    [ResponseCache(
        NoStore = true,
        Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetOverview(
        [FromBody] OverviewRequest request,
        CancellationToken cancellationToken)
    {
        var access = await AdminRequestGuard.CheckAsync(User, _db, _configuration,
            _security, request.Code, cancellationToken);
        if (access == AdminAccessStatus.Forbidden) return Forbid();
        if (access != AdminAccessStatus.Allowed) return Unauthorized();

        // 6. Read-only system statistics
        var result = new OverviewResponse(
            Users: await _db.Users.CountAsync(
                cancellationToken),
            Projects: await _db.Projects.CountAsync(
                cancellationToken),
            Drafts: await _db.ProjectDrafts.CountAsync(
                cancellationToken),
            AuditEvents: await _db.AuditEvents.CountAsync(
                cancellationToken)
        );

        return Ok(result);
    }
}
