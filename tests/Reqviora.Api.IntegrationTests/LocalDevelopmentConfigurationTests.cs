using System.Text.Json;
using Xunit;

namespace Reqviora.Api.IntegrationTests;

public sealed class LocalDevelopmentConfigurationTests
{
    [Fact]
    public void Checked_in_configuration_does_not_supply_credentials()
    {
        using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(),
            "src/Reqviora.Api/appsettings.json")));
        foreach (var (section, key) in new[]
                 {
                     ("Smtp", "Password"), ("Jwt", "Key"), ("AI", "ApiKey"),
                     ("Storage", "SupabaseServiceKey"), ("Billing", "MerchantSecret")
                 })
            Assert.Equal(string.Empty, settings.RootElement.GetProperty(section).GetProperty(key).GetString());
    }

    [Fact]
    public void Development_origins_include_the_isolated_frontend_without_wildcards()
    {
        var root = RepositoryRoot();
        using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(root,
            "src/Reqviora.Api/appsettings.Development.json")));
        var origins = settings.RootElement.GetProperty("Cors").GetProperty("AllowedOrigins")
            .EnumerateArray().Select(value => value.GetString()).ToArray();

        Assert.Contains("https://localhost:3011", origins);
        Assert.Contains("http://127.0.0.1:58423", origins);
        Assert.Contains("http://localhost:58423", origins);
        Assert.DoesNotContain("*", origins);
        Assert.DoesNotContain("http://localhost:5310", origins);
        Assert.Equal("http://127.0.0.1:58423", settings.RootElement
            .GetProperty("AccountLinks").GetProperty("BaseUrl").GetString());

        using var launch = JsonDocument.Parse(File.ReadAllText(Path.Combine(root,
            "src/Reqviora.Api/Properties/launchSettings.json")));
        var profiles = launch.RootElement.GetProperty("profiles");
        var isolated = profiles.GetProperty("isolated-https");
        Assert.Equal("http://127.0.0.1:5265",
            profiles.GetProperty("protected-demo-http").GetProperty("applicationUrl").GetString());
        Assert.Equal("https://localhost:5266", isolated.GetProperty("applicationUrl").GetString());
        Assert.Equal("https://localhost:3011",
            isolated.GetProperty("environmentVariables").GetProperty("Cors__AllowedOrigins__0").GetString());
        Assert.Equal("https://localhost:3011",
            isolated.GetProperty("environmentVariables").GetProperty("AccountLinks__BaseUrl").GetString());
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null;
             directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Reqviora.sln"))) return directory.FullName;
        throw new DirectoryNotFoundException("REQVIORA backend repository root was not found.");
    }
}
