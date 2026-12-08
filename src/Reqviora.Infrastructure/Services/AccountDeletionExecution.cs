using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Services;

public enum AccountDeletionDisposition { Completed, Retry, Blocked }

public sealed record AccountDeletionExecutionResult(AccountDeletionDisposition Disposition, string? FailureCode)
{
    public static AccountDeletionExecutionResult Completed() => new(AccountDeletionDisposition.Completed, null);
    public static AccountDeletionExecutionResult Retry(string code) => new(AccountDeletionDisposition.Retry, code);
    public static AccountDeletionExecutionResult Blocked(string code) => new(AccountDeletionDisposition.Blocked, code);
}

public interface IAccountDeletionExecutor
{
    bool IsExecutionAvailable { get; }
    Task<AccountDeletionExecutionResult> ExecuteAsync(Guid requestId, Guid userId, CancellationToken ct);
}

public sealed class PolicyBlockedAccountDeletionExecutor : IAccountDeletionExecutor
{
    public bool IsExecutionAvailable => false;

    public Task<AccountDeletionExecutionResult> ExecuteAsync(Guid requestId, Guid userId, CancellationToken ct) =>
        Task.FromResult(AccountDeletionExecutionResult.Blocked("policy_not_approved"));
}

public sealed partial class AccountDeletionProcessor(
    ReqvioraDbContext db,
    IAccountDeletionExecutor executor,
    IConfiguration configuration,
    TimeProvider clock,
    IAccountDeletionPreflight? preflight = null,
    AccountDeletionNotifications? notifications = null)
{
    public async Task<bool> ProcessOneAsync(CancellationToken ct)
    {
        if (!configuration.GetValue("Privacy:DeletionExecutionEnabled", false) || !executor.IsExecutionAvailable)
            return false;

        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var request = await db.PrivacyRequests
            .Where(x => x.Kind == PrivacyRequestKind.Deletion &&
                (x.State == PrivacyRequestState.Scheduled && x.ExecuteAfterUnix <= now ||
                 x.State == PrivacyRequestState.Running && x.LeaseExpiresUnix <= now))
            .OrderBy(x => x.ExecuteAfterUnix).ThenBy(x => x.CreatedUnix).ThenBy(x => x.Id)
            .FirstOrDefaultAsync(ct);
        if (request is null) return false;

        if (preflight is not null)
        {
            var readiness = await preflight.InspectAsync(request.UserId, request.Id, ct);
            if (request.ApprovedBy is null || request.ApprovedBy == request.UserId || !readiness.CanExecute)
            {
                request.State = PrivacyRequestState.Failed;
                request.Slot = request.Id;
                request.LastFailureCode = request.ApprovedBy is null || request.ApprovedBy == request.UserId
                    ? "independent_approval_required"
                    : Sanitize(readiness.BlockingReasons.FirstOrDefault()) ?? "preflight_blocked";
                request.LeaseOwner = null;
                request.LeaseExpiresUnix = null;
                request.ChangedUnix = now;
                request.Revision = Guid.NewGuid();
                db.AuditEvents.Add(new AuditEvent
                {
                    UserId = request.UserId,
                    Method = "POST",
                    Path = $"/internal/privacy/deletion-preflight-blocked/{request.Id:N}",
                    StatusCode = 409,
                    OccurredAt = DateTimeOffset.FromUnixTimeSeconds(now)
                });
                try { await db.SaveChangesAsync(ct); }
                catch (DbUpdateConcurrencyException)
                {
                    db.ChangeTracker.Clear();
                    return false;
                }
                if (notifications is not null)
                    await notifications.SendAsync(request.UserId, "failed", null, ct);
                return true;
            }
        }

        var leaseSeconds = Math.Clamp(configuration.GetValue("Privacy:DeletionLeaseSeconds", 300), 30, 3600);
        var leaseOwner = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";
        request.State = PrivacyRequestState.Running;
        request.LeaseOwner = leaseOwner;
        request.LeaseExpiresUnix = checked(now + leaseSeconds);
        request.ExecutionAttempts = checked(request.ExecutionAttempts + 1);
        request.ChangedUnix = now;
        request.Revision = Guid.NewGuid();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            foreach (var entry in db.ChangeTracker.Entries()) entry.State = EntityState.Detached;
            return false;
        }

        AccountDeletionExecutionResult result;
        try { result = await executor.ExecuteAsync(request.Id, request.UserId, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { result = AccountDeletionExecutionResult.Retry("execution_failed"); }

        request.LeaseOwner = null;
        request.LeaseExpiresUnix = null;
        request.ChangedUnix = clock.GetUtcNow().ToUnixTimeSeconds();
        request.Revision = Guid.NewGuid();
        request.LastFailureCode = Sanitize(result.FailureCode);
        switch (result.Disposition)
        {
            case AccountDeletionDisposition.Completed:
                request.State = PrivacyRequestState.Completed;
                request.CompletedUnix = request.ChangedUnix;
                request.Slot = request.Id;
                request.LastFailureCode = null;
                break;
            case AccountDeletionDisposition.Blocked:
                request.State = PrivacyRequestState.Failed;
                request.Slot = request.Id;
                break;
            default:
                var maxAttempts = Math.Clamp(configuration.GetValue("Privacy:DeletionMaxAttempts", 5), 1, 20);
                if (request.ExecutionAttempts >= maxAttempts)
                {
                    request.State = PrivacyRequestState.Failed;
                    request.Slot = request.Id;
                    request.LastFailureCode = "retry_exhausted";
                }
                else
                {
                    var retryMinutes = Math.Clamp(configuration.GetValue("Privacy:DeletionRetryMinutes", 15), 1, 1440);
                    request.State = PrivacyRequestState.Scheduled;
                    request.ExecuteAfterUnix = checked(request.ChangedUnix + retryMinutes * 60L);
                }
                break;
        }

        db.AuditEvents.Add(new AuditEvent
        {
            UserId = request.UserId,
            Method = "POST",
            Path = $"/internal/privacy/deletion-{request.State.ToString().ToLowerInvariant()}/{request.Id:N}",
            StatusCode = request.State == PrivacyRequestState.Completed ? 200 : 202,
            OccurredAt = DateTimeOffset.FromUnixTimeSeconds(request.ChangedUnix)
        });
        await db.SaveChangesAsync(ct);
        if (notifications is not null && request.State is PrivacyRequestState.Completed or PrivacyRequestState.Failed)
            await notifications.SendAsync(request.UserId,
                request.State == PrivacyRequestState.Completed ? "completed" : "failed", null, ct);
        return true;
    }

    private static string? Sanitize(string? value) =>
        value is not null && FailureCode().IsMatch(value) ? value : value is null ? null : "execution_failed";

    [GeneratedRegex("^[a-z0-9_]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex FailureCode();
}
