using System.Text.Json;
using Reqviora.Application.Features.UIGeneration;
using Reqviora.Application.Features.UIGeneration.Blueprint.Models;
using Xunit;

namespace Reqviora.Application.Tests;

public sealed class StudioBlueprintProjectionTests
{
    [Theory]
    [InlineData("studio-v7.1")]
    [InlineData("studio-v8.0")]
    [InlineData("studio-v8.2")]
    public void Maps_stable_ids_and_navigation_without_inventing_confirmation(string version)
    {
        using var studio = JsonDocument.Parse($$"""
            {"schemaVersion":"{{version}}","target":"Mobile","approved":true,
             "screens":[
                {"id":"sc-1","name":"Welcome","features":["Quick links"],"elements":["Primary button"]},
                {"id":"sc-2","name":"Catalogue","features":["Search books"],"elements":["Search"]}
             ],"rules":[{"screenId":"sc-1","source":"Primary button","action":"Navigate","target":"sc-2"}]}
            """);
        var projectId = Guid.NewGuid();
        var preview = StudioBlueprintProjection.Map(projectId, 7, studio.RootElement, new BlueprintDocument());
        Assert.Equal("studio-blueprint-v1", preview.MappingVersion);
        Assert.Equal("draft", preview.Blueprint.Lifecycle);
        Assert.Equal(7, preview.Blueprint.Revision);
        Assert.Equal("mobile", Assert.Single(preview.Blueprint.TargetPlatforms));
        Assert.Empty(preview.Blueprint.Requirements);
        Assert.NotEmpty(preview.Issues);
        var edge = Assert.Single(preview.Blueprint.Navigation);
        Assert.Equal(preview.Blueprint.Screens[0].Id, edge.SourceScreenId);
        Assert.Equal(preview.Blueprint.Screens[1].Id, edge.TargetScreenId);
        Assert.Equal(edge.Id, Assert.Single(StudioBlueprintProjection.Map(
            projectId, 8, studio.RootElement, null).Blueprint.Navigation).Id);
    }

    [Fact]
    public void Flags_unsupported_components_and_dangling_routes()
    {
        using var studio = JsonDocument.Parse("""
            {"schemaVersion":"studio-v8.2","targets":["Web"],
             "screens":[{"id":"sc-1","name":"Home","elements":["Custom widget"]}],
             "rules":[{"screenId":"sc-1","source":"Custom widget","action":"Navigate","target":"missing"}]}
            """);
        var preview = StudioBlueprintProjection.Map(Guid.NewGuid(), 1, studio.RootElement, null);
        Assert.Empty(preview.Blueprint.Navigation);
        Assert.Contains(preview.Issues, issue => issue.Code == "STUDIO_UNMAPPED_COMPONENT");
        Assert.Contains(preview.Issues, issue => issue.Code == "STUDIO_UNMAPPED_RULE");
    }

    [Fact]
    public void Rejects_unknown_versions()
    {
        using var studio = JsonDocument.Parse("""{"schemaVersion":"future"}""");
        Assert.Throws<ArgumentException>(() =>
            StudioBlueprintProjection.Map(Guid.NewGuid(), 1, studio.RootElement, null));
    }
}
