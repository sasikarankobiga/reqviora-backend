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
        using var timer = new PeriodicTimer(TimeSpan.FromHours(24));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<ReqvioraDbContext>();
                var auditDays = Math.Max(30, configuration.GetValue("Security:AuditRetentionDays", 2555));
                var loginCutoff = clock.GetUtcNow().AddDays(-Math.Min(auditDays, 365));
                var auditCutoff = clock.GetUtcNow().AddDays(-auditDays);
                var expiredTokenCutoff = clock.GetUtcNow().AddDays(-1);
                await db.LoginAudits.Where(x => x.OccurredAt < loginCutoff).ExecuteDeleteAsync(stoppingToken);
                await db.AuditEvents.Where(x => x.OccurredAt < auditCutoff).ExecuteDeleteAsync(stoppingToken);
                await RemoveExpiredAuthenticationTokensAsync(db, expiredTokenCutoff, stoppingToken);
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
