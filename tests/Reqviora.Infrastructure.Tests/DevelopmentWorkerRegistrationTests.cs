using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Reqviora.Application;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Application.Features.Authentication.Interfaces;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Infrastructure.Tests;

public sealed class DevelopmentWorkerRegistrationTests
{
    [Theory]
    [InlineData("Development", null, true)]
    [InlineData("Development", "false", true)]
    [InlineData("Development", "true", false)]
    [InlineData("Production", "true", true)]
    [InlineData("Production", "invalid", true)]
    [InlineData("Staging", "true", true)]
    public void Only_an_explicit_development_opt_out_omits_the_workers(
        string environment, string? optOut, bool expected)
    {
        var services = Register(environment, optOut);

        foreach (var worker in new[] { typeof(AiJobWorker), typeof(RetentionWorker) })
        {
            Assert.Equal(expected ? 1 : 0, services.Count(descriptor =>
                descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType == worker));
        }
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("")]
    public void Invalid_development_opt_out_stops_registration(string optOut)
    {
        var error = Assert.Throws<InvalidOperationException>(() => Register(Environments.Development, optOut));

        Assert.Contains("Development:DisableBackgroundWorkers", error.Message);
    }

    [Fact]
    public void Development_opt_out_preserves_api_and_security_services()
    {
        var services = Register(Environments.Development, "true");
        var baseline = Register(Environments.Development, null);
        Assert.Equal(
            baseline.Where(item => item.ServiceType != typeof(IHostedService))
                .Select(item => (item.ServiceType, item.Lifetime, item.ImplementationType)),
            services.Where(item => item.ServiceType != typeof(IHostedService))
                .Select(item => (item.ServiceType, item.Lifetime, item.ImplementationType)));
        Assert.Contains(services, item => item.ServiceType == typeof(ReqvioraDbContext));
        Assert.Contains(services, item => item.ServiceType == typeof(IAuthService));
        Assert.Contains(services, item => item.ServiceType == typeof(IEmailService));

        // Resolve option metadata only. No host, DB context, worker or provider is started.
        using var provider = services.BuildServiceProvider();
        var authentication = provider.GetRequiredService<IOptions<AuthenticationOptions>>().Value;
        Assert.Equal(JwtBearerDefaults.AuthenticationScheme, authentication.DefaultScheme);
        var authorization = provider.GetRequiredService<IOptions<AuthorizationOptions>>().Value;
        Assert.NotNull(authorization.GetPolicy("Administrator"));
    }

    [Theory]
    [InlineData("IAIService")]
    [InlineData("IVoiceTranscriber")]
    [InlineData("IDocumentOcrProvider")]
    public void Sensitive_provider_clients_do_not_follow_redirects_or_store_cookies(string clientName)
    {
        using var provider = Register(Environments.Development, null).BuildServiceProvider();
        var factory = provider.GetRequiredService<IHttpMessageHandlerFactory>();
        var handler = factory.CreateHandler(clientName);
        while (handler is DelegatingHandler delegating)
            handler = delegating.InnerHandler!;
        var primary = Assert.IsType<HttpClientHandler>(handler);
        Assert.False(primary.AllowAutoRedirect);
        Assert.False(primary.UseCookies);
    }

    private static IServiceCollection Register(string environment, string? optOut)
    {
        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:ReqvioraDatabase"] = "Host=127.0.0.1;Port=1;Database=unused",
            ["Jwt:Key"] = "worker-registration-test-fixture-only",
            ["Jwt:Issuer"] = "worker-tests",
            ["Jwt:Audience"] = "worker-tests"
        };
        if (optOut is not null)
            settings["Development:DisableBackgroundWorkers"] = optOut;

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection()
            .AddApplication()
            .AddInfrastructure(configuration, new TestEnvironment { EnvironmentName = environment });
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "WorkerRegistrationTests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
