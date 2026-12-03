using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace Reqviora.Infrastructure.Services;

public sealed class LegacyStitchDesignService(HttpClient http, IConfiguration configuration)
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
}
