using Reqviora.Application.Features.GuidedBuilder;
using Xunit;

namespace Reqviora.Api.IntegrationTests;

public sealed class GuidedBuilderValidatorTests
{
    [Fact]
    public void Completion_validation_reports_all_missing_steps()
    {
        var issues = GuidedBuilderValidator.Validate(
            new GuidedBuilderDocument(GuidedBuilderValidator.CurrentVersion), requireComplete: true);

        Assert.Equal(8, issues.Count(x => x.Code == "missing_step"));
    }

    [Fact]
    public void Component_cycles_duplicates_and_unsupported_properties_are_rejected()
    {
        var components = new ComponentsLayoutStep(
            [new BuilderComponentDefinition("Container", ["default"], ["label"], true)],
            [
                Component("CMP-1", "CMP-2", ["CMP-2"], new Dictionary<string, string> { ["unknown"] = "value" }),
                Component("CMP-2", "CMP-1", ["CMP-1"], new Dictionary<string, string>())
            ]);
        var issues = GuidedBuilderValidator.Validate(
            new GuidedBuilderDocument(GuidedBuilderValidator.CurrentVersion, ComponentsLayout: components), false);

        Assert.Contains(issues, x => x.Code == "component_cycle");
        Assert.Contains(issues, x => x.Code == "unsupported_property");
    }

    [Fact]
    public void Null_collections_are_validation_findings_not_server_errors()
    {
        var invalid = new GuidedBuilderDocument(GuidedBuilderValidator.CurrentVersion,
            IdentityAudience: new IdentityAudienceStep("Project", "", "Description", "", "",
                "Problem", null!, ["Audience"], [], [], ["web"], "Scope", [], [], ["Success"], []));

        var issue = Assert.Single(GuidedBuilderValidator.Validate(invalid, false));
        Assert.Equal("invalid_structure", issue.Code);
    }

    [Fact]
    public void Parent_child_links_must_be_reciprocal_on_the_same_screen()
    {
        var parent = Component("PARENT", "", ["CHILD"], new Dictionary<string, string>()) with { ParentId = null };
        var child = Component("CHILD", "PARENT", [], new Dictionary<string, string>());
        var registry = new BuilderComponentDefinition("Container", ["default"], ["label"], true);

        var valid = new GuidedBuilderDocument(GuidedBuilderValidator.CurrentVersion,
            ComponentsLayout: new ComponentsLayoutStep([registry], [parent, child]));
        Assert.Empty(GuidedBuilderValidator.Validate(valid, false));

        var missingParent = valid with
        {
            ComponentsLayout = new ComponentsLayoutStep([registry], [parent, child with { ParentId = null }])
        };
        Assert.Contains(GuidedBuilderValidator.Validate(missingParent, false),
            x => x.Code == "inconsistent_hierarchy" && x.Path == "componentsLayout.components[PARENT].childIds");

        var wrongScreen = valid with
        {
            ComponentsLayout = new ComponentsLayoutStep([registry], [parent, child with { ScreenId = "SCR-2" }])
        };
        Assert.Contains(GuidedBuilderValidator.Validate(wrongScreen, false),
            x => x.Code == "inconsistent_hierarchy" && x.Path == "componentsLayout.components[PARENT].childIds");
    }

    [Fact]
    public void Completion_rejects_action_pointing_to_a_route_from_another_screen()
    {
        var component = Component("button", null, [], new Dictionary<string, string>());
        var step = new InteractionsStatesStep([], [new("open", "button", "click", "navigate", "next", null, [])], [], []);
        var route = new BuilderRoute("next", "SCR-2", "SCR-1", "click", "next", null, []);
        var document = new GuidedBuilderDocument(GuidedBuilderValidator.CurrentVersion,
            Navigation: new NavigationStep("SCR-1", [route]),
            ComponentsLayout: new ComponentsLayoutStep([new("Container", ["default"], ["label"], true)], [component]),
            InteractionsStates: step);

        Assert.DoesNotContain(GuidedBuilderValidator.Validate(document, requireComplete: false),
            issue => issue.Code == "action_route_screen_mismatch");
        Assert.Contains(GuidedBuilderValidator.Validate(document, requireComplete: true),
            issue => issue.Code == "action_route_screen_mismatch" &&
                issue.Path == "interactionsStates.actions[open].targetRouteId");

        var compatible = document with { Navigation = new NavigationStep("SCR-1", [route with { SourceScreenId = "SCR-1" }]) };
        Assert.DoesNotContain(GuidedBuilderValidator.Validate(compatible, requireComplete: true),
            issue => issue.Code == "action_route_screen_mismatch");
    }

    [Fact]
    public void Navigation_reaches_screens_through_reverse_ordered_routes_and_cycles()
    {
        var document = new GuidedBuilderDocument(GuidedBuilderValidator.CurrentVersion,
            FeaturesScreens: new FeaturesScreensStep([], [],
                [new("home", "Home", "", [], []), new("search", "Search", "", [], []),
                    new("results", "Results", "", [], []), new("offline", "Offline", "", [], [])]),
            Navigation: new NavigationStep("home",
                [new("return", "results", "home", "click", "back", null, []),
                    new("submit", "search", "results", "click", "success", null, []),
                    new("find", "home", "search", "click", "next", null, [])]));

        var issue = Assert.Single(GuidedBuilderValidator.Validate(document, requireComplete: false));
        Assert.Equal("unreachable_screen", issue.Code);
        Assert.Equal("featuresScreens.screens[offline]", issue.Path);
    }

    private static BuilderComponent Component(string id, string? parent, IReadOnlyList<string> children,
        IReadOnlyDictionary<string, string> properties) => new(id, "SCR-1", "Container", "default",
        parent, children, properties, new BuilderLayout("stack", 1, "sm", null),
        new Dictionary<string, BuilderLayout>(), false, []);
}
