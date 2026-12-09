using System.Text.Json;
using Reqviora.Application.Features.FeaturesAndScreens;
using Reqviora.Application.Features.RequirementReview;
using Reqviora.Application.Features.AIOrchestration;
using Xunit;

namespace Reqviora.Application.Tests;

public sealed class StudioBlueprintMapperTests
{
    private const string Draft = """
        {"targets":["Mobile","Web"],"screens":[
        {"id":"one","name":"First","features":["Continue"],"elements":["Continue"],"properties":{"Continue":{"kind":"Button"}}},
        {"id":"two","name":"Second","features":["Read"],"elements":["Read"],"properties":{"Read":{"kind":"Header"}}}
        ],"rules":[{"screenId":"one","source":"Continue","action":"Navigate","target":"two"}]}
        """;

    [Theory]
    [InlineData("Show / hide")]
    [InlineData("Enable / disable")]
    public void Structural_mapping_rejects_cross_screen_behavior_targets(string behavior)
    {
        var owner = Guid.NewGuid();
        var requirement = new ReviewedRequirement("REQ-1", "Task", "Description", RequirementReviewStatus.Confirmed,
            2, [new CandidateEvidence("SRC-1", "text", "Task")], owner, DateTimeOffset.UtcNow);
        StudioFeatureLink[] links = [new("one", "Continue", ["REQ-1"]), new("two", "Read", ["REQ-1"])];
        var project = Guid.NewGuid();

        foreach (var target in new[] { "", "Continue", "Read", "unknown" })
        {
            var raw = Draft.Replace(
                "{\"screenId\":\"one\",\"source\":\"Continue\",\"action\":\"Navigate\",\"target\":\"two\"}",
                "{\"screenId\":\"one\",\"source\":\"Continue\",\"action\":\"Navigate\",\"target\":\"two\"}," +
                JsonSerializer.Serialize(new { screenId = "one", source = "Continue", action = behavior, target }));
            using var json = JsonDocument.Parse(raw);
            if (target is "" or "Continue")
                Assert.Equal(2, StudioBlueprintMapper.Map(project, 2, json.RootElement, links, [requirement]).Actions.Count);
            else
                Assert.Contains("behavior target component", Assert.Throws<ArgumentException>(() =>
                    StudioBlueprintMapper.Map(project, 2, json.RootElement, links, [requirement])).Message);
        }
    }

    [Fact]
    public void Projects_saved_screens_components_and_navigation_with_confirmed_traceability()
    {
        using var json = JsonDocument.Parse(Draft);
        var owner = Guid.NewGuid();
        var requirement = new ReviewedRequirement("REQ-1", "Task", "Description", RequirementReviewStatus.Confirmed,
            2, [new CandidateEvidence("SRC-1", "text", "Task")], owner, DateTimeOffset.UtcNow);
        var project = Guid.NewGuid();
        StudioFeatureLink[] links = [new("one", "Continue", ["REQ-1"]), new("two", "Read", ["REQ-1"])];
        var mapped = StudioBlueprintMapper.Map(project, 2, json.RootElement, links, [requirement]);
        Assert.Equal(2, mapped.Screens.Count);
        Assert.Equal(2, mapped.Features.Count);
        Assert.Equal(2, mapped.Components.Count);
        Assert.Equal(new[] { "mobile", "web" }, mapped.TargetPlatforms);
        Assert.Equal(mapped.Screens[1].Id, Assert.Single(mapped.Navigation).TargetScreenId);
        Assert.Equal(owner.ToString(), Assert.Single(mapped.Requirements).ConfirmedBy);
        Assert.Throws<ArgumentException>(() => StudioBlueprintMapper.Map(project, 2, json.RootElement,
            [links[0]], [requirement]));
        Assert.Throws<ArgumentException>(() => StudioBlueprintMapper.Map(project, 2, json.RootElement,
            links, [requirement with { Status = RequirementReviewStatus.Suggested }]));
    }
}
