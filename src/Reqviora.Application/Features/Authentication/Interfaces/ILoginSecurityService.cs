using Reqviora.Domain.Entities;

namespace Reqviora.Application.Features.Authentication.Interfaces;

public interface ILoginSecurityService
{
    Task<bool> RequiresOtpAsync(User user, string ipAddress, string deviceId, CancellationToken cancellationToken);
    bool ValidateOtp(User user, string code);
    Task<bool> VerifyLoginOtpAsync(User user, string ipAddress, string deviceId, string? code, CancellationToken cancellationToken);
    Task<bool> VerifyChallengeAsync(User user, string ipAddress, string deviceId, string code, Guid challengeId,
        CancellationToken cancellationToken) => Task.FromResult(false);
    Task<LoginChallengeDetails?> ReadChallengeAsync(User user, string ipAddress, string deviceId,
        CancellationToken cancellationToken) => Task.FromResult<LoginChallengeDetails?>(null);
    Task<bool> IsAdminAsync(User user, CancellationToken cancellationToken);
    Task RecordAsync(User? user, string normalizedEmail, string ipAddress, string deviceId, bool succeeded, bool otpRequired,
        CancellationToken cancellationToken);
}

public sealed record LoginChallengeDetails(Guid ChallengeId, DateTimeOffset ExpiresAt,
    DateTimeOffset ResendAvailableAt, int AttemptsRemaining);
