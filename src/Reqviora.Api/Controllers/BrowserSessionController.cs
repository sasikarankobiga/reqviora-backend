using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Reqviora.Application.Features.Authentication.DTOs;
using Reqviora.Application.Features.Authentication.Interfaces;
using Reqviora.Api.Features.Authentication;

namespace Reqviora.Api.Controllers;

/// <summary>Opt-in browser-only authentication. Existing bearer-token endpoints are unchanged.</summary>
[ApiController, AllowAnonymous, Route("api/auth/browser")]
[EnableRateLimiting("authentication")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class BrowserSessionController(IAuthService auth, IConfiguration configuration) : ControllerBase
{
    private const string CookieName = "__Host-reqviora-refresh";

    public sealed record BrowserSessionResponse(Guid UserId, string Email, string DisplayName,
        string AccessToken, DateTimeOffset AccessTokenExpiresAt, string TokenType);

    private IActionResult? CheckRequest()
    {
        if (!configuration.GetValue("BrowserSession:Enabled", false))
            return StatusCode(503);
        var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        if (!BrowserSessionPolicy.Allows(Request, origins))
            return StatusCode(403);
        return null;
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequestDto request, CancellationToken ct)
    {
        var denied = CheckRequest();
        if (denied is not null) return denied;
        var agent = Request.Headers.UserAgent.ToString();
        var result = await auth.LoginAsync(request with
        {
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            DeviceId = string.IsNullOrWhiteSpace(request.DeviceId) ? agent[..Math.Min(agent.Length, 200)] : request.DeviceId
        }, ct);
        if (!result.Succeeded)
            return Problem(title: result.Error, statusCode: 401);

        // Revoke the previous browser session when replacing it.
        if (TryCookie(out var previous))
            await auth.LogoutAsync(new RefreshTokenRequestDto(previous), ct);
        return Issue(result.Value!);
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(CancellationToken ct)
    {
        var denied = CheckRequest();
        if (denied is not null) return denied;
        if (!TryCookie(out var token)) return Unauthorized();
        var result = await auth.RefreshAsync(new RefreshTokenRequestDto(token), ct);
        if (!result.Succeeded)
        {
            Response.Cookies.Delete(CookieName, BrowserSessionPolicy.Cookie());
            return Problem(title: result.Error, statusCode: 401);
        }
        return Issue(result.Value!);
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var denied = CheckRequest();
        if (denied is not null) return denied;
        if (TryCookie(out var token))
            await auth.LogoutAsync(new RefreshTokenRequestDto(token), ct);
        Response.Cookies.Delete(CookieName, BrowserSessionPolicy.Cookie());
        return NoContent();
    }

    private bool TryCookie(out string value)
    {
        value = Request.Cookies[CookieName] ?? string.Empty;
        return value.Length is >= 32 and <= 512;
    }

    private IActionResult Issue(AuthResponseDto session)
    {
        Response.Cookies.Append(CookieName, session.RefreshToken,
            BrowserSessionPolicy.Cookie(session.RefreshTokenExpiresAt));
        return Ok(new BrowserSessionResponse(session.UserId, session.Email, session.DisplayName,
            session.AccessToken, session.AccessTokenExpiresAt, session.TokenType));
    }
}
