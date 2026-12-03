using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Services;

public sealed class RetentionWorker(IServiceScopeFactory scopes, IConfiguration configuration, TimeProvider clock,
    Microsoft.Extensions.Logging.ILogger<RetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(
            Math.Clamp(configuration.GetValue("Retention:SweepMinutes", 60), 5, 1440)), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
                var now = clock.GetUtcNow();
                await PrivacyRetention.ExpirePackagesAsync(db, now.ToUnixTimeSeconds(), stoppingToken);
                if (configuration.GetValue("RateLimiting:Mode", "Local") == "Database")
                    await new DatabaseRateLimiter(db).TrimExpiredAsync(stoppingToken);
                var authDays = Math.Clamp(configuration.GetValue("Retention:ExpiredCredentialGraceDays", 1), 1, 30);
                await RemoveExpiredAuthenticationTokensAsync(db, now.AddDays(-authDays), stoppingToken);
                if (configuration.GetValue<bool>("Retention:EnableSecurityAuditCleanup") &&
                    configuration.GetValue<int>("Retention:ApprovedSecurityAuditDays") is >= 30 and <= 36500)
                {
                    var cutoff = now.AddDays(-configuration.GetValue<int>("Retention:ApprovedSecurityAuditDays"));
                    await db.LoginAudits.Where(x => x.OccurredAt < cutoff).ExecuteDeleteAsync(stoppingToken);
                    await db.AuditEvents.Where(x => x.OccurredAt < cutoff && !x.Path.StartsWith("/internal/privacy/") &&
                        !x.Path.StartsWith("/internal/storage/") &&
                        !x.Path.StartsWith("/api/privacy") && !x.Path.StartsWith("/api/admin/privacy"))
                        .ExecuteDeleteAsync(stoppingToken);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Retention cleanup failed");
            }
        }
    }

    public static Task<int> RemoveExpiredAuthenticationTokensAsync(
        ReqvioraDbContext db, DateTimeOffset cutoff, CancellationToken ct) =>
        db.AccountActionTokens.Where(x => x.ExpiresAt < cutoff &&
            (x.Purpose == AccountActionPurpose.EmailVerification || x.Purpose == AccountActionPurpose.PasswordReset ||
             x.Purpose == AccountActionPurpose.EmailChange || x.Purpose == AccountActionPurpose.SuspiciousLogin ||
             x.Purpose == AccountActionPurpose.LoginTotpUse || x.Purpose == AccountActionPurpose.AdminMfaEnrollment ||
             x.Purpose == AccountActionPurpose.AdminMfaRecovery)).ExecuteDeleteAsync(ct);
}
