using Microsoft.AspNetCore.Identity;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Application.Common.Models;
using Reqviora.Application.Features.Authentication.DTOs;
using Reqviora.Application.Features.Authentication.Interfaces;
using Reqviora.Domain.Entities;

namespace Reqviora.Application.Features.Authentication.Services;

public sealed class AuthService(
    IUserRepository users,
    ITokenService tokens,
    IPasswordHasher<User> passwordHasher,
    ILoginSecurityService loginSecurity,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IAuthService
{
    public async Task<Result<AuthResponseDto>> LoginAsync(LoginRequestDto request, CancellationToken cancellationToken = default)
    {
        var user = await users.GetByEmailAsync(NormalizeEmail(request.Email), cancellationToken);
        var ipAddress = request.IpAddress ?? "unknown";
        var deviceId = request.DeviceId ?? "unknown";
        if (user is null)
        {
            await loginSecurity.RecordAsync(null, NormalizeEmail(request.Email), ipAddress, deviceId, false, false, cancellationToken);
            return Result<AuthResponseDto>.Failure("Invalid email or password.");
        }

        if (user.IsDisabled)
        {
            await loginSecurity.RecordAsync(user, user.NormalizedEmail, ipAddress, deviceId, false, false, cancellationToken);
            return Result<AuthResponseDto>.Failure("Invalid email or password.");
        }

        var verification = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            await loginSecurity.RecordAsync(user, user.NormalizedEmail, ipAddress, deviceId, false, false, cancellationToken);
            return Result<AuthResponseDto>.Failure("Invalid email or password.");
        }

        if (!user.EmailVerified)
            return Result<AuthResponseDto>.Failure("Email verification required.");

        var otpRequired = await loginSecurity.RequiresOtpAsync(user, ipAddress, deviceId, cancellationToken);
        if (otpRequired && !(request.ChallengeId is Guid challengeId
                ? !string.IsNullOrWhiteSpace(request.OtpCode) &&
                    await loginSecurity.VerifyChallengeAsync(user, ipAddress, deviceId, request.OtpCode, challengeId, cancellationToken)
                : await loginSecurity.VerifyLoginOtpAsync(user, ipAddress, deviceId, request.OtpCode, cancellationToken)))
        {
            await loginSecurity.RecordAsync(user, user.NormalizedEmail, ipAddress, deviceId, false, true, cancellationToken);
            return Result<AuthResponseDto>.Failure("One-time password required.");
        }

        if (!otpRequired && !string.IsNullOrWhiteSpace(request.OtpCode))
            return Result<AuthResponseDto>.Failure("No active login challenge. Sign in again without a code.");

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
            user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        var response = await CreateSessionAsync(user, cancellationToken);
        await loginSecurity.RecordAsync(user, user.NormalizedEmail, ipAddress, deviceId, true, otpRequired, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result<AuthResponseDto>.Success(response);
    }

    public async Task<Result<UserProfileDto>> RegisterAsync(RegisterRequestDto request, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = NormalizeEmail(request.Email);
        if (await users.GetByEmailAsync(normalizedEmail, cancellationToken) is not null)
            return Result<UserProfileDto>.Failure("Email is already registered.");

        var user = new User
        {
            Email = request.Email.Trim(),
            NormalizedEmail = normalizedEmail,
            DisplayName = request.DisplayName.Trim(),
            EmailVerified = false
        };
        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        if (!await users.TryCreateAsync(user, cancellationToken))
            return Result<UserProfileDto>.Failure("Email is already registered.");
        return Result<UserProfileDto>.Success(new UserProfileDto(user.Id, user.Email, user.DisplayName, user.EmailVerified, user.ReferenceId));
    }

    public async Task<Result<AuthResponseDto>> RefreshAsync(
        RefreshTokenRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var tokenHash = tokens.HashRefreshToken(request.RefreshToken);
        var existingToken = await users.GetRefreshTokenByHashAsync(tokenHash, cancellationToken);
        var now = timeProvider.GetUtcNow();
 Varmitha
        if (existingToken is null || existingToken.ExpiresAt <= now || !existingToken.User.EmailVerified ||
            existingToken.User.IsDisabled)

        if (existingToken is null || !existingToken.User.EmailVerified || existingToken.User.IsDisabled)
            return Result<AuthResponseDto>.Failure("Invalid or expired refresh token.");

        // A rotated token presented again indicates potential theft. Follow only
        // its own successor chain, not other independently authenticated devices.
        if (existingToken.RevokedAt is not null && existingToken.ReplacedByTokenHash is not null)
        {
            await RevokeSuccessorsAsync(existingToken, now, cancellationToken);
            return Result<AuthResponseDto>.Failure("Invalid or expired refresh token.");
        }
        if (!existingToken.IsActive(now))
 develop
            return Result<AuthResponseDto>.Failure("Invalid or expired refresh token.");

        if (existingToken.RevokedAt is not null)
        {
            if (existingToken.ReplacedByTokenHash is { } successor)
                await users.RevokeRefreshSessionAsync(existingToken.UserId, successor, now, cancellationToken);
            return Result<AuthResponseDto>.Failure("Invalid or expired refresh token.");
        }

        // Existing refresh tokens do not record MFA provenance. Require a new MFA login for administrators.
        if (await loginSecurity.IsAdminAsync(existingToken.User, cancellationToken))
            return Result<AuthResponseDto>.Failure("Administrator sign-in with MFA required.");

        var newRefreshToken = tokens.CreateRefreshToken();
        var newRefreshEntity = ToEntity(existingToken.UserId, newRefreshToken);
        existingToken.RevokedAt = now;
        existingToken.ReplacedByTokenHash = newRefreshToken.TokenHash;
        await users.AddRefreshTokenAsync(newRefreshEntity, cancellationToken);

        var accessToken = tokens.CreateAccessToken(existingToken.User, newRefreshEntity.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result<AuthResponseDto>.Success(ToResponse(existingToken.User, accessToken, newRefreshToken));
    }

    public async Task<Result> LogoutAsync(
        RefreshTokenRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var tokenHash = tokens.HashRefreshToken(request.RefreshToken);
        var existingToken = await users.GetRefreshTokenByHashAsync(tokenHash, cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (existingToken is not null && existingToken.ExpiresAt > now)
            await users.RevokeRefreshSessionAsync(existingToken.UserId, tokenHash, now, cancellationToken);

        return Result.Success();
    }

    public async Task<Result<UserProfileDto>> GetUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await users.GetByIdAsync(userId, cancellationToken);
        return user is null
            ? Result<UserProfileDto>.Failure("User was not found.")
            : Result<UserProfileDto>.Success(new UserProfileDto(user.Id, user.Email, user.DisplayName, user.EmailVerified, user.ReferenceId));
    }

    private async Task RevokeSuccessorsAsync(RefreshToken original, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal) { original.TokenHash };
        var hash = original.ReplacedByTokenHash;
        while (hash is not null && visited.Add(hash))
        {
            var successor = await users.GetRefreshTokenByHashAsync(hash, cancellationToken);
            if (successor is null || successor.UserId != original.UserId) return;
            if (successor.RevokedAt is null)
            {
                successor.RevokedAt = now;
                // RevokedAt is an EF concurrency token. A racing rotation cannot
                // silently overwrite this revocation; a conflicting request returns 409.
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return;
            }
            hash = successor.ReplacedByTokenHash;
        }
    }

    private async Task<AuthResponseDto> CreateSessionAsync(User user, CancellationToken cancellationToken)
    {
        var refreshToken = tokens.CreateRefreshToken();
        var refreshEntity = ToEntity(user.Id, refreshToken);
        await users.AddRefreshTokenAsync(refreshEntity, cancellationToken);
        var accessToken = tokens.CreateAccessToken(user, refreshEntity.Id);
        return ToResponse(user, accessToken, refreshToken);
    }

    private static RefreshToken ToEntity(Guid userId, RefreshTokenResult token) => new()
    {
        UserId = userId,
        TokenHash = token.TokenHash,
        ExpiresAt = token.ExpiresAt
    };

    private static AuthResponseDto ToResponse(
        User user,
        AccessTokenResult accessToken,
        RefreshTokenResult refreshToken) => new(
            user.Id,
            user.Email,
            user.DisplayName,
            accessToken.Token,
            accessToken.ExpiresAt,
            refreshToken.Token,
            refreshToken.ExpiresAt);

    private static string NormalizeEmail(string email) => email.Trim().ToUpperInvariant();

}
