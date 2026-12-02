using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Reqviora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Reqviora.Application.Features.Authentication.DTOs;
using Reqviora.Application.Features.Authentication.Interfaces;

namespace Reqviora.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/users")]
public sealed class UsersController(IAuthService authService, ReqvioraDbContext db) : ControllerBase
{
    [HttpGet("me")]
    [ProducesResponseType<UserProfileDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        var userIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (!Guid.TryParse(userIdValue, out var userId))
            return Unauthorized();

        var result = await authService.GetUserAsync(userId, cancellationToken);
        return result.Succeeded
            ? Ok(result.Value)
            : NotFound();
    }

    public sealed record V10SelfProfileUpdateRequest(
        [property: Required, StringLength(200, MinimumLength = 2)] string DisplayName);

    [HttpPatch("me/profile")]
    [ProducesResponseType<UserProfileDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserProfileDto>> UpdateProfile(
        [FromBody] V10SelfProfileUpdateRequest request, CancellationToken cancellationToken)
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (!Guid.TryParse(value, out var userId)) return Unauthorized();
        var name = request.DisplayName?.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length is < 2 or > 200)
            return BadRequest(new ProblemDetails { Title = "Display name must contain between 2 and 200 characters.", Status = 400 });
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId && !u.IsDisabled, cancellationToken);
        if (user is null) return NotFound();
        user.DisplayName = name;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new UserProfileDto(user.Id, user.Email, user.DisplayName, user.EmailVerified, user.ReferenceId));
    }
}
