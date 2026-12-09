using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Reqviora.Application.Features.RequirementReview;
using Reqviora.Application.Features.UIGeneration.Blueprint.Models;
using Reqviora.Application.Features.UIGeneration.Blueprint.Validation;

namespace Reqviora.Application.Features.FeaturesAndScreens;

public sealed record StudioFeatureLink(string ScreenId, string Feature, string[] RequirementIds);

/// <summary>Deterministic structural projection of a saved Studio draft, not AI generation.</summary>
public static class StudioBlueprintMapper
{
    public static BlueprintDocument Map(Guid projectId, int revision, JsonElement studio,
        IReadOnlyList<StudioFeatureLink> links, IReadOnlyList<ReviewedRequirement> requirements)
    {
        if (studio.ValueKind != JsonValueKind.Object || links.Count is < 1 or > 500 ||
            requirements.Count is < 1 or > 50)
            throw new ArgumentException("Studio screens and confirmed requirement links are required.");
        var features = new List<BlueprintFeature>();
        var screens = new List<BlueprintScreen>();
        var components = new List<BlueprintComponent>();
        var actions = new List<BlueprintAction>();
        var routes = new List<BlueprintNavigation>();
        var sourceScreens = Items(studio, "screens", 100);
        if (sourceScreens.Length == 0) throw new ArgumentException("Choose at least one screen.");
        var screenIds = new Dictionary<string, string>(StringComparer.Ordinal);
        var elementIds = new Dictionary<(string, string), BlueprintComponent>();
        var usedLinks = new HashSet<(string, string)>();
        var byFeature = new Dictionary<(string, string), StudioFeatureLink>();
        foreach (var link in links)
        {
            if (link is null || string.IsNullOrWhiteSpace(link.ScreenId) ||
                string.IsNullOrWhiteSpace(link.Feature) || link.RequirementIds is null ||
                link.RequirementIds.Length is < 1 or > 50 ||
                !byFeature.TryAdd((link.ScreenId, link.Feature), link))
                throw new ArgumentException("Every Studio feature needs one distinct requirement mapping.");
        }

        foreach (var source in sourceScreens)
        {
            var sourceId = Read(source, "id");
            var screen = new BlueprintScreen { Id = Stable("SCR", sourceId), Name = Read(source, "name") };
            if (!screenIds.TryAdd(sourceId, screen.Id)) throw new ArgumentException("Duplicate Studio screen ID.");
            foreach (var item in Items(source, "features", 100))
            {
                var name = Text(item);
                var key = (sourceId, name);
                if (!usedLinks.Add(key) || !byFeature.TryGetValue(key, out var link))
                    throw new ArgumentException("Each Studio screen feature needs a confirmed requirement link.");
                var feature = new BlueprintFeature { Id = Stable("FEAT", sourceId, name), Name = name,
                    RequirementIds = link.RequirementIds.Distinct(StringComparer.Ordinal).ToList() };
                features.Add(feature);
                screen.FeatureIds.Add(feature.Id);
            }
            if (screen.FeatureIds.Count == 0) throw new ArgumentException("Every screen needs a feature.");
            foreach (var item in Items(source, "elements", 200))
            {
                var name = Text(item);
                var kind = name;
                if (source.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object &&
                    props.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.Object &&
                    element.TryGetProperty("kind", out var rawKind) && rawKind.ValueKind == JsonValueKind.String)
                    kind = Text(rawKind);
                var type = kind switch
                {
                    "Button" => "Button", "Input" or "Search" or "TextInput" => "TextInput",
                    "Header" or "Text" => "Text", "Image" or "Avatar" => "Image",
                    "Card" => "Card", "Modal" or "Dialog" => "Dialog", "List" or "Table" => "List",
                    "Dropdown" or "Tabs" or "Navigation" or "Checkbox" or "Toggle" or "Chip" or
                    "Chart" or "Toast" or "Container" => "Container",
                    _ => throw new ArgumentException("Unsupported Studio component kind: " + kind)
                };
                var component = new BlueprintComponent { Id = Stable("CMP", sourceId, name), ScreenId = screen.Id,
                    Type = type, Props = new() { ["variant"] = JsonSerializer.SerializeToElement("default"),
                    ["text"] = JsonSerializer.SerializeToElement(name),
                    ["studioKind"] = JsonSerializer.SerializeToElement(kind) } };
                if (!elementIds.TryAdd((sourceId, name), component))
                    throw new ArgumentException("Duplicate Studio component label within a screen.");
                components.Add(component);
                screen.ComponentIds.Add(component.Id);
            }
            if (screen.ComponentIds.Count == 0) throw new ArgumentException("Every screen needs a component.");
            screens.Add(screen);
        }
        if (usedLinks.Count != byFeature.Count) throw new ArgumentException("Unknown Studio feature mapping.");
        var ruleKeys = new HashSet<(string, string, string)>();
        foreach (var rule in Items(studio, "rules", 1000, optional: true))
        {
            var screenId = Read(rule, "screenId");
            var label = Read(rule, "source");
            var behavior = Read(rule, "action");
            if (!elementIds.TryGetValue((screenId, label), out var component))
                throw new ArgumentException("Studio interaction source component is missing.");
            if (!ruleKeys.Add((screenId, label, behavior == "Navigate" ? "route" : "behavior")))
                throw new ArgumentException("Duplicate Studio interaction.");
            if (behavior == "No action") continue;
            if (behavior is "Show / hide" or "Enable / disable")
            {
                // Empty or absent legacy targets refer to the source itself.
                // Explicit targets must resolve to a component on this screen.
                if (rule.TryGetProperty("target", out var behaviorTarget) &&
                    (behaviorTarget.ValueKind != JsonValueKind.String ||
                     (behaviorTarget.GetString() is { Length: > 0 } targetLabel &&
                      !elementIds.ContainsKey((screenId, targetLabel)))))
                    throw new ArgumentException("Studio behavior target component is missing from its screen.");
            }
            var actionId = Stable("ACT", screenId, label, behavior);
            if (behavior == "Navigate")
            {
                if (!screenIds.TryGetValue(Read(rule, "target"), out var target))
                    throw new ArgumentException("Studio navigation destination is missing.");
                var routeId = Stable("NAV", screenId, label);
                actions.Add(new() { Id = actionId, ComponentId = component.Id, Kind = "navigate", NavigationId = routeId });
                routes.Add(new() { Id = routeId, SourceScreenId = component.ScreenId, TargetScreenId = target, ActionId = actionId });
            }
            else
            {
                // Blueprint v1 cannot execute Studio preview states. Keep descriptive
                // behavior metadata and use a structural action, never live business logic.
                var kind = behavior switch { "Popup" => "openDialog", "Toast" or "Validation" or
                    "Loading" or "Show / hide" or "Enable / disable" => "update",
                    _ => throw new ArgumentException("Unsupported Studio interaction: " + behavior) };
                actions.Add(new() { Id = actionId, ComponentId = component.Id, Kind = kind });
                component.Props["studioBehavior"] = rule.Clone();
            }
            component.ActionIds.Add(actionId);
        }
        var platforms = Items(studio, "targets", 3, optional: true).Select(x => Text(x).ToLowerInvariant()).Distinct().ToList();
        if (platforms.Count == 0) platforms.Add(Read(studio, "target").ToLowerInvariant());
        var document = new BlueprintDocument
        {
            BlueprintId = Stable("BP", projectId.ToString("N")), ProjectId = projectId, Revision = revision,
            TargetPlatforms = platforms, Screens = screens, Features = features, Components = components,
            Actions = actions, Navigation = routes,
            Requirements = requirements.Select(r =>
            {
                if (r.Status != RequirementReviewStatus.Confirmed || r.ConfirmedBy is null || r.ConfirmedAt is null)
                    throw new ArgumentException("Only server-confirmed requirements may be mapped.");
                return new BlueprintRequirement { Id = r.Id, Text = r.Title + "\n" + r.Description, Origin = "ai",
                    Status = "confirmed", ConfirmedBy = r.ConfirmedBy.Value.ToString(), ConfirmedAt = r.ConfirmedAt,
                    Evidence = r.Evidence.Select(e => new BlueprintEvidence { SourceId = e.SourceId,
                        Locator = e.Locator, Quote = e.Quote }).ToList() };
            }).ToList()
        };
        var validation = BlueprintContractValidator.Validate(document);
        if (!validation.IsValid) throw new ArgumentException(validation.Issues[0].Message);
        return BlueprintJsonContract.Parse(JsonSerializer.Serialize(document,
            new JsonSerializerOptions(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull }));
    }

    private static string Stable(string prefix, params string[] keys) => prefix + "-" +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(keys))))[..32];

    private static string Read(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var item)
            ? Text(item) : throw new ArgumentException("Missing Studio field: " + name);

    private static string Text(JsonElement value) => value.ValueKind == JsonValueKind.String &&
        value.GetString() is { Length: > 0 and <= 500 } text && !string.IsNullOrWhiteSpace(text)
        ? text : throw new ArgumentException("Invalid Studio text field.");

    private static JsonElement[] Items(JsonElement value, string name, int limit, bool optional = false)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new ArgumentException("Invalid Studio object.");
        if (!value.TryGetProperty(name, out var items) && optional) return [];
        if (items.ValueKind != JsonValueKind.Array || items.GetArrayLength() > limit)
            throw new ArgumentException("Invalid Studio collection: " + name);
        return items.EnumerateArray().ToArray();
    }
}
