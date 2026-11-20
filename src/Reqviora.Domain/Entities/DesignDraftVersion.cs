
using Reqviora.Domain.Common;

namespace Reqviora.Domain.Entities;

public sealed class DesignDraftVersion : BaseEntity
{
    public Guid ProjectDraftId { get; set; }

    public Guid ProjectId { get; set; }

    public int Version { get; set; }

    public string DraftJson { get; set; } = "{}";

    public string? BlueprintJson { get; set; }

    public Guid? BasedOnRevisionId { get; set; }

    public DateTime SavedAt { get; set; } = DateTime.UtcNow;
}
