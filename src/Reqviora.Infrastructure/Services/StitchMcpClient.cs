using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Reqviora.Infrastructure.Services;

public sealed class StitchOptions
{
    public bool Enabled { get; set; }
    public string ApiKey { get; set; } = "";
    public int TimeoutSeconds { get; set; } = 180;
    public bool Configured => Enabled && !string.IsNullOrWhiteSpace(ApiKey);
}

public sealed class StitchMcpClient(HttpClient http, IOptions<StitchOptions> options, AiUsageRecorder? accounting = null)
{
    internal const string Endpoint = "https://stitch.googleapis.com/mcp";
    private const string InitialVersion = "2025-03-26";
    private const int MaxResponseCharacters = 2_000_000;

    internal async Task<T> ExecuteAsync<T>(Func<Session, CancellationToken, Task<T>> action, CancellationToken ct)
    {
        if (!options.Value.Configured)
            throw new ExternalProviderException("STITCH_UNAVAILABLE", "Stitch requires authorized configuration.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(options.Value.TimeoutSeconds, 10, 600)));
        try { return await action(await ConnectAsync(deadline.Token), deadline.Token); }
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

    public async Task<Session> ConnectAsync(CancellationToken ct)
    {
        var session = new Session(http, options.Value.ApiKey, accounting);
        await session.InitializeAsync(ct);
        return session;
    }

    public sealed class Session(HttpClient http, string apiKey, AiUsageRecorder? accounting = null)
    {
        private string? _sessionId;
        private string _version = InitialVersion;
        private int _nextId;

        internal async Task InitializeAsync(CancellationToken ct)
        {
            var result = await RequestAsync("initialize", new
            {
                protocolVersion = InitialVersion, capabilities = new { },
                clientInfo = new { name = "REQVIORA", version = "1.0" }
            }, ct);
            _version = result.GetProperty("protocolVersion").GetString() ?? throw InvalidResponse();
            if (_version is not (InitialVersion or "2025-06-18" or "2025-11-25"))
                throw InvalidResponse();

            using var request = Message(new { jsonrpc = "2.0", method = "notifications/initialized" });
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            RequireSuccess(response);
        }

        public async Task<JsonElement> CallAsync(string tool, object arguments, CancellationToken ct)
        {
            var result = await RequestAsync("tools/call", new { name = tool, arguments }, ct,
                trackUsage: tool is "generate_screen_from_text" or "generate_variants");
            if (result.TryGetProperty("isError", out var error) && error.ValueKind == JsonValueKind.True)
                throw new ExternalProviderException("STITCH_TOOL_FAILED", "Stitch rejected the design operation.");
            if (result.TryGetProperty("structuredContent", out var structured) && structured.ValueKind == JsonValueKind.Object)
                return structured;
            if (result.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
                foreach (var part in content.EnumerateArray())
                    if (part.TryGetProperty("type", out var type) && type.GetString() == "text" &&
                        part.TryGetProperty("text", out var text) && text.GetString() is { } payload)
                    {
                        using var document = Parse(payload);
                        if (document.RootElement.ValueKind == JsonValueKind.Object) return document.RootElement.Clone();
                    }
            throw InvalidResponse();
        }

        internal async Task<string[]> ListToolsAsync(CancellationToken ct) =>
            (await ListToolDefinitionsAsync(ct)).Select(tool => tool.GetProperty("name").GetString())
                .OfType<string>().ToArray();

        private async Task<JsonElement[]> ListToolDefinitionsAsync(CancellationToken ct)
        {
            var tools = new List<JsonElement>();
            string? cursor = null;
            for (var page = 0; page < 5; page++)
            {
                var result = await RequestAsync("tools/list",
                    cursor is null ? new { } : new { cursor }, ct);
                tools.AddRange(result.GetProperty("tools").EnumerateArray());
                if (!result.TryGetProperty("nextCursor", out var next) || (cursor = next.GetString()) is null)
                    return tools.ToArray();
            }
            throw InvalidResponse();
        }

        // Stitch has published both name-only and legacy ID-based get_screen contracts.
        // Use the current server's schema; never send undeclared arguments.
        internal async Task<JsonElement> GetScreenAsync(string projectId, string screenId, CancellationToken ct)
        {
            var tools = await ListToolDefinitionsAsync(ct);
            var matches = tools.Where(tool => tool.GetProperty("name").GetString() == "get_screen").ToArray();
            if (matches.Length != 1 ||
                !matches[0].TryGetProperty("inputSchema", out var schema) ||
                !schema.TryGetProperty("properties", out var properties) || properties.ValueKind != JsonValueKind.Object)
                throw UnsupportedScreenSchema();

            var required = schema.TryGetProperty("required", out var list)
                ? list.EnumerateArray().Select(value => value.GetString()).ToHashSet(StringComparer.Ordinal)
                : new HashSet<string?>(StringComparer.Ordinal);
            var arguments = new Dictionary<string, string>(StringComparer.Ordinal);
            var hasName = properties.TryGetProperty("name", out _);
            if (hasName)
                arguments.Add("name", $"projects/{projectId}/screens/{screenId}");
            if ((!hasName || required.Contains("projectId")) && properties.TryGetProperty("projectId", out _))
                arguments.Add("projectId", projectId);
            if ((!hasName || required.Contains("screenId")) && properties.TryGetProperty("screenId", out _))
                arguments.Add("screenId", screenId);
            if ((!hasName && !(arguments.ContainsKey("projectId") && arguments.ContainsKey("screenId"))) ||
                required.Any(key => key is null || !arguments.ContainsKey(key)))
                throw UnsupportedScreenSchema();

            return await CallAsync("get_screen", arguments, ct);
        }

        // Newer Stitch servers expose authenticated file downloads via MCP.
        // The name comes only from the verified screen response, never from a client URL.
        internal async Task<string?> TryDownloadHtmlAsync(JsonElement screen, CancellationToken ct)
        {
            if (!screen.TryGetProperty("htmlCode", out var asset) || asset.ValueKind != JsonValueKind.Object ||
                !asset.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(name.GetString()))
                return null;

            var resource = name.GetString()!;
            if (resource.Length > 512 || resource.Split('/').Any(segment =>
                    segment.Length == 0 || segment is "." or ".." ||
                    segment.Any(character => !char.IsAsciiLetterOrDigit(character) &&
                        character is not ('-' or '_' or '.'))))
                throw InvalidResponse();

            var tools = await ListToolDefinitionsAsync(ct);
            var matches = tools.Where(tool => tool.GetProperty("name").GetString() == "download_file").ToArray();
            if (matches.Length == 0) return null;
            if (matches.Length != 1 ||
                !matches[0].TryGetProperty("inputSchema", out var schema) ||
                !schema.TryGetProperty("properties", out var properties) ||
                properties.ValueKind != JsonValueKind.Object ||
                !properties.TryGetProperty("name", out var property) ||
                property.ValueKind != JsonValueKind.Object ||
                !property.TryGetProperty("type", out var type) || type.GetString() != "string" ||
                (schema.TryGetProperty("required", out var required) &&
                    (required.ValueKind != JsonValueKind.Array ||
                     required.EnumerateArray().Any(value => value.ValueKind != JsonValueKind.String ||
                         value.GetString() != "name"))))
                throw new ExternalProviderException("STITCH_ASSET_UNAVAILABLE", "Stitch file download contract is unsupported.");

            var result = await CallAsync("download_file", new { name = resource }, ct);
            if (!result.TryGetProperty("html", out var html) || html.ValueKind != JsonValueKind.String ||
                html.GetString() is not { Length: > 0 and <= 500_000 } value ||
                !value.TrimStart().StartsWith('<'))
                throw new ExternalProviderException("STITCH_ASSET_UNAVAILABLE", "Stitch returned no usable HTML file.");
            return value;
        }

        private static ExternalProviderException UnsupportedScreenSchema() =>
            new("STITCH_SCREEN_SCHEMA_UNSUPPORTED", "Stitch screen retrieval contract is unsupported.");

        private async Task<JsonElement> RequestAsync(string method, object parameters, CancellationToken ct, bool trackUsage = false)
        {
            var id = ++_nextId;
            using var request = Message(new { jsonrpc = "2.0", id, method, @params = parameters });
            await using var tracked = trackUsage && accounting is not null ? await accounting.StartAsync("stitch", ct) : null;
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (tracked is not null) tracked.HttpStatus = (int)response.StatusCode;
            RequireSuccess(response);
            if (method == "initialize" && response.Headers.TryGetValues("Mcp-Session-Id", out var headers))
                _sessionId = headers.Single();

            if (response.Content.Headers.ContentType?.MediaType == "application/json")
            {
                using var document = Parse(await ExternalProviderProtocol.ReadBoundedAsync(
                    response.Content, "Stitch", MaxResponseCharacters, ct));
                var result = Result(document.RootElement, id);
                if (tracked is not null) tracked.BodyRead = true;
                return result;
            }
            if (response.Content.Headers.ContentType?.MediaType != "text/event-stream")
                throw InvalidResponse();

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var reader = new StreamReader(stream);
            var line = new System.Text.StringBuilder();
            var data = new System.Text.StringBuilder();
            var buffer = new char[4096];
            var total = 0;
            int count;
            while ((count = await reader.ReadAsync(buffer.AsMemory(), ct)) > 0)
            {
                total += count;
                if (total > MaxResponseCharacters) throw InvalidResponse();
                for (var index = 0; index < count; index++)
                {
                    if (buffer[index] != '\n')
                    {
                        line.Append(buffer[index]);
                        continue;
                    }
                    var value = line.ToString().TrimEnd('\r');
                    line.Clear();
                    if (value.StartsWith("data:", StringComparison.Ordinal))
                        data.AppendLine(value[5..].TrimStart(' '));
                    if (value.Length != 0 || data.Length == 0) continue;
                    using var document = Parse(data.ToString());
                    data.Clear();
                    var root = document.RootElement;
                    if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("id", out var key) &&
                        key.ValueKind == JsonValueKind.Number && key.TryGetInt32(out var responseId) && responseId == id)
                    {
                        var result = Result(root, id);
                        if (tracked is not null) tracked.BodyRead = true;
                        return result;
                    }
                }
            }
            throw InvalidResponse();

        }

        private HttpRequestMessage Message(object body)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, Endpoint) { Content = JsonContent.Create(body) };
            request.Headers.Add("Accept", "application/json, text/event-stream");
            request.Headers.Add("X-Goog-Api-Key", apiKey);
            request.Headers.Add("MCP-Protocol-Version", _version);
            if (_sessionId is not null) request.Headers.Add("Mcp-Session-Id", _sessionId);
            return request;
        }

        private static JsonElement Result(JsonElement root, int id)
        {
            if (root.ValueKind != JsonValueKind.Object || root.TryGetProperty("error", out _) ||
                !root.TryGetProperty("id", out var key) ||
                key.ValueKind != JsonValueKind.Number || !key.TryGetInt32(out var actual) || actual != id ||
                !root.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Object)
                throw InvalidResponse();
            return result.Clone();
        }

        private static JsonDocument Parse(string text) => JsonDocument.Parse(text,
            new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 40 });

        private static void RequireSuccess(HttpResponseMessage response)
        {
            if (!response.IsSuccessStatusCode)
                throw new ExternalProviderException($"STITCH_HTTP_{(int)response.StatusCode}", "Stitch rejected the request.");
        }

        private static ExternalProviderException InvalidResponse() =>
            new("STITCH_INVALID_RESPONSE", "Stitch returned no usable response.");
    }
}
