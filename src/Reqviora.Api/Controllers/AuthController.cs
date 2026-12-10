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
    [HttpPost("login/challenge")]
    public async Task<IActionResult> StartLoginChallenge(LoginRequestDto request,
        [FromServices] ILoginSecurityService security, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(request.OtpCode) || request.ChallengeId.HasValue)
            return BadRequest(new { code = "challenge_request_invalid" });
        request = WithRequestContext(request);
        var result = await authService.LoginAsync(request, ct);
        if (result.Error == "Email verification required.")
            return Unauthorized(new { code = "email_verification_required" });
        if (result.Succeeded || result.Error != "One-time password required.")
            return Unauthorized(new { code = "login_challenge_unavailable" });

        // Password verification already succeeded. Never expose challenge
        // metadata for unknown accounts or incorrect credentials.
        var normalized = request.Email.Trim().ToUpperInvariant();
        var user = await db.Users.SingleOrDefaultAsync(x => x.NormalizedEmail == normalized, ct);
        if (user is null) return Unauthorized(new { code = "login_challenge_unavailable" });
        if (await security.IsAdminAsync(user, ct))
            return Accepted(new { code = "admin_mfa_required" });
        var challenge = await security.ReadChallengeAsync(user, request.IpAddress ?? "unknown",
            request.DeviceId ?? "unknown", ct);
        return challenge is null
            ? StatusCode(503, new { code = "login_challenge_unavailable" })
            : Accepted(new { code = "email_otp_required", challenge.ChallengeId, challenge.ExpiresAt,
                challenge.ResendAvailableAt, challenge.AttemptsRemaining });
    }

    [AllowAnonymous]
    [HttpPost("login/challenge/verify")]
    public async Task<IActionResult> VerifyLoginChallenge(LoginRequestDto request, CancellationToken ct)
    {
        if (request.ChallengeId is not Guid id || id == Guid.Empty || string.IsNullOrWhiteSpace(request.OtpCode))
            return BadRequest(new { code = "challenge_request_invalid" });
        var result = await authService.LoginAsync(WithRequestContext(request), ct);
        return result.Succeeded ? Ok(result.Value) : Unauthorized(new { code = "login_challenge_invalid" });
    }

    [AllowAnonymous]
    [HttpPost("browser/login/challenge/verify")]
    public async Task<IActionResult> VerifyBrowserLoginChallenge(LoginRequestDto request, CancellationToken ct)
    {
        if (request.ChallengeId is not Guid id || id == Guid.Empty || string.IsNullOrWhiteSpace(request.OtpCode))
            return BadRequest(new { code = "challenge_request_invalid" });
        var result = await authService.LoginAsync(WithRequestContext(request), ct);
        return result.Succeeded ? Ok(SetBrowserCookies(result.Value!)) :
            Unauthorized(new { code = "login_challenge_invalid" });
    }

    [AllowAnonymous]
    [HttpPost("browser/login")]
    [ProducesResponseType<BrowserAuthResponseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> BrowserLogin(LoginRequestDto request, CancellationToken cancellationToken)
    {
        request = WithRequestContext(request);
        var result = await authService.LoginAsync(request, cancellationToken);
        if (!result.Succeeded)
            return Problem(title: result.Error, statusCode: StatusCodes.Status401Unauthorized,
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = result.Error switch
                    {
                        "One-time password required." => "second_factor_required",
                        "Email verification required." => "email_verification_required",
                        _ => "invalid_credentials"
                    }
                });

        return Ok(SetBrowserCookies(result.Value!));
    }

    [AllowAnonymous]
    [HttpPost("browser/refresh")]
    [ProducesResponseType<BrowserAuthResponseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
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

        return Ok(SetBrowserCookies(result.Value!));
    }

    [AllowAnonymous]
    [HttpGet("browser/csrf")]
    [ProducesResponseType<BrowserCsrfResponseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public IActionResult BrowserCsrf()
    {
        if (!Request.Cookies.TryGetValue(RefreshCookie, out var refreshToken) ||
            string.IsNullOrWhiteSpace(refreshToken) ||
            !Request.Cookies.TryGetValue(CsrfCookie, out var csrf) || !IsCsrfToken(csrf))
            return Unauthorized();

        return Ok(new BrowserCsrfResponseDto(csrf));
    }

    [AllowAnonymous]
    [HttpPost("browser/logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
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

    private BrowserAuthResponseDto SetBrowserCookies(AuthResponseDto response)
    {
        var csrf = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var options = BrowserCookieOptions(response.RefreshTokenExpiresAt);
        Response.Cookies.Append(RefreshCookie, response.RefreshToken, options);
        Response.Cookies.Append(CsrfCookie, csrf, options);
        return new BrowserAuthResponseDto(response.UserId, response.Email, response.DisplayName,
            response.AccessToken, response.AccessTokenExpiresAt, csrf, response.TokenType);
    }

    private bool HasValidCsrf()
    {
        if (!Request.Cookies.TryGetValue(CsrfCookie, out var cookie) ||
            !IsCsrfToken(cookie) || !Request.Headers.TryGetValue(CsrfHeader, out var header) ||
            header.Count != 1 || header[0] is not { } supplied || !IsCsrfToken(supplied)) return false;
        var cookieHash = SHA256.HashData(Encoding.UTF8.GetBytes(cookie));
        var headerHash = SHA256.HashData(Encoding.UTF8.GetBytes(supplied));
        return CryptographicOperations.FixedTimeEquals(cookieHash, headerHash);
    }

    private static bool IsCsrfToken(string value) => value.Length == 64 && value.All(char.IsAsciiHexDigitLower);

    private void ClearBrowserCookies()
    {
        var options = BrowserCookieOptions(DateTimeOffset.UnixEpoch);
        Response.Cookies.Delete(RefreshCookie, options);
        Response.Cookies.Delete(CsrfCookie, options);
    }

    private static CookieOptions BrowserCookieOptions(DateTimeOffset expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        Expires = expires,
        IsEssential = true
    };

}

public sealed record BrowserAuthResponseDto(
    Guid UserId,
    string Email,
    string DisplayName,
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string CsrfToken,
    string TokenType);

public sealed record BrowserCsrfResponseDto(string CsrfToken);
