using Reqviora.Domain.Common;

namespace Reqviora.Domain.Entities;

public enum AccountDeletionCheckpointState { Pending, Running, Completed, Failed, Blocked }

public sealed class AccountDeletionCheckpoint : BaseEntity
{
    public Guid PrivacyRequestId { get; set; }
    public string Step { get; set; } = string.Empty;
    public AccountDeletionCheckpointState State { get; set; }
    public int Attempts { get; set; }
    public long ChangedUnix { get; set; }
    public string? FailureCode { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
}

public enum OwnershipTransferPlanState { Proposed, Accepted, Cancelled }

public sealed class AccountDeletionOwnershipTransfer : BaseEntity
{
    public Guid PrivacyRequestId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid CurrentOwnerId { get; set; }
    public Guid RecipientId { get; set; }
    public OwnershipTransferPlanState State { get; set; } = OwnershipTransferPlanState.Proposed;
    public long CreatedUnix { get; set; }
    public long ChangedUnix { get; set; }
    public long? AcceptedUnix { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
}
