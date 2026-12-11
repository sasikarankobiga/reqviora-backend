using System.ComponentModel.DataAnnotations;
using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Api.Configuration;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Security;

namespace Reqviora.Api.Controllers;

[ApiController, Route("api/security/admin-mfa"), EnableRateLimiting("authentication")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminMfaController(
    ReqvioraDbContext db,
    IDataProtectionProvider protection,
    IPasswordHasher<User> passwordHasher,
    IEmailService email,
    LoginSecurityService security,
    IConfiguration configuration,
    TimeProvider clock,
    ILogger<AdminMfaController> logger) : ControllerBase
{
    public sealed record BootstrapRequest(
        [Required, EmailAddress, StringLength(320)] string Email,
        [Required, StringLength(128, MinimumLength = 8)] string Password);

    public sealed record RecoveryRequest(
        [Required, EmailAddress, StringLength(320)] string AdminEmail);

    public sealed record CredentialRequest(
        [Required, StringLength(512, MinimumLength = 32)] string Token);

    public sealed record CredentialVerification(
        [Required, StringLength(512, MinimumLength = 32)] string Token,
        [Required, RegularExpression("^[0-9]{6}$")] string Code);

    [AllowAnonymous]
    [HttpPost("bootstrap/request")]
    public async Task<IActionResult> RequestBootstrap(BootstrapRequest request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToUpperInvariant();
        var user = await db.Users.SingleOrDefaultAsync(
            candidate => candidate.NormalizedEmail == normalizedEmail, cancellationToken);
        if (user is not null && !user.IsDisabled && user.EmailVerified && !user.MfaEnabled &&
            await security.IsAdminAsync(user, cancellationToken) &&
            passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) !=
                PasswordVerificationResult.Failed &&
            !await HasPendingRecoveryAsync(user, cancellationToken))
        {
            await IssueCredentialAsync(user, AccountActionPurpose.AdminMfaEnrollment, cancellationToken);
        }
        else
        {
            logger.LogInformation("Administrator MFA bootstrap did not issue a credential. CorrelationId={CorrelationId}",
                HttpContext.TraceIdentifier);
        }

        // Identical response for unknown, non-admin and invalid-password requests.
        return Accepted();
    }

    [Authorize(Policy = AuthorizationPolicies.Administrator)]
    [HttpPost("recovery/request")]
    public async Task<IActionResult> RequestRecovery(RecoveryRequest request, CancellationToken cancellationToken)
    {
        var supervisor = await CurrentUserAsync(cancellationToken);
        if (supervisor is null) return Unauthorized();
        if (!supervisor.MfaEnabled || !await security.IsAdminAsync(supervisor, cancellationToken))
            return Forbid();

        var normalizedEmail = request.AdminEmail.Trim().ToUpperInvariant();
        var target = await db.Users.SingleOrDefaultAsync(
            candidate => candidate.NormalizedEmail == normalizedEmail, cancellationToken);
        if (target is null || target.Id == supervisor.Id || target.IsDisabled || !target.EmailVerified ||
            !await security.IsAdminAsync(target, cancellationToken) ||
            (!target.MfaEnabled && !await HasPendingRecoveryAsync(target, cancellationToken)))
        {
            // Do not disclose administrator identities to the caller.
            return Accepted();
        }

        await IssueCredentialAsync(target, AccountActionPurpose.AdminMfaRecovery, cancellationToken);
        return Accepted();
    }

    [AllowAnonymous]
    [HttpPost("provision")]
    public async Task<IActionResult> Provision(CredentialRequest request, CancellationToken cancellationToken)
    {
        var action = await FindCredentialAsync(request.Token, cancellationToken);
        if (action is null) return InvalidCredential();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await RefreshAfterLockAsync(action, cancellationToken)) return InvalidCredential();
        if (action.TargetValue is not null || action.User.IsDisabled || !action.User.EmailVerified ||
            !await security.IsAdminAsync(action.User, cancellationToken) ||
            action.Purpose == AccountActionPurpose.AdminMfaEnrollment &&
            (action.User.MfaEnabled || await HasPendingRecoveryAsync(action.User, cancellationToken)) ||
            action.Purpose == AccountActionPurpose.AdminMfaRecovery && !action.User.MfaEnabled &&
            !await HasPendingRecoveryAsync(action.User, cancellationToken))
        {
            return Reject("provision_state_or_eligibility");
        }

        var secret = RandomNumberGenerator.GetBytes(20);
        var secretText = Convert.ToBase64String(secret);
        var recoveryCodes = Enumerable.Range(0, 8)
            .Select(_ => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(5)))
            .ToArray();
        action.User.MfaSecretProtected = protection.CreateProtector("Reqviora.MfaSecret.v1").Protect(secretText);
        var binding = ProvisionBinding(action.User.MfaSecretProtected);
        // Claim the credential before changing user state. A duplicate request must
        // never return a different QR or revoke sessions without committing the secret.
        var claimed = await db.AccountActionTokens
            .Where(candidate => candidate.Id == action.Id && candidate.ConsumedAt == null && candidate.TargetValue == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.TargetValue, binding), cancellationToken);
        if (claimed != 1) return Reject("provision_already_claimed");
        action.User.RecoveryCodeHashes = string.Join(',', recoveryCodes.Select(Hash));
        action.User.MfaEnabled = false;
        action.TargetValue = binding;
        if (action.Purpose == AccountActionPurpose.AdminMfaRecovery)
        {
            action.User.SessionVersion = checked(action.User.SessionVersion + 1);
            await RevokeSessionsAsync(action.UserId, cancellationToken);
        }
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Reject("provision_concurrency");
        }

        var base32 = LoginSecurityService.EncodeBase32(secret);
        // Fresh authenticator entries need distinct display names. The reference
        // is public and independent of the setup secret and enrollment credential.
        var setupReference = Convert.ToHexString(RandomNumberGenerator.GetBytes(4));
        var accountLabel = $"{action.User.Email} [{setupReference}]";
        var uri = $"otpauth://totp/REQVIORA:{Uri.EscapeDataString(accountLabel)}" +
            $"?secret={base32}&issuer=REQVIORA&algorithm=SHA1&digits=6&period=30";
        logger.LogInformation("Administrator MFA provisioned. CorrelationId={CorrelationId}", HttpContext.TraceIdentifier);
        return Ok(new { secret = base32, uri, recoveryCodes, setupReference, expiresAt = action.ExpiresAt, serverTimeUtc = clock.GetUtcNow() });
    }

    [AllowAnonymous]
    [HttpPost("verify")]
    public async Task<IActionResult> Verify(CredentialVerification request, CancellationToken cancellationToken)
    {
        var action = await FindCredentialAsync(request.Token, cancellationToken);
        if (action is null) return InvalidCredential();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await RefreshAfterLockAsync(action, cancellationToken)) return InvalidCredential();
        if (action.User.IsDisabled || !action.User.EmailVerified ||
            !await security.IsAdminAsync(action.User, cancellationToken)) return Reject("verify_ineligible");
        if (action.TargetValue is null || !action.TargetValue.StartsWith("provisioned:", StringComparison.Ordinal))
            return Reject("verify_not_provisioned");
        if (string.IsNullOrEmpty(action.User.MfaSecretProtected)) return Reject("verify_secret_missing");
        if (action.TargetValue != ProvisionBinding(action.User.MfaSecretProtected))
            return Reject("verify_secret_binding_changed");
        var validation = security.CheckTotp(action.User, request.Code);
        if (validation != LoginSecurityService.TotpValidationResult.Valid)
        {
            // Per-credential budget is shared by all processes and source addresses.
            await db.AccountActionTokens.Where(candidate => candidate.Id == action.Id && candidate.ConsumedAt == null &&
                    candidate.AttemptCount < 5)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(candidate => candidate.AttemptCount, candidate => candidate.AttemptCount + 1)
                    .SetProperty(candidate => candidate.ConsumedAt,
                        candidate => candidate.AttemptCount + 1 >= 5 ? clock.GetUtcNow() : candidate.ConsumedAt), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Reject(validation == LoginSecurityService.TotpValidationResult.InvalidCode
                ? "totp_window_mismatch"
                : validation.ToString());
        }

        var now = clock.GetUtcNow();
        action.ConsumedAt = now;
        action.User.MfaEnabled = true;
        action.User.SessionVersion = checked(action.User.SessionVersion + 1);
        await RevokeSessionsAsync(action.UserId, cancellationToken);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            logger.LogInformation("Administrator MFA activated. CorrelationId={CorrelationId}", HttpContext.TraceIdentifier);
            return NoContent();
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Reject("verify_concurrency");
        }
    }

    private async Task IssueCredentialAsync(
        User user, AccountActionPurpose purpose, CancellationToken cancellationToken)
    {
        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        AccountActionToken credential;
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            var passwordHash = user.PasswordHash;
            if (!await LockUserAsync(user.Id, cancellationToken)) return;
            await db.Entry(user).ReloadAsync(cancellationToken);
            if (user.IsDisabled || !user.EmailVerified || !await security.IsAdminAsync(user, cancellationToken) ||
                (purpose == AccountActionPurpose.AdminMfaEnrollment &&
                    (user.PasswordHash != passwordHash || user.MfaEnabled || await HasPendingRecoveryAsync(user, cancellationToken))) ||
                (purpose == AccountActionPurpose.AdminMfaRecovery &&
                    !user.MfaEnabled && !await HasPendingRecoveryAsync(user, cancellationToken))) return;

            var now = clock.GetUtcNow();
            await db.AccountActionTokens
                .Where(action => action.UserId == user.Id && action.Purpose == purpose && action.ConsumedAt == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(action => action.ConsumedAt, now)
                    .SetProperty(action => action.TargetValue, action => "superseded:" + (action.TargetValue ?? "")),
                    cancellationToken);
            credential = new AccountActionToken
            {
                UserId = user.Id,
                Purpose = purpose,
                TokenHash = Hash(rawToken),
                CreatedAt = now,
                ExpiresAt = now.AddMinutes(10)
            };
            db.AccountActionTokens.Add(credential);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        try
        {
            var baseUrl = configuration["AccountLinks:BaseUrl"] ?? "https://localhost";
            var link = $"{baseUrl.TrimEnd('/')}/admin-mfa?token={Uri.EscapeDataString(rawToken)}";
            await email.SendAsync(user.Email, "REQVIORA administrator MFA credential", link, cancellationToken);
            logger.LogInformation("Administrator MFA credential accepted by email transport. Purpose={Purpose} CorrelationId={CorrelationId}",
                purpose, HttpContext.TraceIdentifier);
        }
        catch (Exception exception) when (exception is EmailDeliveryException or InvalidOperationException or SmtpException or OperationCanceledException)
        {
            // Retire the new credential even if the browser disconnects during submission.
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var failedAt = clock.GetUtcNow();
            await db.AccountActionTokens.Where(action => action.Id == credential.Id && action.ConsumedAt == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(action => action.ConsumedAt, failedAt), cleanup.Token);
            logger.LogWarning("Administrator MFA credential delivery failed. Purpose={Purpose} Reason={Reason} CorrelationId={CorrelationId}",
                purpose, DeliveryReason(exception), HttpContext.TraceIdentifier);
        }
    }

    private Task<bool> HasPendingRecoveryAsync(User user, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(user.MfaSecretProtected)) return Task.FromResult(false);
        var binding = ProvisionBinding(user.MfaSecretProtected);
        // The binding survives expiration and supersession. Only a new supervised
        // recovery can replace a secret installed by incomplete recovery.
        return db.AccountActionTokens.AnyAsync(action => action.UserId == user.Id &&
            action.Purpose == AccountActionPurpose.AdminMfaRecovery &&
            (action.TargetValue == binding || action.TargetValue == "superseded:" + binding), cancellationToken);
    }

    private static string ProvisionBinding(string protectedSecret) => "provisioned:" + Hash(protectedSecret);

    private async Task<bool> LockUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        // All administrator credential state changes lock the same row first.
        // A no-op update acquires the database write lock without revoking sessions.
        var locked = await db.Users.Where(user => user.Id == userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.SessionVersion, user => user.SessionVersion),
                cancellationToken);
        return locked == 1;
    }

    private async Task<bool> RefreshAfterLockAsync(AccountActionToken action, CancellationToken cancellationToken)
    {
        if (!await LockUserAsync(action.UserId, cancellationToken)) return false;
        await db.Entry(action).ReloadAsync(cancellationToken);
        await db.Entry(action.User).ReloadAsync(cancellationToken);
        return db.Entry(action).State != EntityState.Detached && CheckCredentialState(action);
    }

    private static string DeliveryReason(Exception exception) => exception switch
    {
        EmailDeliveryException { ErrorCode: "SMTP_TIMEOUT" } => "smtp_timeout",
        EmailDeliveryException delivery when delivery.ErrorCode.StartsWith("SMTP_", StringComparison.Ordinal) &&
            int.TryParse(delivery.ErrorCode.AsSpan(5), out var status) && Enum.IsDefined((SmtpStatusCode)status) =>
                $"smtp_status_{status}",
        SmtpException smtp => $"smtp_status_{(int)smtp.StatusCode}",
        InvalidOperationException => "smtp_configuration_or_state",
        OperationCanceledException => "smtp_cancelled",
        _ => "smtp_delivery_failed"
    };

    private async Task<AccountActionToken?> FindCredentialAsync(string rawToken, CancellationToken cancellationToken)
    {
        var tokenHash = Hash(rawToken);
        var action = await db.AccountActionTokens.Include(candidate => candidate.User)
            .SingleOrDefaultAsync(candidate => candidate.TokenHash == tokenHash &&
                (candidate.Purpose == AccountActionPurpose.AdminMfaEnrollment ||
                 candidate.Purpose == AccountActionPurpose.AdminMfaRecovery), cancellationToken);
        return CheckCredentialState(action) ? action : null;
    }

    private bool CheckCredentialState(AccountActionToken? action)
    {
        if (action is null || !action.IsActive(clock.GetUtcNow()) || action.AttemptCount >= 5)
        {
            var reason = action switch
            {
                null => "unknown",
                { AttemptCount: >= 5 } => "attempt_budget_exhausted",
                { ConsumedAt: not null, TargetValue: { } state } when state.StartsWith("superseded:", StringComparison.Ordinal) => "superseded",
                { ConsumedAt: not null } => "consumed",
                _ => "expired"
            };
            logger.LogWarning("Administrator MFA credential rejected: {Reason}. CorrelationId={CorrelationId}",
                reason, HttpContext.TraceIdentifier);
            return false;
        }
        return true;
    }

    private async Task<User?> CurrentUserAsync(CancellationToken cancellationToken)
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(claim, out var userId)
            ? await db.Users.SingleOrDefaultAsync(user => user.Id == userId, cancellationToken)
            : null;
    }

    private async Task RevokeSessionsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var sessions = await db.RefreshTokens
            .Where(session => session.UserId == userId && session.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var session in sessions.Where(session => session.ExpiresAt > now)) session.RevokedAt = now;
    }

    private IActionResult InvalidCredential() =>
        Problem(title: "The administrator MFA credential is invalid or expired.",
            statusCode: StatusCodes.Status400BadRequest);

    private IActionResult Reject(string reason)
    {
        // Same external error for every reason. No email, user id, token, code,
        // protected secret, otpauth URI or recovery material is logged.
        logger.LogWarning("Administrator MFA rejected: {Reason}. CorrelationId={CorrelationId}", reason, HttpContext.TraceIdentifier);
        return InvalidCredential();
    }

    private static string Hash(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

}
