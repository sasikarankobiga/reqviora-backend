
using Reqviora.Domain.Common;

namespace Reqviora.Domain.Entities;

public sealed class ApprovedRevision : BaseEntity
{
    public Guid ProjectId { get; set; }

    public Guid BlueprintVersionId { get; set; }

    public Guid ApprovalId { get; set; }

    public string SnapshotJson { get; set; } = "{}";

    public DateTime ApprovedAtUtc { get; set; } = DateTime.UtcNow;
}
