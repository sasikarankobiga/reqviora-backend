using Reqviora.Domain.Common;

namespace Reqviora.Domain.Entities;

public sealed class AiUsageAttempt : BaseEntity
{
    public Guid UserId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid RequestId { get; set; }
    public Guid? JobId { get; set; }
    public string Operation { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public long StartedUnix { get; set; }
    public long? FinishedUnix { get; set; }
    public string Outcome { get; set; } = "started";
    public int? HttpStatus { get; set; }
    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }
    public int? TotalTokens { get; set; }
}
