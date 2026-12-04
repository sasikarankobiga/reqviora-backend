using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace Reqviora.Infrastructure.Services;

public sealed record StitchScreen(string DesignRef, string Name);
public sealed record StitchStudioScreen(string Id, string Name, string[] Features, string[] Elements,
    IReadOnlyDictionary<string, StitchStudioComponent> Properties, bool Generated);
public sealed record StitchStudioComponent(string Kind, string Label);

public sealed class StitchDesignService(StitchMcpClient mcp, IHttpClientFactory clients,
    IDataProtectionProvider protection, IOptions<StitchOptions> options)
{
    private readonly IDataProtector _references = protection.CreateProtector("Reqviora.Stitch.DesignReference.v1");
    public bool Configured => options.Value.Configured;

    public Task<string[]> ProbeAsync(CancellationToken ct) => mcp.ExecuteAsync(async (session, token) =>
    {
        var tools = (await session.ListToolsAsync(token)).ToHashSet(StringComparer.Ordinal);
        var capabilities = new List<string>();
        if (tools.Contains("create_project") && tools.Contains("generate_screen_from_text"))
            capabilities.Add("generate");
        if (tools.Contains("generate_variants")) capabilities.Add("regenerate");
        if (tools.Contains("get_screen")) capabilities.Add("retrieve");
        return capabilities.ToArray();
    }, ct);

    public Task<StitchScreen[]> GenerateAsync(Guid projectId, string prompt, string device, CancellationToken ct) =>
        mcp.ExecuteAsync(async (session, token) =>
        {
            // Each initial generation gets a separate provider project. Its ID stays server-controlled.
            var project = await session.CallAsync("create_project", new { title = $"REQVIORA {projectId:N}" }, token);
            var providerProject = ProjectName(project);
            var result = await session.CallAsync("generate_screen_from_text",
                new { projectId = providerProject, prompt, deviceType = device }, token);
            return Screens(projectId, providerProject, result);
        }, ct);

    public Task<StitchScreen[]> RegenerateAsync(Guid projectId, string designRef, string prompt, string device,
        CancellationToken ct)
    {
        var reference = ReadReference(projectId, designRef);
        return mcp.ExecuteAsync(async (session, token) =>
        {
            var result = await session.CallAsync("generate_variants", new
            {
                projectId = reference.ProviderProject,
                selectedScreenIds = new[] { reference.Screen },
                prompt,
                deviceType = device,
                variantOptions = new { variantCount = 1, creativeRange = "REFINE" }
            }, token);
            return Screens(projectId, reference.ProviderProject, result);
        }, ct);
    }

    public Task<StitchScreen> RetrieveAsync(Guid projectId, string designRef, CancellationToken ct)
    {
        var reference = ReadReference(projectId, designRef);
        return mcp.ExecuteAsync(async (session, token) =>
            new StitchScreen(designRef, Title(await GetAsync(session, reference, token))), ct);
    }

    public Task<StitchStudioScreen> ImportAsync(Guid projectId, string designRef, CancellationToken ct)
    {
        var reference = ReadReference(projectId, designRef);
        return mcp.ExecuteAsync(async (session, token) =>
        {
            var screen = await GetAsync(session, reference, token);
            var value = screen.TryGetProperty("htmlCode", out var asset) && asset.ValueKind == JsonValueKind.Object &&
                asset.TryGetProperty("downloadUrl", out var url) && url.ValueKind == JsonValueKind.String
                ? url.GetString() : null;
            using var assets = clients.CreateClient("StitchAssets");
            var html = await DownloadHtmlAsync(assets, value, token);
            var key = Convert.ToHexStringLower(SHA256.HashData(
                Encoding.UTF8.GetBytes($"{projectId:N}/{reference.ProviderProject}/{reference.Screen}")))[..24];
            return await MapHtmlAsync(key, Title(screen), html, token);
        }, ct);
    }

    // Redirects are resolved manually. The configured client has no automatic redirects, cookies,
    // credentials or loggers; neither signed URLs nor provider response bodies are exposed.
    internal static async Task<string> DownloadHtmlAsync(HttpClient assets, string? value, CancellationToken ct)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
            throw AssetFailure("MISSING_URL");
        for (var hop = 0; hop <= 3; hop++)
        {
            if (!AllowedAssetUri(uri))
                throw AssetFailure(uri.IdnHost == "accounts.google.com" ? "SIGN_IN_REQUIRED" : "UNSUPPORTED_HOST");
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.ParseAdd("text/html");
            request.Headers.Accept.ParseAdd("application/octet-stream");
            request.Headers.Accept.ParseAdd("text/plain;q=0.8");
            using var response = await assets.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                if (hop == 3) throw AssetFailure("REDIRECT_LIMIT");
                var location = response.Headers.Location;
                if (location is null || !Uri.TryCreate(uri, location, out var next))
                    throw AssetFailure("INVALID_REDIRECT");
                uri = next;
                continue;
            }
            if (!response.IsSuccessStatusCode)
                throw AssetFailure($"HTTP_{(int)response.StatusCode}");
            var media = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
            if (media is not ("text/html" or "application/octet-stream" or "text/plain"))
                throw AssetFailure("UNSUPPORTED_CONTENT_TYPE");
            var html = await ExternalProviderProtocol.ReadBoundedAsync(response.Content, "Stitch", 500_000, ct);
            // Some storage endpoints label HTML as plain text. Do not accept arbitrary text or JSON.
            if (!html.TrimStart().StartsWith('<'))
                throw AssetFailure("NOT_HTML");
            return html;
        }
        throw AssetFailure("REDIRECT_LIMIT");
    }

    private static bool AllowedAssetUri(Uri uri) =>
        uri.IsAbsoluteUri && uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        uri.IdnHost is ("storage.googleapis.com" or "stitch.googleapis.com" or "stitch.google.com" or
            "stitch.withgoogle.com" or "contribution.usercontent.google.com");

    private static ExternalProviderException AssetFailure(string reason) =>
        new("STITCH_ASSET_UNAVAILABLE", $"Stitch HTML unavailable ({reason}).");

    public static async Task<StitchStudioScreen> MapHtmlAsync(string key, string title, string html, CancellationToken ct)
    {
        // The standalone parser does not load resources. Only allowlisted element kinds and plain text leave the backend.
        var document = await new HtmlParser().ParseDocumentAsync(html, ct);
        var components = new Dictionary<string, StitchStudioComponent>(StringComparer.Ordinal);
        foreach (var element in document.QuerySelectorAll("h1,h2,h3,button,input,select,textarea,img,nav,table,dialog"))
        {
            if (components.Count >= 80) break;
            var kind = element.LocalName switch
            {
                "button" => "Button", "select" => "Dropdown", "img" => "Image", "nav" => "Navigation",
                "table" => "Table", "dialog" => "Modal",
                "input" when element.GetAttribute("type") is "hidden" or "password" => null,
                "input" when element.GetAttribute("type") == "checkbox" => "Checkbox",
                "input" when element.GetAttribute("type") == "search" => "Search",
                "input" or "textarea" => "Input",
                _ => "Header"
            };
            if (kind is null) continue;
            var text = element.LocalName switch
            {
                "img" => element.GetAttribute("alt"),
                "input" or "textarea" => element.GetAttribute("placeholder"),
                "button" or "h1" or "h2" or "h3" => element.TextContent,
                _ => element.GetAttribute("aria-label")
            };
            var label = kind;
            for (var index = 2; components.ContainsKey(label); index++) label = $"{kind} {index}";
            components.Add(label, new(kind, CleanText(text, 160)));
        }
        if (components.Count == 0)
            throw new ExternalProviderException("STITCH_EMPTY_IMPORT", "The design has no supported Studio components.");
        return new($"stitch-{key}", title, [], components.Keys.ToArray(), components, true);
    }

    private static async Task<JsonElement> GetAsync(StitchMcpClient.Session session, ProviderReference reference,
        CancellationToken ct)
    {
        var name = $"projects/{reference.ProviderProject}/screens/{reference.Screen}";
        var result = await session.GetScreenAsync(reference.ProviderProject, reference.Screen, ct);
        if (result.GetProperty("name").GetString() != name) throw new JsonException();
        return result;
    }

    private StitchScreen[] Screens(Guid projectId, string providerProject, JsonElement result)
    {
        var screens = result.GetProperty("outputComponents").EnumerateArray()
            .Where(part => part.TryGetProperty("design", out var design) && design.ValueKind == JsonValueKind.Object &&
                design.TryGetProperty("screens", out var children) && children.ValueKind == JsonValueKind.Array)
            .SelectMany(part => part.GetProperty("design").GetProperty("screens").EnumerateArray()).Take(21).ToArray();
        if (screens.Length is 0 or > 20) throw new JsonException();
        return screens.Select(screen =>
        {
            var id = ResourceId(screen.GetProperty("name").GetString(), $"projects/{providerProject}/screens/");
            return new StitchScreen(_references.Protect(JsonSerializer.Serialize(
                new ProviderReference(projectId, providerProject, id))), Title(screen));
        }).ToArray();
    }

    private ProviderReference ReadReference(Guid projectId, string designRef)
    {
        try
        {
            var reference = JsonSerializer.Deserialize<ProviderReference>(_references.Unprotect(designRef));
            if (reference?.ProjectId == projectId) return reference;
        }
        catch (Exception error) when (error is CryptographicException or FormatException or JsonException) { }
        throw new KeyNotFoundException("Design reference is unavailable for this project.");
    }

    internal static string ProjectName(JsonElement project) =>
        ResourceId(project.GetProperty("name").GetString(), "projects/");

    private static string ResourceId(string? name, string prefix)
    {
        if (name is null || !name.StartsWith(prefix, StringComparison.Ordinal)) throw new JsonException();
        var id = name[prefix.Length..];
        if (id.Length is < 1 or > 128 ||
            id.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('-' or '_')))
            throw new JsonException();
        return id;
    }

    private static string Title(JsonElement screen) => screen.TryGetProperty("title", out var title) &&
        CleanText(title.GetString(), 120) is { Length: > 0 } value ? value : "Stitch design";

    private static string CleanText(string? text, int length) =>
        new string((text ?? "").Where(character => !char.IsControl(character)).Take(length).ToArray()).Trim();

    private sealed record ProviderReference(Guid ProjectId, string ProviderProject, string Screen);
}
