
using Reqviora.Domain.Common;

namespace Reqviora.Domain.Entities;

public sealed class ValidationRun : BaseEntity
{
    public Guid ProjectId { get; set; }

    public Guid BlueprintVersionId { get; set; }

    public string Status { get; set; } = "Pending";

    public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? CompletedAtUtc { get; set; }
}
