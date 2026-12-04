using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Infrastructure.Tests;

public sealed class DistributedRateLimiterTests
{
    [NativeRegistrationDatabaseFact]
    public async Task Independent_connections_share_one_atomic_budget()
    {
        foreach (var provider in PersistenceDatabase.Providers().Select(x => (string)x[0]).Where(x => x != "sqlite"))
            await VerifyProviderAsync(provider);
    }

    private static async Task VerifyProviderAsync(string provider)
    {
        await using var database = await PersistenceDatabase.CreateAsync(provider);
        const int quota = 4;
        var bucket = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        var results = await Task.WhenAll(Enumerable.Range(0, 14).Select(async _ =>
        {
            await using var db = database.Open();
            return await new DatabaseRateLimiter(db).ConsumeAsync(bucket, quota, default);
        }));
        await using var check = database.Open();
        var counts = await check.RateLimitBuckets.Where(x => x.Bucket == bucket).Select(x => x.Count).ToArrayAsync();
        Assert.InRange(counts.Length, 1, 2);
        Assert.All(counts, count => Assert.InRange(count, 1, quota));
        Assert.Equal(counts.Sum(), results.Count(x => x == 0));
        Assert.Contains(quota, counts);
        Assert.Contains(results, x => x > 0);
        Assert.All(results, retry => Assert.InRange(retry, 0, 60));
        var separate = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        Assert.Equal(0, await new DatabaseRateLimiter(check).ConsumeAsync(separate, quota, default));
        check.RateLimitBuckets.Add(new RateLimitBucket { Bucket = bucket, Window = 1, Count = quota });
        await check.SaveChangesAsync();
        Assert.Equal(1, await new DatabaseRateLimiter(check).TrimExpiredAsync(default));
        Assert.Equal(counts.Sum(), await check.RateLimitBuckets.Where(x => x.Bucket == bucket).SumAsync(x => x.Count));
    }
}
