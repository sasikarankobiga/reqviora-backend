using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Reqviora.Infrastructure.Services;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace Reqviora.Infrastructure.Tests;

// Opt-in only: ordinary CI never calls external AI providers.
public sealed class LiveProviderFactAttribute : FactAttribute
{
    public LiveProviderFactAttribute(string provider)
    {
        if (Environment.GetEnvironmentVariable("REQVIORA_LIVE_PROVIDER") != provider)
            Skip = "Requires explicit live provider acceptance opt-in.";
    }
}

public sealed class LiveProviderAcceptanceTests(ITestOutputHelper output)
{
    [LiveProviderFact("gemini")]
    public async Task Gemini_returns_structured_output()
    {
        RequireOptIn("gemini");
        var settings = new AiOptions
        {
            Enabled = true,
            Provider = "Gemini",
            GeminiApiKey = Required("GEMINI_API_KEY"),
            GeminiModel = Required("GEMINI_MODEL"),
            MaxAttempts = 1,
            TimeoutSeconds = 120
        };
        if (!GeminiAiService.IsConfigured(settings))
            throw new XunitException("Gemini configuration is invalid.");
        using var http = Client();
        var service = new GeminiAiService(http, Options.Create(settings));
        await Stage("Gemini structured generation", async () =>
        {
            var value = await service.CompleteWithUsageAsync(
                "This is synthetic test data. Return only a JSON object with status equal to ok and fixture equal to REQVioraLiveAcceptance.",
                structured: true);
            using var json = JsonDocument.Parse(value.Text);
            if (json.RootElement.GetProperty("status").GetString() != "ok" ||
                json.RootElement.GetProperty("fixture").GetString() != "REQVioraLiveAcceptance")
                throw new InvalidDataException();
        });
    }

    [LiveProviderFact("stitch")]
    public async Task Stitch_generates_retrieves_and_imports_screen()
    {
        RequireOptIn("stitch");
        var settings = Options.Create(new StitchOptions
        {
            Enabled = true,
            ApiKey = Required("STITCH_API_KEY"),
            TimeoutSeconds = 300
        });
        using var http = Client();
        var service = new StitchDesignService(new StitchMcpClient(http, settings),
            new AssetClientFactory(), new EphemeralDataProtectionProvider(), settings);
        var project = Guid.NewGuid();
        StitchScreen? design = null;
        await Stage("Stitch capability discovery", async () =>
        {
            var capabilities = await service.ProbeAsync(default);
            if (!capabilities.Contains("generate") || !capabilities.Contains("retrieve"))
                throw new InvalidDataException();
        });
        await Stage("Stitch screen generation", async () =>
        {
            var screens = await service.GenerateAsync(project,
                "Synthetic demo only: create one mobile library screen with heading, search input and an Open button.",
                "MOBILE", default);
            if (screens.Length == 0 || string.IsNullOrWhiteSpace(screens[0].DesignRef))
                throw new InvalidDataException();
            design = screens[0];
        });
        var reference = design!.DesignRef;
        await Stage("Stitch screen retrieval", async () =>
        {
            var retrieved = await service.RetrieveAsync(project, reference, default);
            if (retrieved.DesignRef != reference || string.IsNullOrWhiteSpace(retrieved.Name))
                throw new InvalidDataException();
        });
        await Stage("Stitch HTML retrieval and editable component mapping", async () =>
        {
            var imported = await service.ImportAsync(project, reference, default);
            if (!imported.Generated || imported.Elements.Length == 0 ||
                imported.Elements.Any(element => !imported.Properties.ContainsKey(element)))
                throw new InvalidDataException();
        });
    }

    private async Task Stage(string stage, Func<Task> operation)
    {
        try
        {
            await operation();
            output.WriteLine(stage + ": PASS");
        }
        catch (ExternalProviderException exception)
        {
            // Only application-generated error codes, never provider bodies or inner exceptions.
            var code = exception.Code;
            if (code.Length > 80 || code.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
                code = "UNCLASSIFIED";
            // Only the fixed diagnostic vocabulary (or a numeric HTTP status) may leave the test.
            var reason = "";
            if (code == "STITCH_ASSET_UNAVAILABLE")
            {
                const string prefix = "Stitch HTML unavailable (";
                if (exception.Message.StartsWith(prefix, StringComparison.Ordinal) &&
                    exception.Message.EndsWith(").", StringComparison.Ordinal))
                {
                    var candidate = exception.Message[prefix.Length..^2];
                    if (candidate is "MISSING_URL" or "SIGN_IN_REQUIRED" or "UNSUPPORTED_HOST" or
                        "REDIRECT_LIMIT" or "INVALID_REDIRECT" or "UNSUPPORTED_CONTENT_TYPE" or "NOT_HTML" ||
                        IsSafeAssetHttpResult(candidate))
                        reason = "; " + candidate;
                }
            }
            throw new XunitException(stage + ": FAIL (" + code + reason + ")");
        }
        catch (Exception)
        {
            throw new XunitException(stage + ": FAIL (unexpected response or connection error)");
        }
    }

    private static bool IsSafeAssetHttpResult(string candidate) =>
        candidate.Length >= 8 && candidate.StartsWith("HTTP_", StringComparison.Ordinal) &&
        candidate[5..8].All(char.IsAsciiDigit) &&
        candidate[8..] is "" or "_LINK_MISSING" or "_LINK_UNCHANGED" or "_AFTER_REFRESH";

    private static string Required(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value))
            throw new XunitException("Missing authorized configuration: " + name);
        return value;
    }

    private static void RequireOptIn(string provider)
    {
        if (Environment.GetEnvironmentVariable("REQVIORA_LIVE_PROVIDER") != provider)
            throw new XunitException("Live provider acceptance was not explicitly enabled.");
    }

    private static HttpClient Client() => new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    }) { Timeout = Timeout.InfiniteTimeSpan };

    private sealed class AssetClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => name == "StitchAssets"
            ? Client() : throw new InvalidOperationException();
    }
}
