using System.Text.Json;
using CognitiveLoad.Domain.Telemetry;

namespace CognitiveLoad.Infrastructure.Telemetry;

// Compatibility for step recordings made before custom prototype controls emitted semantic events.
// Raw telemetry stays immutable; references and metrics use the same derived click selection.
public static class ExternalReferenceActions
{
    public static IReadOnlyList<BrowserTelemetryEvent> LegacyClicks(IReadOnlyCollection<BrowserTelemetryEvent> events)
    {
        if (events.Any(x => x.EventType == "meaningful-interaction")
            || !events.Any(x => x.EventType == "state-changed" && IsStepEvent(x.Payload))) return [];
        return events.Where(x => x.EventType == "click" && IsWorkClick(x.Payload)).ToArray();
    }

    private static bool IsStepEvent(string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        return doc.RootElement.TryGetProperty("kind", out var kind)
            && kind.ValueKind == JsonValueKind.String
            && kind.GetString() is "reference-step-checkpoint" or "participant-step-completed";
    }

    public static bool IsWorkClick(string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        var root = doc.RootElement;
        if (!root.TryGetProperty("element", out var element) || element.ValueKind != JsonValueKind.Object) return false;
        if (!element.TryGetProperty("rect", out var rect) || rect.ValueKind != JsonValueKind.Object) return false;
        // Legacy closed-shadow panel appeared as its host DIV in raw click events.
        // These exact dimensions/offsets come from the extension's step overlay, not site selectors.
        var panel = element.TryGetProperty("tag", out var tag) && tag.GetString() == "div"
            && Number(element, "domDepth") == 2 && Number(rect, "y") == 12
            && Number(rect, "width") == 324 && Number(root, "viewportWidth") is { } viewport
            && Number(rect, "x") is { } left && Math.Abs(left + 324 + 12 - viewport) < 1;
        return !panel;
    }

    private static double? Number(JsonElement root, string key) => root.TryGetProperty(key, out var value)
        && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) ? number : null;
}
