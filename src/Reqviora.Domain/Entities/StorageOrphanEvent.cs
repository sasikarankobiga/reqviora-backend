using Reqviora.Domain.Common;

namespace Reqviora.Domain.Entities;

public sealed class StorageOrphanEvent : BaseEntity
{
    public string ObjectId { get; set; } = string.Empty;
    public Guid ActorId { get; set; }
    public long OccurredUnix { get; set; }
    public string Version { get; set; } = string.Empty;
    public long FirstObservedUnix { get; set; }
    public bool Protected { get; set; }
    public string? PreviousVersion { get; set; }
    public long? PreviousFirstObservedUnix { get; set; }
    public bool? PreviouslyProtected { get; set; }
}
