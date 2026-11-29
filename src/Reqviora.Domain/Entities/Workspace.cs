
using Reqviora.Domain.Common;

namespace Reqviora.Domain.Entities;

public sealed class Workspace : AggregateRoot, IBusinessReference
{
    public string? ReferenceId { get; private set; }
    public string Name { get; set; } = string.Empty;

    public Guid OwnerUserId { get; set; }
}
