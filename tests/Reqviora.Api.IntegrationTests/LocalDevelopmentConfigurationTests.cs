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
    public void Default_development_origins_and_verification_links_match_the_connected_frontend()
    {
        var root = RepositoryRoot();
        using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(root,
            "src/Reqviora.Api/appsettings.Development.json")));
        var origins = settings.RootElement.GetProperty("Cors").GetProperty("AllowedOrigins")
            .EnumerateArray().Select(value => value.GetString()).ToArray();
        Assert.Contains("http://127.0.0.1:58423", origins);
        Assert.Contains("http://localhost:58423", origins);
        Assert.DoesNotContain("*", origins);
        Assert.Equal("http://127.0.0.1:58423", settings.RootElement
            .GetProperty("AccountLinks").GetProperty("BaseUrl").GetString());

        using var launch = JsonDocument.Parse(File.ReadAllText(Path.Combine(root,
            "src/Reqviora.Api/Properties/launchSettings.json")));
        Assert.Equal("http://127.0.0.1:5265", launch.RootElement.GetProperty("profiles")
            .GetProperty("http").GetProperty("applicationUrl").GetString());
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null;
             directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Reqviora.sln"))) return directory.FullName;
        throw new DirectoryNotFoundException("REQVIORA backend repository root was not found.");
    }
}
