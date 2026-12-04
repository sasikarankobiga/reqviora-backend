using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Reqviora.Api.Middleware;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Services;
using Xunit;

namespace Reqviora.Api.IntegrationTests;

public sealed class SharedRateLimitEndpointsTests
{
    [NativeRateLimitFact]
    public async Task Two_native_http_pipelines_share_admission_and_return_retry_after()
    {
        foreach (var configure in TestDatabases())
        {
            var options = new DbContextOptionsBuilder<ReqvioraDbContext>();
            configure(options);
            await using var db = new ReqvioraDbContext(options.Options);
            await db.Database.EnsureCreatedAsync();
            try
            {
                await using var first = await CreateServerAsync(configure);
                await using var second = await CreateServerAsync(configure);
                using var firstClient = first.GetTestClient();
                using var secondClient = second.GetTestClient();
                var results = await Task.WhenAll(Enumerable.Range(0, 8)
                    .Select(index => (index % 2 == 0 ? firstClient : secondClient).GetAsync("/fixture")));
                try
                {
                    Assert.InRange(results.Count(x => x.StatusCode == HttpStatusCode.NoContent), 2, 4);
                    Assert.Contains(results, x => x.StatusCode == HttpStatusCode.TooManyRequests);
                    Assert.All(results.Where(x => x.StatusCode == HttpStatusCode.TooManyRequests), rejected =>
                    {
                        Assert.NotNull(rejected.Headers.RetryAfter?.Delta);
                        Assert.InRange(rejected.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 60);
                    });
                    Assert.All(results, response => Assert.Contains(response.StatusCode,
                        new[] { HttpStatusCode.NoContent, HttpStatusCode.TooManyRequests }));
                }
                finally { foreach (var response in results) response.Dispose(); }
            }
            finally { await db.Database.EnsureDeletedAsync(); }
        }
    }

    private static async Task<WebApplication> CreateServerAsync(Action<DbContextOptionsBuilder> setup)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["RateLimiting:AiRequestsPerMinute"] = "2" });
        builder.Services.AddDbContext<ReqvioraDbContext>(setup).AddScoped<DatabaseRateLimiter>();
        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            context.SetEndpoint(new Endpoint(null,
                new EndpointMetadataCollection(new EnableRateLimitingAttribute("ai-submit")), "rate-limit-fixture"));
            await next(context);
        });
        app.UseMiddleware<DatabaseRateLimitMiddleware>();
        app.Run(context =>
        {
            context.Response.StatusCode = 204;
            return Task.CompletedTask;
        });
        await app.StartAsync();
        return app;
    }

    private static IEnumerable<Action<DbContextOptionsBuilder>> TestDatabases()
    {
        if (Environment.GetEnvironmentVariable("REQVIORA_TEST_POSTGRES") is { } postgres)
        {
            var connection = new NpgsqlConnectionStringBuilder(postgres);
            RequireLoopback(connection.Host);
            connection.Database = $"reqviora_http_budget_{Guid.NewGuid():N}";
            connection.Pooling = false;
            yield return options => options.UseNpgsql(connection.ConnectionString);
        }
        if (Environment.GetEnvironmentVariable("REQVIORA_TEST_SQLSERVER") is { } sqlServer)
        {
            var connection = new SqlConnectionStringBuilder(sqlServer);
            RequireLoopback(connection.DataSource.Split(',')[0]);
            connection.InitialCatalog = $"reqviora_http_budget_{Guid.NewGuid():N}";
            connection.Pooling = false;
            yield return options => options.UseSqlServer(connection.ConnectionString);
        }
    }

    private static void RequireLoopback(string? host)
    {
        if (host is not ("localhost" or "127.0.0.1")) throw new InvalidOperationException("Tests require loopback databases.");
    }
}

public sealed class NativeRateLimitFactAttribute : FactAttribute
{
    public NativeRateLimitFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("REQVIORA_TEST_POSTGRES") is null &&
            Environment.GetEnvironmentVariable("REQVIORA_TEST_SQLSERVER") is null)
            Skip = "A disposable PostgreSQL or SQL Server fixture is required.";
    }
}
