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
    [InlineData("valid", true)]
    [InlineData("legacy", true)]
    [InlineData("invalid-html", false)]
    [InlineData("rejected", false)]
    [InlineData("invalid-name", false)]
    [InlineData("unsupported-schema", false)]
    [InlineData("oversized", false)]
    public async Task Provider_file_download_respects_discovery_and_does_not_forward_credentials(
        string scenario, bool success)
    {
        var fileCalls = 0;
        var urlCalls = 0;
        var generated = 0;
        using var handler = new Handler(async (request, ct) =>
        {
            Assert.Equal("https://stitch.googleapis.com/mcp", request.RequestUri!.AbsoluteUri);
            Assert.Equal("test-only", request.Headers.GetValues("X-Goog-Api-Key").Single());
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var root = body.RootElement;
            var method = root.GetProperty("method").GetString();
            if (method == "notifications/initialized") return new(HttpStatusCode.Accepted);
            var id = root.GetProperty("id").GetInt32();
            if (method == "initialize") return Rpc(id, """{"protocolVersion":"2025-03-26"}""");
            if (method == "tools/list")
            {
                const string screenTool = """{"name":"get_screen","inputSchema":{"properties":{"name":{"type":"string"}},"required":["name"]}}""";
                const string fileTool = """{"name":"download_file","inputSchema":{"properties":{"name":{"type":"string"}},"required":["name"]}}""";
                const string wrongTool = """{"name":"download_file","inputSchema":{"properties":{"path":{"type":"string"}},"required":["path"]}}""";
                var tools = scenario == "legacy" ? screenTool : screenTool + "," +
                    (scenario == "unsupported-schema" ? wrongTool : fileTool);
                return Rpc(id, "{\"tools\":[" + tools + "]}");
            }

            var call = root.GetProperty("params");
            var name = call.GetProperty("name").GetString();
            if (name == "create_project")
                return Rpc(id, """{"structuredContent":{"name":"projects/p-1"}}""");
            if (name == "generate_screen_from_text")
            {
                generated++;
                return Rpc(id, """{"structuredContent":{"outputComponents":[{"design":{"screens":[{"name":"projects/p-1/screens/s-1","title":"Library"}]}}]}}""");
            }
            if (name == "get_screen")
            {
                Assert.Equal("projects/p-1/screens/s-1", call.GetProperty("arguments").GetProperty("name").GetString());
                return Rpc(id, JsonSerializer.Serialize(new
                {
                    structuredContent = new
                    {
                        name = "projects/p-1/screens/s-1", title = "Library",
                        htmlCode = new
                        {
                            name = scenario == "invalid-name" ? "https://untrusted.example/file" : "files/fixture",
                            downloadUrl = "https://storage.googleapis.com/fixture"
                        }
                    }
                }));
            }
            Assert.Equal("download_file", name);
            fileCalls++;
            Assert.Equal("files/fixture", call.GetProperty("arguments").GetProperty("name").GetString());
            if (scenario == "rejected") return Rpc(id, """{"isError":true}""");
            var html = scenario switch
            {
                "invalid-html" => "private provider text",
                "oversized" => "<h1>" + new string('x', 500_000) + "</h1>",
                _ => "<h1>Library</h1><button>Open</button><script>bad()</script>"
            };
            return Rpc(id, JsonSerializer.Serialize(new { structuredContent = new { html } }));
        });
        using var assets = new Handler((request, _) =>
        {
            urlCalls++;
            Assert.False(request.Headers.Contains("X-Goog-Api-Key"));
            Assert.Null(request.Headers.Authorization);
            Assert.False(request.Headers.Contains("Cookie"));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("<h1>Library</h1><button>Open</button>", Encoding.UTF8, "text/html")
            });
        });
        using var http = new HttpClient(handler, disposeHandler: false);
        var options = Options.Create(new StitchOptions { Enabled = true, ApiKey = "test-only" });
        var service = new StitchDesignService(new(http, options), new Assets(assets),
            new EphemeralDataProtectionProvider(), options);
        var project = Guid.NewGuid();
        var design = Assert.Single(await service.GenerateAsync(project, "Library", "MOBILE", default));
        if (success)
        {
            var imported = await service.ImportAsync(project, design.DesignRef, default);
            Assert.Equal(new[] { "Header", "Button" }, imported.Elements);
            Assert.Equal("Open", imported.Properties["Button"].Label);
        }
        else
        {
            var error = await Assert.ThrowsAsync<ExternalProviderException>(() =>
                service.ImportAsync(project, design.DesignRef, default));
            Assert.DoesNotContain("private provider text", error.Message);
        }
        Assert.Equal(scenario is "valid" or "invalid-html" or "rejected" or "oversized" ? 1 : 0, fileCalls);
        Assert.Equal(scenario == "legacy" ? 1 : 0, urlCalls);
        Assert.Equal(1, generated);
    }
}
