using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Reqviora.Infrastructure.Services;

public sealed class StitchCandidateService(StitchMcpClient mcp, IOptions<StitchOptions> options)
{
    public bool Enabled => options.Value.Configured;

    public sealed record Candidate(string ProviderProjectId, JsonElement[] Screens);

    public Task<Candidate> GenerateAsync(string prompt, string device, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(prompt) || prompt.Length > 12000 ||
            device is not ("MOBILE" or "DESKTOP" or "TABLET"))
            throw new ArgumentException("Invalid design input.");

        return mcp.ExecuteAsync(async (session, token) =>
        {
            var project = await session.CallAsync("create_project",
                new { title = "REQVIORA " + Guid.NewGuid().ToString("N") }, token);
            var providerProjectId = StitchDesignService.ProjectName(project);
            var result = await session.CallAsync("generate_screen_from_text",
                new { projectId = providerProjectId, prompt, deviceType = device }, token);
            return new Candidate(providerProjectId, ExtractScreens(result));
        }, ct);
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
