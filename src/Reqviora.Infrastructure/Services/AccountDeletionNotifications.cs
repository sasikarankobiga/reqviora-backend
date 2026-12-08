using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Services;

public sealed class AccountDeletionNotifications(
    ReqvioraDbContext db,
    IEmailService email,
    ILogger<AccountDeletionNotifications> logger)
{
    public async Task SendAsync(Guid userId, string lifecycle, DateTimeOffset? executeAfter, CancellationToken ct)
    {
        var body = lifecycle switch
        {
            "requested" => "Your REQVIORA account deletion request was received and is awaiting independent administrator review.",
            "scheduled" => $"The waiting period for your REQVIORA account deletion request ends at {executeAfter:O}. Automatic account deletion is currently disabled. You may cancel your request in the Privacy Center.",
            "cancelled" => "Your REQVIORA account deletion request was cancelled. No account deletion was performed.",
            "failed" => "Your REQVIORA account deletion request could not proceed. Sign in to the Privacy Center for its current status.",
            "rejected" => "Your REQVIORA account deletion request was declined during administrator review. Contact support if you have questions.",
            "completed" => "Your REQVIORA account deletion request is complete.",
            _ => "Your REQVIORA account deletion request status changed."
        };
        try
        {
            var address = await db.Users.AsNoTracking().Where(x => x.Id == userId && x.EmailVerified)
                .Select(x => x.Email).SingleOrDefaultAsync(ct);
            if (string.IsNullOrWhiteSpace(address)) return;
            await email.SendAsync(address, $"REQVIORA account deletion {lifecycle}", body, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception)
        {
            logger.LogWarning("Account deletion {Lifecycle} notification failed for user {UserId}.", lifecycle, userId);
        }
    }
}
