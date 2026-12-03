using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using Reqviora.Api.Features.Authentication;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Application.Features.Authentication.DTOs;
using Reqviora.Application.Features.Authentication.Interfaces;

namespace Reqviora.Api.Controllers;

[ApiController]
[Route("api/auth")]
[EnableRateLimiting("authentication")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthController(IAuthService authService, ReqvioraDbContext db, EmailVerificationSender verification) : ControllerBase
{
    private const string RefreshCookie = "__Host-reqviora.refresh";
    private const string CsrfCookie = "__Host-reqviora.csrf";
    private const string CsrfHeader = "X-CSRF-Token";

    [AllowAnonymous]
    [HttpPost("register")]
    [ProducesResponseType<RegistrationResponseDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Register(RegisterRequestDto request, CancellationToken cancellationToken)
    {
        var result = await authService.RegisterAsync(request, cancellationToken);
        if (!result.Succeeded)
            return Problem(title: result.Error, statusCode: StatusCodes.Status409Conflict);

        var profile = result.Value!;
        var user = await db.Users.SingleAsync(x => x.Id == profile.UserId, cancellationToken);
        var sent = await verification.SendAsync(user, cancellationToken);
        return StatusCode(StatusCodes.Status201Created,
            new RegistrationResponseDto(profile.UserId, profile.Email, profile.DisplayName, profile.EmailVerified, sent,
                profile.ReferenceId));
    }

    [AllowAnonymous]
    [HttpPost("login")]
    [ProducesResponseType<AuthResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Login(LoginRequestDto request, CancellationToken cancellationToken)
    {
        request = request with
        {
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            DeviceId = string.IsNullOrWhiteSpace(request.DeviceId)
                ? Request.Headers.UserAgent.ToString()[..Math.Min(Request.Headers.UserAgent.ToString().Length, 200)]
                : request.DeviceId
        };
        var result = await authService.LoginAsync(request, cancellationToken);
        return result.Succeeded
            ? Ok(result.Value)
            : Problem(title: result.Error, statusCode: StatusCodes.Status401Unauthorized);
    }

    [AllowAnonymous]
    [HttpPost("browser/login")]
    [ProducesResponseType<BrowserAuthResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> BrowserLogin(LoginRequestDto request, CancellationToken cancellationToken)
    {
        request = WithRequestContext(request);
        var result = await authService.LoginAsync(request, cancellationToken);
        if (!result.Succeeded)
            return Problem(title: result.Error, statusCode: StatusCodes.Status401Unauthorized);

        SetBrowserCookies(result.Value!);
        return Ok(ToBrowserResponse(result.Value!));
    }

    [AllowAnonymous]
    [HttpPost("browser/refresh")]
    [ProducesResponseType<BrowserAuthResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> BrowserRefresh(CancellationToken cancellationToken)
    {
        if (!HasValidCsrf() || !Request.Cookies.TryGetValue(RefreshCookie, out var refreshToken) ||
            string.IsNullOrWhiteSpace(refreshToken))
            return Unauthorized();
        var result = await authService.RefreshAsync(new RefreshTokenRequestDto(refreshToken), cancellationToken);
        if (!result.Succeeded)
        {
            ClearBrowserCookies();
            return Unauthorized();
        }

        SetBrowserCookies(result.Value!);
        return Ok(ToBrowserResponse(result.Value!));
    }

    [AllowAnonymous]
    [HttpPost("browser/logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> BrowserLogout(CancellationToken cancellationToken)
    {
        if (!HasValidCsrf()) return Unauthorized();
        if (Request.Cookies.TryGetValue(RefreshCookie, out var refreshToken) && !string.IsNullOrWhiteSpace(refreshToken))
            await authService.LogoutAsync(new RefreshTokenRequestDto(refreshToken), cancellationToken);
        ClearBrowserCookies();
        return NoContent();
    }

    [AllowAnonymous]
    [HttpPost("refresh")]
    [ProducesResponseType<AuthResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Refresh(RefreshTokenRequestDto request, CancellationToken cancellationToken)
    {
        var result = await authService.RefreshAsync(request, cancellationToken);
        return result.Succeeded
            ? Ok(result.Value)
            : Problem(title: result.Error, statusCode: StatusCodes.Status401Unauthorized);
    }

    [AllowAnonymous]
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(RefreshTokenRequestDto request, CancellationToken cancellationToken)
    {
        await authService.LogoutAsync(request, cancellationToken);
        return NoContent();
    }

    private LoginRequestDto WithRequestContext(LoginRequestDto request) => request with
    {
        IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        DeviceId = string.IsNullOrWhiteSpace(request.DeviceId)
            ? Request.Headers.UserAgent.ToString()[..Math.Min(Request.Headers.UserAgent.ToString().Length, 200)]
            : request.DeviceId
    };

    private void SetBrowserCookies(AuthResponseDto response)
    {
        var csrf = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        Response.Cookies.Append(RefreshCookie, response.RefreshToken, CookieOptions(response.RefreshTokenExpiresAt, true));
        Response.Cookies.Append(CsrfCookie, csrf, CookieOptions(response.RefreshTokenExpiresAt, false));
    }

    private bool HasValidCsrf()
    {
        if (!Request.Cookies.TryGetValue(CsrfCookie, out var cookie) ||
            !Request.Headers.TryGetValue(CsrfHeader, out var header)) return false;
        var cookieHash = SHA256.HashData(Encoding.UTF8.GetBytes(cookie));
        var headerHash = SHA256.HashData(Encoding.UTF8.GetBytes(header.ToString()));
        return CryptographicOperations.FixedTimeEquals(cookieHash, headerHash);
    }

    private void ClearBrowserCookies()
    {
        Response.Cookies.Delete(RefreshCookie, CookieOptions(DateTimeOffset.UnixEpoch, true));
        Response.Cookies.Delete(CsrfCookie, CookieOptions(DateTimeOffset.UnixEpoch, false));
    }

    private static CookieOptions CookieOptions(DateTimeOffset expires, bool httpOnly) => new()
    {
        HttpOnly = httpOnly,
        Secure = true,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        Expires = expires,
        IsEssential = true
    };

    private static BrowserAuthResponseDto ToBrowserResponse(AuthResponseDto response) => new(
        response.UserId, response.Email, response.DisplayName, response.AccessToken,
        response.AccessTokenExpiresAt, response.TokenType);
}

public sealed record BrowserAuthResponseDto(
    Guid UserId,
    string Email,
    string DisplayName,
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string TokenType);
