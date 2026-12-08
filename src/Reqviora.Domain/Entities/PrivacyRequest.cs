using Reqviora.Domain.Common;

namespace Reqviora.Domain.Entities;

public enum PrivacyRequestKind { Export, Deletion }
public enum PrivacyRequestState
{
    Ready,
    Expired,
    PendingReview,
    ApprovedHold,
    Cancelled,
    Scheduled,
    Running,
    Completed,
    Failed,
    Rejected
}

public sealed class PrivacyRequest : BaseEntity
{
    public Guid UserId { get; set; }
    public PrivacyRequestKind Kind { get; set; }
    public PrivacyRequestState State { get; set; }
    public Guid Slot { get; set; }
    public long CreatedUnix { get; set; }
    public long ChangedUnix { get; set; }
    public long? ExpiresUnix { get; set; }
    public Guid? ApprovedBy { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
    public byte[]? Package { get; set; }
    public long? ExecuteAfterUnix { get; set; }
    public string? LeaseOwner { get; set; }
    public long? LeaseExpiresUnix { get; set; }
    public int ExecutionAttempts { get; set; }
    public string? LastFailureCode { get; set; }
    public long? CompletedUnix { get; set; }
}
