using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Reqviora.Infrastructure.Services;

public sealed class AccountDeletionWorker(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    ILogger<AccountDeletionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var idleSeconds = Math.Clamp(configuration.GetValue("Privacy:DeletionPollSeconds", 30), 5, 300);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var processed = await scope.ServiceProvider.GetRequiredService<AccountDeletionProcessor>()
                    .ProcessOneAsync(stoppingToken);
                if (!processed) await Task.Delay(TimeSpan.FromSeconds(idleSeconds), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                logger.LogError(exception, "Account deletion worker iteration failed.");
                await Task.Delay(TimeSpan.FromSeconds(idleSeconds), stoppingToken);
            }
        }
    }
}
