namespace Reqviora.Domain.Entities;

public sealed class StorageOrphanObservation
{
    public string ObjectId { get; set; } = string.Empty;
    public string Scope { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public int DayNumber { get; set; }
    public long FirstObservedUnix { get; set; }
    public bool Protected { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
}
