using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Reqviora.Application.Features.UIGeneration.Blueprint.Models;
using Reqviora.Application.Features.UIGeneration.Blueprint.Validation;

namespace Reqviora.Application.Features.UIGeneration;

public sealed record StudioBlueprintPreview(string MappingVersion, string SourceVersion,
    BlueprintDocument Blueprint, IReadOnlyList<BlueprintValidationIssue> Issues);

public static class StudioBlueprintProjection
{
    public static StudioBlueprintPreview Map(Guid projectId, int version, JsonElement studio,
        BlueprintDocument? baseline)
    {
        if (studio.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("Studio draft must be an object.");
        var sourceVersion = Read(studio, "schemaVersion");
        if (sourceVersion is not ("studio-v7.1" or "studio-v8.0" or "studio-v8.2"))
            throw new ArgumentException("Unsupported Studio draft schemaVersion.");

        var issues = new List<BlueprintValidationIssue>();
        var targets = Array(studio, "targets", 3).Select(value => String(value)).ToList();
        if (targets.Count == 0)
            targets.Add(Read(studio, "target"));
        var model = new BlueprintDocument
        {
            ProjectId = projectId, BlueprintId = $"BP-{projectId:N}".ToUpperInvariant(),
            Revision = version, TargetPlatforms = targets.Select(value => value.ToLowerInvariant()).Distinct().ToList(),
            Requirements = baseline?.Requirements ?? []
        };
        var screens = new Dictionary<string, BlueprintScreen>(StringComparer.Ordinal);
        var features = new Dictionary<string, BlueprintFeature>(StringComparer.Ordinal);
        var components = new Dictionary<(string Screen, string Label), BlueprintComponent>();
        foreach (var item in Array(studio, "screens", 250))
        {
            var id = Read(item, "id");
            var name = Read(item, "name");
            if (id.Length == 0 || screens.ContainsKey(id))
                throw new ArgumentException("Studio screen IDs must be non-empty and unique.");
            var screen = new BlueprintScreen { Id = Id("SCR", id), Name = name };
            screens.Add(id, screen);
            model.Screens.Add(screen);
            foreach (var label in Array(item, "features", 100).Select(String).Distinct(StringComparer.Ordinal))
            {
                if (!features.TryGetValue(label, out var feature))
                {
                    var matches = (baseline?.Features ?? []).Where(entry => entry.Name == label).Take(2).ToArray();
                    feature = new BlueprintFeature
                    {
                        Id = Id("FEAT", label), Name = label,
                        RequirementIds = matches.Length == 1 ? matches[0].RequirementIds : []
                    };
                    features.Add(label, feature);
                    model.Features.Add(feature);
                }
                screen.FeatureIds.Add(feature.Id);
            }

            foreach (var label in Array(item, "elements", 150).Select(String))
            {
                var props = Property(Property(item, "properties"), label);
                var kind = Read(props, "kind");
                var type = ComponentType(kind.Length == 0 ? label : kind);
                var component = new BlueprintComponent
                {
                    Id = Id("CMP", id, label), ScreenId = screen.Id, Type = type ?? "Container",
                    Props = new() { ["label"] = JsonSerializer.SerializeToElement(label) }
                };
                if (!components.TryAdd((id, label), component))
                    throw new ArgumentException("Studio component labels must be unique within a screen.");
                if (type is null)
                    issues.Add(new("STUDIO_UNMAPPED_COMPONENT", $"$.components[{component.Id}]",
                        "Studio component needs a canonical type before saving."));
                screen.ComponentIds.Add(component.Id);
                model.Components.Add(component);
            }
        }

        var ruleSources = new HashSet<(string, string)>();
        foreach (var rule in Array(studio, "rules", 500))
        {
            var source = Read(rule, "screenId");
            var label = Read(rule, "source");
            var action = Read(rule, "action");
            var target = Read(rule, "target");
            var actionId = Id("ACT", source, label);
            if (!components.TryGetValue((source, label), out var component) ||
                !ruleSources.Add((source, label)) || action != "Navigate" ||
                !screens.TryGetValue(target, out var targetScreen))
            {
                issues.Add(new("STUDIO_UNMAPPED_RULE", $"$.actions[{actionId}]",
                    "Studio rule needs a unique component, a supported action, and a valid destination."));
                continue;
            }
            var navigationId = Id("NAV", source, label);
            component.ActionIds.Add(actionId);
            model.Actions.Add(new() { Id = actionId, ComponentId = component.Id,
                Kind = "navigate", NavigationId = navigationId });
            model.Navigation.Add(new() { Id = navigationId, ActionId = actionId,
                SourceScreenId = component.ScreenId, TargetScreenId = targetScreen.Id });
        }

        if (model.Screens.Count == 0)
            issues.Add(new("STUDIO_NO_SCREENS", "$.screens", "Studio draft has no screens to project."));
        issues.AddRange(BlueprintContractValidator.Validate(model).Issues);
        return new("studio-blueprint-v1", sourceVersion, model, issues);
    }

    private static string? ComponentType(string kind) => kind.ToLowerInvariant() switch
    {
        "button" or "primary button" or "secondary button" or "icon button" => "Button",
        "search" or "search bar" or "text field" or "text input" or "input" => "TextInput",
        "header" or "heading" or "text" or "label" or "paragraph" => "Text",
        "card" or "cards" or "content cards" => "Card",
        "list" => "List",
        "container" or "section" => "Container",
        "image" or "logo" => "Image",
        "dialog" or "modal" => "Dialog",
        _ => null
    };

    private static string Id(string prefix, params string[] values) =>
        prefix + "-" + Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(values)))[..24];

    private static JsonElement Property(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var property) ? property : default;

    private static string Read(JsonElement value, string name) => String(Property(value, name));
    private static string String(JsonElement value) => value.ValueKind == JsonValueKind.String
        ? value.GetString() is { Length: <= 300 } result ? result : throw new ArgumentException("Studio field is too long.")
        : "";

    private static IEnumerable<JsonElement> Array(JsonElement value, string name, int limit)
    {
        var property = Property(value, name);
        if (property.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            return [];
        if (property.ValueKind != JsonValueKind.Array || property.GetArrayLength() > limit)
            throw new ArgumentException($"Invalid Studio {name} array.");
        return property.EnumerateArray();
    }
}
