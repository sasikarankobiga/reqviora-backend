using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Net.Mail;
using Reqviora.Application.Common.Interfaces;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Reqviora.Application.Features.Authentication.Interfaces;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Security;

public sealed class LoginSecurityService(
    ReqvioraDbContext db,
    IDataProtectionProvider protection,
    IConfiguration configuration,
    TimeProvider clock,
    IEmailService? email = null,
    ILogger<LoginSecurityService>? logger = null) : ILoginSecurityService
{
    private readonly IDataProtector _protector = protection.CreateProtector("Reqviora.MfaSecret.v1");

    private readonly IDataProtector _loginProtector = protection.CreateProtector("Reqviora.LoginEmailOtp.v1");

    public async Task<bool> IsAdminAsync(User user, CancellationToken cancellationToken) =>
        (configuration.GetSection("Security:AdminEmails").Get<string[]>() ?? [])
            .Any(email => string.Equals(email.Trim(), user.Email, StringComparison.OrdinalIgnoreCase)) ||
        (user.RoleId.HasValue && await db.Roles.AnyAsync(role => role.Id == user.RoleId.Value &&
            (role.Name.ToUpper() == "ADMIN" || role.Name.ToUpper() == "ADMINISTRATOR"), cancellationToken));

    public Task<bool> RequiresOtpAsync(User user, string ipAddress, string deviceId,
        CancellationToken cancellationToken) => Task.FromResult(true);

    public Task<bool> VerifyLoginOtpAsync(User user, string ipAddress, string deviceId, string? code,
        CancellationToken cancellationToken) =>
        VerifyCoreAsync(user, ipAddress, deviceId, code, null, cancellationToken);

    public Task<bool> VerifyChallengeAsync(User user, string ipAddress, string deviceId, string code,
        Guid challengeId, CancellationToken cancellationToken) =>
        VerifyCoreAsync(user, ipAddress, deviceId, code, challengeId, cancellationToken);

    public async Task<LoginChallengeDetails?> ReadChallengeAsync(User user, string ipAddress, string deviceId,
        CancellationToken cancellationToken)
    {
        if (await IsAdminAsync(user, cancellationToken)) return null;
        var now = clock.GetUtcNow();
        var binding = Hash(JsonSerializer.Serialize(new[] { user.NormalizedEmail, user.PasswordHash, ipAddress, deviceId }));
        var challenges = await db.AccountActionTokens.AsNoTracking().Where(x => x.UserId == user.Id &&
            x.Purpose == AccountActionPurpose.SuspiciousLogin).ToListAsync(cancellationToken);
        foreach (var item in challenges.Where(x => x.IsActive(now) && x.AttemptCount < 5)
                     .OrderByDescending(x => x.CreatedAt))
        {
            if (item.TargetValue is null) continue;
            try
            {
                var payload = JsonSerializer.Deserialize<LoginOtpVerifier>(_loginProtector.Unprotect(item.TargetValue));
                if (payload?.Binding == binding)
                    return new(item.Id, item.ExpiresAt, item.CreatedAt.AddSeconds(60), 5 - item.AttemptCount);
            }
            catch (Exception exception) when (exception is CryptographicException or JsonException)
            { /* Unreadable challenge cannot authorize login. */ }
        }
        return null;
    }

    private async Task<bool> VerifyCoreAsync(User user, string ipAddress, string deviceId, string? code,
        Guid? challengeId, CancellationToken cancellationToken)
    {
        // Admins never fall back to email OTP, including accounts awaiting enrollment.
        if (await IsAdminAsync(user, cancellationToken))
        {
            if (challengeId.HasValue) return false;
            if (!user.MfaEnabled || string.IsNullOrWhiteSpace(user.MfaSecretProtected) || string.IsNullOrWhiteSpace(code))
                return false;
            // Limit invalid MFA attempts per account, including attempts from other devices.
            var recent = await db.LoginAudits.AsNoTracking().Where(x => x.UserId == user.Id &&
                x.OtpRequired && !x.Succeeded).Select(x => x.OccurredAt).ToArrayAsync(cancellationToken);
            if (recent.Count(x => x >= clock.GetUtcNow().AddMinutes(-5)) >= 5) return false;
            // A TOTP time step can be used once for login, enforced by the unique TokenHash index.
            var now = clock.GetUtcNow();
            if (code.Length == 6 && code.All(char.IsAsciiDigit))
            {
                if (!TryReadSecret(user, out var secret, out _)) return false;
                var counter = now.ToUnixTimeSeconds() / 30;
                for (var drift = -1; drift <= 1; drift++)
                {
                    var step = counter + drift;
                    if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Totp(secret, step)),
                        Encoding.ASCII.GetBytes(code))) continue;
                    var marker = new AccountActionToken
                    {
                        UserId = user.Id, Purpose = AccountActionPurpose.LoginTotpUse,
                        TokenHash = Hash($"login-totp:{user.Id}:{step}"),
                        CreatedAt = now, ExpiresAt = now.AddMinutes(5), ConsumedAt = now
                    };
                    db.AccountActionTokens.Add(marker);
                    try { await db.SaveChangesAsync(cancellationToken); return true; }
                    catch (DbUpdateException) { db.Entry(marker).State = EntityState.Detached; return false; }
                }
                return false;
            }
            return ValidateOtp(user, code); // Recovery-code removal is saved with the session.
        }

        if (!user.EmailVerified || email is null) return false;
        var time = clock.GetUtcNow();
        // Bind the code to the password/email state and the requesting login context.
        var binding = Hash(JsonSerializer.Serialize(new[] { user.NormalizedEmail, user.PasswordHash, ipAddress, deviceId }));
        var challenges = await db.AccountActionTokens.AsNoTracking().Where(x => x.UserId == user.Id &&
            x.Purpose == AccountActionPurpose.SuspiciousLogin).ToListAsync(cancellationToken);
        AccountActionToken? active = null;
        LoginOtpVerifier? verifier = null;
        foreach (var item in challenges.Where(x => x.IsActive(time)).OrderByDescending(x => x.CreatedAt))
        {
            if (item.TargetValue is null) continue;
            try
            {
                var payload = JsonSerializer.Deserialize<LoginOtpVerifier>(_loginProtector.Unprotect(item.TargetValue));
                if (payload is null || payload.Binding != binding) continue;
                active = item;
                verifier = payload;
                break;
            }
            catch (Exception exception) when (exception is CryptographicException or JsonException)
            { /* Unreadable challenge cannot authorize login. */ }
        }
        if (!string.IsNullOrWhiteSpace(code))
        {
            if (active is null || verifier is null || active.AttemptCount >= 5 ||
                (challengeId.HasValue && active.Id != challengeId.Value) ||
                code.Length != 6 || !code.All(char.IsAsciiDigit)) return false;
            var supplied = ComputeVerifier(verifier.Key, code);
            var correct = CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(verifier.CodeHash), Convert.FromHexString(supplied));
            if (correct)
            {
                // Conditional consumption makes successful verification single-use under concurrency.
                var consumed = await db.AccountActionTokens.Where(x => x.Id == active.Id && x.ConsumedAt == null &&
                        x.AttemptCount < 5)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.ConsumedAt, (DateTimeOffset?)time),
                        cancellationToken);
                return consumed == 1;
            }

            // Count failed attempts atomically. The fifth failure also closes the challenge.
            await db.AccountActionTokens.Where(x => x.Id == active.Id && x.ConsumedAt == null && x.AttemptCount < 5)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.AttemptCount, x => x.AttemptCount + 1)
                    .SetProperty(x => x.ConsumedAt, x => x.AttemptCount + 1 >= 5 ? time : x.ConsumedAt),
                    cancellationToken);
            return false;
        }
        // A password retry is the resend request. Keep the current challenge during the 60-second cooldown,
        // then invalidate it before creating a replacement so an emailed code can never be replayed.
        if (active is not null && active.CreatedAt > time.AddSeconds(-60)) return false;
        if (challenges.Count(x => x.CreatedAt >= time.AddMinutes(-15)) >= 5) return false;
        if (active is not null)
            await db.AccountActionTokens.Where(x => x.Id == active.Id && x.ConsumedAt == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.ConsumedAt, (DateTimeOffset?)time),
                    cancellationToken);
        var otp = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
        var verifierKey = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var challenge = new AccountActionToken
        {
            UserId = user.Id, Purpose = AccountActionPurpose.SuspiciousLogin,
            TokenHash = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)),
            TargetValue = _loginProtector.Protect(JsonSerializer.Serialize(
                new LoginOtpVerifier(binding, verifierKey, ComputeVerifier(verifierKey, otp)))),
            CreatedAt = time, ExpiresAt = time.AddMinutes(5)
        };
        db.AccountActionTokens.Add(challenge);
        await db.SaveChangesAsync(cancellationToken);
        try
        {
            await email.SendAsync(user.Email, "REQVIORA login verification", otp, cancellationToken);
        }
        catch (Exception exception) when (exception is EmailDeliveryException or InvalidOperationException or SmtpException)
        {
            challenge.ConsumedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken);
        }
        return false; // A code must be submitted with the password in a separate request.
    }

    private static string ComputeVerifier(string key, string code) => Convert.ToHexStringLower(
        HMACSHA256.HashData(Convert.FromHexString(key), Encoding.ASCII.GetBytes(code)));

    private sealed record LoginOtpVerifier(string Binding, string Key, string CodeHash);

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public bool ValidateOtp(User user, string code)
    {
        if (string.IsNullOrWhiteSpace(user.MfaSecretProtected)) return false;
        if (ValidateTotp(user, code)) return true;
        var hash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(code.Trim())));
        var hashes = (user.RecoveryCodeHashes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
        var index = hashes.FindIndex(candidate => CryptographicOperations.FixedTimeEquals(
            Convert.FromHexString(candidate), Convert.FromHexString(hash)));
        if (index < 0) return false;

        // Recovery codes are single-use. The caller's normal unit-of-work save persists the removal.
        hashes.RemoveAt(index);
        user.RecoveryCodeHashes = string.Join(',', hashes);
        return true;
    }

    public enum TotpValidationResult
    {
        Valid, MissingSecret, InvalidCodeFormat, InvalidCode, SecretDecryptionFailed, InvalidSecretLength
    }

    public bool ValidateTotp(User user, string code) => CheckTotp(user, code) == TotpValidationResult.Valid;

    // Retains the diagnostic API introduced on fix/admin-mfa-hardening-20261211.
    // Results are internal-only; anonymous responses never distinguish these cases.
    public TotpValidationResult CheckTotp(User user, string code)
    {
        if (string.IsNullOrWhiteSpace(user.MfaSecretProtected)) return TotpValidationResult.MissingSecret;
        if (code.Length != 6 || !code.All(char.IsAsciiDigit)) return TotpValidationResult.InvalidCodeFormat;
        if (TryReadSecret(user, out var secret, out var reason))
        {
            var counter = clock.GetUtcNow().ToUnixTimeSeconds() / 30;
            for (var drift = -1; drift <= 1; drift++)
                if (CryptographicOperations.FixedTimeEquals(
                    Encoding.ASCII.GetBytes(Totp(secret, counter + drift)),
                    Encoding.ASCII.GetBytes(code)))
                {
                    return TotpValidationResult.Valid;
                }
            return TotpValidationResult.InvalidCode;
        }
        return reason;
    }

    private bool TryReadSecret(User user, out byte[] secret, out TotpValidationResult reason)
    {
        secret = [];
        reason = TotpValidationResult.SecretDecryptionFailed;
        try
        {
            secret = Convert.FromBase64String(_protector.Unprotect(user.MfaSecretProtected!));
            if (secret.Length >= 20) return true;
            reason = TotpValidationResult.InvalidSecretLength;
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            // Deliberately omit the exception and protected value from logs.
        }
        logger?.LogWarning("MFA secret rejected: {Reason}.", reason);
        return false;
    }

    public async Task RecordAsync(User? user, string normalizedEmail, string ipAddress, string deviceId, bool succeeded,
        bool otpRequired, CancellationToken cancellationToken)
    {
        db.LoginAudits.Add(new LoginAudit
        {
            UserId = user?.Id,
            NormalizedEmail = normalizedEmail,
            IpAddress = ipAddress[..Math.Min(ipAddress.Length, 64)],
            DeviceId = deviceId[..Math.Min(deviceId.Length, 200)],
            Succeeded = succeeded,
            OtpRequired = otpRequired,
            OccurredAt = clock.GetUtcNow()
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public static string EncodeBase32(ReadOnlySpan<byte> data)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var output = new StringBuilder();
        var buffer = 0;
        var bits = 0;
        foreach (var value in data)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                output.Append(alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }
        if (bits > 0) output.Append(alphabet[(buffer << (5 - bits)) & 31]);
        return output.ToString();
    }

    internal static string Totp(byte[] secret, long counter)
    {
        Span<byte> input = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(input, counter);
        using var hmac = new HMACSHA1(secret);
        var hash = hmac.ComputeHash(input.ToArray());
        var offset = hash[^1] & 0x0f;
        var binary = ((hash[offset] & 0x7f) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }
}
