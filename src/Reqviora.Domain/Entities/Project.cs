
using Reqviora.Domain.Common;

namespace Reqviora.Domain.Entities;

public sealed class Project : AggregateRoot, IBusinessReference
{
    public string? ReferenceId { get; private set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Industry { get; set; } = string.Empty;
    public string TargetAudience { get; set; } = string.Empty;
    public string ProjectType { get; set; } = string.Empty;
    public string PrimaryPlatform { get; set; } = "web";
    public string TechnologyPreferences { get; set; } = string.Empty;
    public string Constraints { get; set; } = string.Empty;
    public string Integrations { get; set; } = string.Empty;
    public Guid OwnerId { get; set; }

 backup-rashmina-before-sync
    // Links the project to its workspace
    public Guid WorkspaceId { get; set; }

    public Guid? WorkspaceId { get; set; }
 develop
}
