using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Infrastructure.Tests;

public sealed partial class StitchDesignTests
{
    [Theory]
    [InlineData("name", false)]
    [InlineData("ids", false)]
    [InlineData("legacy", false)]
    [InlineData("name", true)]
    public async Task Uses_google_tools_and_returns_project_scoped_editable_components(string schemaKind, bool refresh)
    {
        var calls = new List<string>();
        var handler = new Handler(async (request, ct) =>
        {
            Assert.Equal("https://stitch.googleapis.com/mcp", request.RequestUri!.AbsoluteUri);
            Assert.Equal("test-only", request.Headers.GetValues("X-Goog-Api-Key").Single());
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var root = json.RootElement;
            var method = root.GetProperty("method").GetString()!;
            if (method != "initialize")
                Assert.Equal("stitch-test-session", request.Headers.GetValues("Mcp-Session-Id").Single());
            if (method == "notifications/initialized") return new(HttpStatusCode.Accepted);
            var id = root.GetProperty("id").GetInt32();
            if (method == "initialize")
            {
                var initialized = Rpc(id, """{"protocolVersion":"2025-03-26","capabilities":{"tools":{}}}""");
                initialized.Headers.Add("Mcp-Session-Id", "stitch-test-session");
                return initialized;
            }
            if (method == "tools/list")
            {
                var properties = schemaKind switch
                {
                    "name" => """{"name":{"type":"string"}}""",
                    "ids" => """{"projectId":{"type":"string"},"screenId":{"type":"string"}}""",
                    _ => """{"name":{"type":"string"},"projectId":{"type":"string"},"screenId":{"type":"string"}}"""
                };
                var required = schemaKind switch
                {
                    "name" => """["name"]""",
                    "ids" => """["projectId","screenId"]""",
                    _ => """["name","projectId","screenId"]"""
                };
                return Rpc(id, "{\"tools\":[{\"name\":\"get_screen\",\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":" +
                    properties + ",\"required\":" + required + "}}]}");
            }
            var call = root.GetProperty("params");
            var name = call.GetProperty("name").GetString()!;
            var arguments = call.GetProperty("arguments");
            calls.Add(name);
            if (name is not ("create_project" or "get_screen"))
                Assert.Equal("p-1", arguments.GetProperty("projectId").GetString());
            if (name == "get_screen")
            {
                Assert.Equal(schemaKind == "name" ? 1 : schemaKind == "ids" ? 2 : 3, arguments.EnumerateObject().Count());
                if (schemaKind != "ids")
                    Assert.Equal("projects/p-1/screens/s-1", arguments.GetProperty("name").GetString());
                if (schemaKind != "name")
                {
                    Assert.Equal("p-1", arguments.GetProperty("projectId").GetString());
                    Assert.Equal("s-1", arguments.GetProperty("screenId").GetString());
                }
            }
            if (name == "generate_variants")
                Assert.Equal("s-1", arguments.GetProperty("selectedScreenIds")[0].GetString());
            return name switch
            {
                "create_project" => Rpc(id, """{"structuredContent":{"name":"projects/p-1"}}"""),
                "generate_screen_from_text" => Rpc(id,
                    """{"structuredContent":{"outputComponents":[{"design":{"screens":[{"name":"projects/p-1/screens/s-1","title":"Library"}]}}]}}""", sse: true),
                "generate_variants" => Rpc(id,
                    """{"structuredContent":{"outputComponents":[{"design":{"screens":[{"name":"projects/p-1/screens/s-2","title":"Library variant"}]}}]}}"""),
                "get_screen" => ScreenResponse(id, calls.Count(value => value == "get_screen")),
                _ => throw new InvalidOperationException()
            };
        });
        var assets = new Handler((request, _) =>
        {
            Assert.Equal("storage.googleapis.com", request.RequestUri!.Host);
            Assert.False(request.Headers.Contains("X-Goog-Api-Key"));
            Assert.False(request.Headers.Contains("Mcp-Session-Id"));
            Assert.Null(request.Headers.Authorization);
            Assert.False(request.Headers.Contains("Cookie"));
            if (refresh && request.RequestUri.Query == "?revision=1")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""<h1>Library</h1><input type=search placeholder="Search books"><button onclick="bad()">Open</button><script>secret()</script>""",
                    Encoding.UTF8, "text/html")
            });
        });
        var options = Options.Create(new StitchOptions { Enabled = true, ApiKey = "test-only" });
        var service = new StitchDesignService(new(new HttpClient(handler), options), new Assets(assets),
            new EphemeralDataProtectionProvider(), options);
        var project = Guid.NewGuid();
        var design = Assert.Single(await service.GenerateAsync(project, "Library", "MOBILE", default));
        Assert.Equal("Library", design.Name);
        var variant = Assert.Single(await service.RegenerateAsync(project, design.DesignRef, "Larger text", "MOBILE", default));
        Assert.NotEqual(design.DesignRef, variant.DesignRef);
        await Assert.ThrowsAsync<KeyNotFoundException>(async () =>
            await service.RetrieveAsync(Guid.NewGuid(), design.DesignRef, default));
        var imported = await service.ImportAsync(project, design.DesignRef, default);
        Assert.Equal(new[] { "Header", "Search", "Button" }, imported.Elements);
        Assert.Equal("Search books", imported.Properties["Search"].Label);
        Assert.Equal("Open", imported.Properties["Button"].Label);
        var expected = new List<string> { "create_project", "generate_screen_from_text", "generate_variants", "get_screen" };
        if (refresh) expected.Add("get_screen");
        Assert.Equal(expected, calls);
    }

    [Fact]
    public async Task Asset_download_follows_only_allowlisted_redirects_and_accepts_plain_text_html()
    {
        var calls = 0;
        using var client = new HttpClient(new Handler((request, _) =>
        {
            Assert.Null(request.Headers.Authorization);
            Assert.False(request.Headers.Contains("X-Goog-Api-Key"));
            calls++;
            if (calls == 1)
            {
                Assert.Equal("contribution.usercontent.google.com", request.RequestUri!.Host);
                var redirect = new HttpResponseMessage(HttpStatusCode.Found);
                redirect.Headers.Location = new Uri("https://storage.googleapis.com/fixture/index.html?signature=test");
                return Task.FromResult(redirect);
            }
            Assert.Equal("storage.googleapis.com", request.RequestUri!.Host);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("<h1>Library</h1>", Encoding.UTF8, "text/plain")
            });
        }));
        var html = await StitchHtmlAssetClient.ReadAsync(client,
            "https://contribution.usercontent.google.com/download?signature=fixture", default);
        Assert.Equal("<h1>Library</h1>", html);
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData("https://accounts.google.com/ServiceLogin?secret=fixture", "SIGN_IN_REQUIRED")]
    [InlineData("https://unknown.example/secret", "UNSUPPORTED_HOST")]
    [InlineData("http://storage.googleapis.com/fixture", "UNSUPPORTED_HOST")]
    [InlineData("https://user@storage.googleapis.com/fixture", "UNSUPPORTED_HOST")]
    [InlineData("https://storage.googleapis.com:8443/fixture", "UNSUPPORTED_HOST")]
    public async Task Asset_download_blocks_unsafe_redirects_before_request(string target, string reason)
    {
        var calls = 0;
        using var client = new HttpClient(new Handler((_, _) =>
        {
            calls++;
            var redirect = new HttpResponseMessage(HttpStatusCode.Found);
            redirect.Headers.Location = new Uri(target);
            return Task.FromResult(redirect);
        }));
        var error = await Assert.ThrowsAsync<ExternalProviderException>(() =>
            StitchHtmlAssetClient.ReadAsync(client, "https://storage.googleapis.com/fixture", default));
        Assert.Equal("STITCH_ASSET_UNAVAILABLE", error.Code);
        Assert.Equal($"Stitch HTML unavailable ({reason}).", error.Message);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "text/html", "<h1>secret</h1>", "HTTP_403")]
    [InlineData(HttpStatusCode.OK, "application/json", "{}", "UNSUPPORTED_CONTENT_TYPE")]
    [InlineData(HttpStatusCode.OK, "text/plain", "private provider text", "NOT_HTML")]
    public async Task Asset_download_reports_safe_failure_reason(HttpStatusCode status, string media, string body, string reason)
    {
        using var client = new HttpClient(new Handler((_, _) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, media) })));
        var error = await Assert.ThrowsAsync<ExternalProviderException>(() =>
            StitchHtmlAssetClient.ReadAsync(client, "https://storage.googleapis.com/fixture?secret=fixture", default));
        Assert.Equal("STITCH_ASSET_UNAVAILABLE", error.Code);
        Assert.Equal($"Stitch HTML unavailable ({reason}).", error.Message);
    }

    [Fact]
    public async Task Asset_redirect_loop_is_bounded()
    {
        var calls = 0;
        using var client = new HttpClient(new Handler((_, _) =>
        {
            calls++;
            var response = new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location = new Uri("/fixture", UriKind.Relative);
            return Task.FromResult(response);
        }));
        var error = await Assert.ThrowsAsync<ExternalProviderException>(() =>
            StitchHtmlAssetClient.ReadAsync(client, "https://storage.googleapis.com/fixture", default));
        Assert.Equal("Stitch HTML unavailable (REDIRECT_LIMIT).", error.Message);
        Assert.Equal(4, calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "STITCH_HTTP_429")]
    [InlineData(HttpStatusCode.Forbidden, "STITCH_HTTP_403")]
    [InlineData(HttpStatusCode.OK, "STITCH_INVALID_RESPONSE")]
    public async Task Provider_errors_are_sanitized_and_mutations_are_not_retried(HttpStatusCode status, string code)
    {
        var calls = 0;
        var handler = new Handler(async (request, ct) =>
        {
            calls++;
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            return body.RootElement.GetProperty("method").GetString() switch
            {
                "initialize" => Rpc(1, """{"protocolVersion":"2025-03-26"}"""),
                "notifications/initialized" => new(HttpStatusCode.Accepted),
                _ when status == HttpStatusCode.OK => new(status)
                {
                    Content = new StringContent("""
                        {"jsonrpc":"2.0","id":2,"error":{"message":"private provider details"},"result":{}}
                        """, Encoding.UTF8, "application/json")
                },
                _ => new(status) { Content = new StringContent("private provider details") }
            };
        });
        var options = Options.Create(new StitchOptions { Enabled = true, ApiKey = "test-only" });
        var service = new StitchDesignService(new(new HttpClient(handler), options), new Assets(handler),
            new EphemeralDataProtectionProvider(), options);
        var error = await Assert.ThrowsAsync<ExternalProviderException>(() =>
            service.GenerateAsync(Guid.NewGuid(), "Library", "MOBILE", default));
        Assert.Equal(code, error.Code);
        Assert.DoesNotContain("private provider details", error.Message);
        Assert.Equal(3, calls);
    }

    private static HttpResponseMessage ScreenResponse(int id, int read)
    {
        var screen = JsonSerializer.Serialize(new
        {
            name = "projects/p-1/screens/s-1",
            title = "Library",
            htmlCode = new { downloadUrl = $"https://storage.googleapis.com/fixture/index.html?revision={read}" }
        });
        return Rpc(id, JsonSerializer.Serialize(new { content = new[] { new { type = "text", text = screen } } }));
    }

    private static HttpResponseMessage Rpc(int id, string result, bool sse = false)
    {
        var json = $"{{\"jsonrpc\":\"2.0\",\"id\":{id},\"result\":{result}}}";
        return new(HttpStatusCode.OK)
        {
            Content = new StringContent(sse ? $"event: message\ndata: {json}\n\n" : json,
                Encoding.UTF8, sse ? "text/event-stream" : "application/json")
        };
    }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(request, ct);
    }

    private sealed class Assets(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
