 Varmitha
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

    public Task<string[]> ProbeAsync(CancellationToken ct) => ExecuteAsync(async (session, token) =>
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
        ExecuteAsync(async (session, token) =>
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
        return ExecuteAsync(async (session, token) =>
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
        return ExecuteAsync(async (session, token) =>
            new StitchScreen(designRef, Title(await GetAsync(session, reference, token))), ct);
    }

    public Task<StitchStudioScreen> ImportAsync(Guid projectId, string designRef, CancellationToken ct)
    {
        var reference = ReadReference(projectId, designRef);
        return ExecuteAsync(async (session, token) =>
        {
            var screen = await GetAsync(session, reference, token);
            var value = screen.GetProperty("htmlCode").GetProperty("downloadUrl").GetString();
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                uri.IdnHost is not ("storage.googleapis.com" or "stitch.googleapis.com" or "stitch.google.com" or
                    "stitch.withgoogle.com" or "contribution.usercontent.google.com"))
                throw new ExternalProviderException("STITCH_ASSET_UNAVAILABLE", "Stitch HTML host is unsupported.");

            using var assets = clients.CreateClient("StitchAssets");
            using var response = await assets.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token);
            if (!response.IsSuccessStatusCode ||
                response.Content.Headers.ContentType?.MediaType is not ("text/html" or "application/octet-stream"))
                throw new ExternalProviderException("STITCH_ASSET_UNAVAILABLE", "Stitch HTML could not be retrieved.");
            var html = await ExternalProviderProtocol.ReadBoundedAsync(response.Content, "Stitch", 500_000, token);
            var key = Convert.ToHexStringLower(SHA256.HashData(
                Encoding.UTF8.GetBytes($"{projectId:N}/{reference.ProviderProject}/{reference.Screen}")))[..24];
            return await MapHtmlAsync(key, Title(screen), html, token);
        }, ct);
    }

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

    private async Task<T> ExecuteAsync<T>(Func<StitchMcpClient.Session, CancellationToken, Task<T>> action, CancellationToken ct)
    {
        if (!Configured)
            throw new ExternalProviderException("STITCH_UNAVAILABLE", "Stitch requires authorized configuration.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(options.Value.TimeoutSeconds, 10, 600)));
        try { return await action(await mcp.ConnectAsync(deadline.Token), deadline.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ExternalProviderException("STITCH_TIMEOUT", "Stitch timed out.");
        }
        catch (HttpRequestException)
        {
            throw new ExternalProviderException("STITCH_UNAVAILABLE", "Stitch could not be reached.");
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new ExternalProviderException("STITCH_INVALID_RESPONSE", "Stitch returned an invalid design response.");
        }
    }

    private static async Task<JsonElement> GetAsync(StitchMcpClient.Session session, ProviderReference reference,
        CancellationToken ct)
    {
        var name = $"projects/{reference.ProviderProject}/screens/{reference.Screen}";
        var result = await session.CallAsync("get_screen",
            new { projectId = reference.ProviderProject, screenId = reference.Screen, name }, ct);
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

    private static string ProjectName(JsonElement project) =>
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
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace Reqviora.Infrastructure.Services;

public sealed class StitchDesignService(HttpClient http, IConfiguration configuration)
{
    private static readonly Uri Endpoint = new("https://stitch.googleapis.com/mcp");
    public bool Enabled => configuration.GetValue("Stitch:Enabled", false) &&
        !string.IsNullOrWhiteSpace(configuration["Stitch:ApiKey"]);

    public sealed record Candidate(string ProviderProjectId, JsonElement[] Screens);

    public async Task<Candidate> GenerateAsync(string prompt, string device, CancellationToken ct)
    {
        if (!Enabled) throw new InvalidOperationException("Stitch unavailable.");
        if (string.IsNullOrWhiteSpace(prompt) || prompt.Length > 12000 ||
            device is not ("MOBILE" or "DESKTOP" or "TABLET"))
            throw new ArgumentException("Invalid design input.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(300));
        var token = timeout.Token;
        string? session = null;
        var version = "2025-03-26";
        var initialized = await SendAsync(new { jsonrpc = "2.0", id = 1, method = "initialize",
            @params = new { protocolVersion = version, capabilities = new { },
                clientInfo = new { name = "reqviora-backend", version = "1.0" } } }, 1);
        if (!initialized.TryGetProperty("protocolVersion", out var protocol) ||
            protocol.ValueKind != JsonValueKind.String ||
            protocol.GetString() is not ("2025-03-26" or "2025-06-18" or "2025-11-25"))
            throw new InvalidDataException("Unsupported Stitch protocol.");
        version = protocol.GetString()!;
        await SendAsync(new { jsonrpc = "2.0", method = "notifications/initialized" }, null);
        var created = await CallAsync("create_project", new { title = "REQVIORA " + Guid.NewGuid().ToString("N") }, 2);
        if (!created.TryGetProperty("name", out var resource) || resource.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("Missing Stitch project reference.");
        var parts = resource.GetString()!.Split('/');
        if (parts.Length != 2 || parts[0] != "projects" || parts[1].Length is < 1 or > 128 ||
            !parts[1].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new InvalidDataException("Invalid Stitch project reference.");
        var generated = await CallAsync("generate_screen_from_text", new
            { projectId = parts[1], prompt, deviceType = device }, 3);
        return new(parts[1], ExtractScreens(generated));

        async Task<JsonElement> CallAsync(string name, object arguments, int id) =>
            Unwrap(await SendAsync(new { jsonrpc = "2.0", id, method = "tools/call",
                @params = new { name, arguments } }, id));

        async Task<JsonElement> SendAsync(object payload, int? id)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint) { Content = JsonContent.Create(payload) };
            request.Headers.Add("X-Goog-Api-Key", configuration["Stitch:ApiKey"]);
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.Accept.ParseAdd("text/event-stream");
            if (session is not null) request.Headers.Add("Mcp-Session-Id", session);
            request.Headers.Add("MCP-Protocol-Version", version);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();
            if (response.Headers.TryGetValues("Mcp-Session-Id", out var values)) session = values.SingleOrDefault();
            if (!id.HasValue) return default;
            await using var stream = await response.Content.ReadAsStreamAsync(token);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
            {
                var data = new StringBuilder();
                var total = 0;
                while (await reader.ReadLineAsync(token) is { } line)
                {
                    total = checked(total + line.Length + 1);
                    if (total > 2_000_000) throw new InvalidDataException("Stitch response too large.");
                    if (line.StartsWith("data:", StringComparison.Ordinal))
                        data.AppendLine(line[5..].TrimStart());
                    else if (line.Length == 0 && data.Length > 0)
                    {
                        using var parsed = JsonDocument.Parse(data.ToString());
                        data.Clear();
                        if (Matches(parsed.RootElement, id.Value)) return Result(parsed.RootElement);
                    }
                }
                throw new InvalidDataException("Stitch stream ended without a result.");
            }
            var buffer = new char[4096];
            var body = new StringBuilder();
            int count;
            while ((count = await reader.ReadAsync(buffer.AsMemory(), token)) > 0)
            {
                if (body.Length + count > 2_000_000) throw new InvalidDataException("Stitch response too large.");
                body.Append(buffer, 0, count);
            }
            using var json = JsonDocument.Parse(body.ToString());
            if (!Matches(json.RootElement, id.Value)) throw new InvalidDataException("Unexpected Stitch reply.");
            return Result(json.RootElement);
        }
    }

    private static bool Matches(JsonElement value, int id) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty("id", out var actual) &&
        actual.ValueKind == JsonValueKind.Number && actual.TryGetInt32(out var number) && number == id;

    private static JsonElement Result(JsonElement value) =>
        !value.TryGetProperty("error", out _) && value.TryGetProperty("result", out var result) &&
        result.ValueKind == JsonValueKind.Object ? result.Clone() :
        throw new InvalidDataException("Stitch RPC failed.");

    public static JsonElement Unwrap(JsonElement result)
    {
        if (result.ValueKind != JsonValueKind.Object ||
            (result.TryGetProperty("isError", out var error) && error.ValueKind == JsonValueKind.True))
            throw new InvalidDataException("Stitch tool failed.");
        if (result.TryGetProperty("structuredContent", out var structured) && structured.ValueKind == JsonValueKind.Object)
            return structured.Clone();
        if (result.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
            foreach (var part in content.EnumerateArray())
                if (part.ValueKind == JsonValueKind.Object && part.TryGetProperty("type", out var type) &&
                    type.ValueKind == JsonValueKind.String && type.GetString() == "text" &&
                    part.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
                {
                    try
                    {
                        using var parsed = JsonDocument.Parse(text.GetString()!);
                        if (parsed.RootElement.ValueKind == JsonValueKind.Object) return parsed.RootElement.Clone();
                    }
                    catch (JsonException) { }
                }
        throw new InvalidDataException("Stitch returned no structured tool result.");
    }

    public static JsonElement[] ExtractScreens(JsonElement result)
    {
        var screens = new List<JsonElement>();
        if (result.ValueKind == JsonValueKind.Object && result.TryGetProperty("outputComponents", out var output) &&
            output.ValueKind == JsonValueKind.Array)
            foreach (var component in output.EnumerateArray())
                if (component.ValueKind == JsonValueKind.Object && component.TryGetProperty("design", out var design) &&
                    design.ValueKind == JsonValueKind.Object && design.TryGetProperty("screens", out var items) &&
                    items.ValueKind == JsonValueKind.Array)
                    foreach (var screen in items.EnumerateArray())
                        if (screen.ValueKind == JsonValueKind.Object) screens.Add(screen.Clone());
        if (screens.Count == 0 || screens.Count > 50) throw new InvalidDataException("No usable Stitch screens returned.");
        return screens.ToArray();
    }
 develop
}
