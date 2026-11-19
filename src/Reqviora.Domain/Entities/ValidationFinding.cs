
using Reqviora.Domain.Common;

namespace Reqviora.Domain.Entities;

public sealed class ValidationFinding : BaseEntity
{
    public Guid ValidationRunId { get; set; }

    public string RuleCode { get; set; } = string.Empty;

    public string Severity { get; set; } = string.Empty;

    public string Message { get; set; } = string.Empty;

    public string? TargetPath { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
