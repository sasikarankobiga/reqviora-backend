using Reqviora.Domain.Entities;

namespace Reqviora.Api.Features.Privacy;

public sealed record PrivacyReceipt(Guid Id, Guid UserId, string Kind, string Status, DateTimeOffset RequestedAt,
    DateTimeOffset UpdatedAt, DateTimeOffset? ExpiresAt, DateTimeOffset? ExecuteAfterAt,
    int ExecutionAttempts, string? LastFailureCode, Guid Revision, bool ExecutionEnabled)
{
    public sealed record Row(Guid Id, Guid UserId, PrivacyRequestKind Kind, PrivacyRequestState State,
        long Created, long Changed, long? Expires, long? ExecuteAfter, int Attempts,
        string? LastFailureCode, Guid Revision);

    public static PrivacyReceipt From(PrivacyRequest row, long now, bool executionEnabled = false) => From(new Row(row.Id, row.UserId,
        row.Kind, row.State, row.CreatedUnix, row.ChangedUnix, row.ExpiresUnix, row.ExecuteAfterUnix,
        row.ExecutionAttempts, row.LastFailureCode, row.Revision), now, executionEnabled);

    public static PrivacyReceipt From(Row row, long now, bool executionEnabled = false) => new(row.Id, row.UserId,
        row.Kind == PrivacyRequestKind.Export ? "export" : "deletion",
        row.State switch
        {
            PrivacyRequestState.Ready when row.Expires <= now => "expired",
            PrivacyRequestState.Ready => "ready",
            PrivacyRequestState.Expired => "expired",
            PrivacyRequestState.PendingReview => "pending_review",
            PrivacyRequestState.ApprovedHold => "approved_hold",
            PrivacyRequestState.Scheduled => "approved_waiting",
            PrivacyRequestState.Running => "executing",
            PrivacyRequestState.Completed => "completed",
            PrivacyRequestState.Failed => "failed",
            PrivacyRequestState.Rejected => "rejected",
            _ => "cancelled"
        }, DateTimeOffset.FromUnixTimeSeconds(row.Created), DateTimeOffset.FromUnixTimeSeconds(row.Changed),
        row.Expires.HasValue ? DateTimeOffset.FromUnixTimeSeconds(row.Expires.Value) : null,
        row.ExecuteAfter.HasValue ? DateTimeOffset.FromUnixTimeSeconds(row.ExecuteAfter.Value) : null,
        row.Attempts, row.LastFailureCode, row.Revision, executionEnabled);

    public static AuditEvent Audit(Guid actor, Guid request, string action, int status, long now) => new()
    {
        UserId = actor, Method = "POST", Path = $"/internal/privacy/{action}/{request:N}",
        StatusCode = status, OccurredAt = DateTimeOffset.FromUnixTimeSeconds(now)
    };
}
