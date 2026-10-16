using System.Text.Json;

namespace CognitiveLoad.Application.HostedInterfaces;

// Versioned definitions for the fixed, application-owned survey pilot only.
public static class SurveyReferenceProtocol
{
    public const string VariantAKey = "survey-builder-a-v1";
    public const string VariantBKey = "survey-builder-b-v1";
    public const string Version = "survey-reference-2.0";
    public const string ExpectedFinalState = """
        {"title":"Оцінка сервісу","priority":"High","durationDays":7,"anonymous":true,"status":"Active","questions":[{"text":"Наскільки ви задоволені сервісом?","type":"Rating","min":1,"max":5,"required":true},{"text":"Що варто покращити?","type":"Text","required":false}]}
        """;

    public static readonly string[] SignificantActions =
    [
        "set-title", "set-priority", "set-duration", "set-anonymous", "set-status",
        "add-question", "set-question-text", "set-question-type", "set-rating-min",
        "set-rating-max", "set-question-required", "remove-question", "navigate-section", "save"
    ];
    public static readonly string[] NavigationStates =
        ["GeneralSettings", "QuestionsList", "QuestionEditor", "AdvancedSettings", "Preview", "TaskCompleted"];
    public static readonly string[] ErrorRules =
        ["minor:immediately-corrected-setting", "major:setting-corrected-after-other-actions", "critical:incorrect-final-state"];

    public static bool IsSurvey(string? templateKey) => templateKey is VariantAKey or VariantBKey;

    public static string ArtifactVersion(string interfaceVersion) => $"{interfaceVersion}|{Version}";

    public static bool MatchesExpected(string expectedJson, string actualJson)
    {
        try
        {
            using var expected = JsonDocument.Parse(expectedJson);
            using var actual = JsonDocument.Parse(actualJson);
            return expected.RootElement.ValueKind == JsonValueKind.Object
                && Equivalent(expected.RootElement, actual.RootElement);
        }
        catch (JsonException) { return false; }
    }

    private static bool Equivalent(JsonElement expected, JsonElement actual)
    {
        if (expected.ValueKind != actual.ValueKind) return false;
        return expected.ValueKind switch
        {
            JsonValueKind.Object => expected.EnumerateObject().Count() == actual.EnumerateObject().Count()
                && expected.EnumerateObject().All(property => actual.TryGetProperty(property.Name, out var value)
                    && Equivalent(property.Value, value)),
            JsonValueKind.Array => expected.GetArrayLength() == actual.GetArrayLength()
                && expected.EnumerateArray().Zip(actual.EnumerateArray()).All(pair => Equivalent(pair.First, pair.Second)),
            JsonValueKind.String => expected.GetString() == actual.GetString(),
            JsonValueKind.Number => expected.TryGetDecimal(out var left) && actual.TryGetDecimal(out var right)
                && left == right,
            JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null => true,
            _ => false
        };
    }
}
