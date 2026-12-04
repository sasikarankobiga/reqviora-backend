namespace Reqviora.Domain.Entities;

public sealed class RateLimitBucket
{
    public string Bucket { get; set; } = string.Empty;
    public long Window { get; set; }
    public int Count { get; set; }
}
