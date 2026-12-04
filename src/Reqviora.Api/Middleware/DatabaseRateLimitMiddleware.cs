using System.Data.Common;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.RateLimiting;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Api.Middleware;

public sealed class DatabaseRateLimitMiddleware(RequestDelegate next, IConfiguration configuration,
    ILogger<DatabaseRateLimitMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, DatabaseRateLimiter limiter)
    {
        var endpoint = context.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<DisableRateLimitingAttribute>() is not null ||
            context.Request.Path.Equals("/health/live", StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        var partition = context.User.Identity?.IsAuthenticated == true &&
            context.User.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } actor
            ? "user:" + actor : "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        try
        {
            var retry = await limiter.ConsumeAsync(Key("global", partition), 120, context.RequestAborted);
            var policy = endpoint?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;
            if (retry == 0 && policy is not null)
            {
                var limit = policy switch
                {
                    "authentication" => 10,
                    "invitations" => 5,
                    "ai-submit" => configuration.GetValue("RateLimiting:AiRequestsPerMinute", 10),
                    "stitch" => configuration.GetValue("RateLimiting:StitchRequestsPerMinute", 6),
                    _ => throw new InvalidOperationException("Unknown distributed rate limit policy.")
                };
                retry = await limiter.ConsumeAsync(Key(policy, partition), limit, context.RequestAborted);
            }
            if (retry > 0)
            {
                context.Response.Headers.RetryAfter = retry.ToString(System.Globalization.CultureInfo.InvariantCulture);
                context.Response.StatusCode = 429;
                return;
            }
        }
        catch (DbException)
        {
            logger.LogWarning("The shared request limiter is unavailable.");
            context.Response.StatusCode = 503;
            return;
        }
        await next(context);
    }

    private static string Key(string policy, string partition) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(policy + ":" + partition)));
}
