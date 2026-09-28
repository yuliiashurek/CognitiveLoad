using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Experiments;

public sealed class ExperimentTask : Entity
{
    public const int TitleMaxLength = 200;
    public const int InstructionsMaxLength = 8000;
    public const int ConfigurationJsonMaxLength = 16000;

    private ExperimentTask()
    {
    }

    private ExperimentTask(
        Guid id,
        Guid experimentInterfaceId,
        string title,
        string instructions,
        int defaultPresentationOrder,
        TaskCompletionMode completionMode,
        int? referenceMeaningfulActionCount = null,
        double? referenceMousePathLength = null,
        int inactivityThresholdMs = 3000,
        bool includeOutOfAppInInactivity = false,
        int minorErrorWeight = 1,
        int majorErrorWeight = 2,
        int criticalErrorWeight = 3,
        double gazeBoundaryHysteresis = 0.03,
        int gazeMinimumStableDurationMs = 150,
        string referenceStateRouteJson = "[]",
        string expectedResultJson = "{}",
        string metricAlgorithmVersion = "1.0")
        : base(id)
    {
        if (!Enum.IsDefined(completionMode))
        {
            throw new DomainRuleViolationException("Unknown task completion mode.");
        }

        ExperimentInterfaceId = Guard.Identifier(
            experimentInterfaceId,
            nameof(ExperimentInterfaceId));
        Title = Guard.Required(title, nameof(Title), TitleMaxLength);
        Instructions = Guard.Required(instructions, nameof(Instructions), InstructionsMaxLength);
        DefaultPresentationOrder = Guard.Positive(
            defaultPresentationOrder,
            nameof(DefaultPresentationOrder));
        CompletionMode = completionMode;
        if (referenceMeaningfulActionCount is < 0)
            throw new DomainRuleViolationException("Reference meaningful action count cannot be negative.");
        if (referenceMousePathLength is < 0 || (referenceMousePathLength.HasValue && !double.IsFinite(referenceMousePathLength.Value)))
            throw new DomainRuleViolationException("Reference mouse path length must be finite and non-negative.");
        ReferenceMeaningfulActionCount = referenceMeaningfulActionCount;
        ReferenceMousePathLength = referenceMousePathLength;
        InactivityThresholdMs = Guard.Positive(inactivityThresholdMs, nameof(InactivityThresholdMs));
        IncludeOutOfAppInInactivity = includeOutOfAppInInactivity;
        MinorErrorWeight = Guard.Positive(minorErrorWeight, nameof(MinorErrorWeight));
        MajorErrorWeight = Guard.Positive(majorErrorWeight, nameof(MajorErrorWeight));
        CriticalErrorWeight = Guard.Positive(criticalErrorWeight, nameof(CriticalErrorWeight));
        if (!double.IsFinite(gazeBoundaryHysteresis) || gazeBoundaryHysteresis is < 0 or >= 0.5)
            throw new DomainRuleViolationException("Gaze boundary hysteresis must be finite and in [0, 0.5).");
        if (gazeMinimumStableDurationMs < 0)
            throw new DomainRuleViolationException("Gaze minimum stable duration cannot be negative.");
        GazeBoundaryHysteresis = gazeBoundaryHysteresis;
        GazeMinimumStableDurationMs = gazeMinimumStableDurationMs;
        ReferenceStateRouteJson = Guard.Required(referenceStateRouteJson, nameof(ReferenceStateRouteJson), ConfigurationJsonMaxLength);
        ExpectedResultJson = Guard.Required(expectedResultJson, nameof(ExpectedResultJson), ConfigurationJsonMaxLength);
        MetricAlgorithmVersion = Guard.Required(metricAlgorithmVersion, nameof(MetricAlgorithmVersion), 40);
    }

    public Guid ExperimentInterfaceId { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string Instructions { get; private set; } = string.Empty;

    public int DefaultPresentationOrder { get; private set; }

    public TaskCompletionMode CompletionMode { get; private set; }

    public int? ReferenceMeaningfulActionCount { get; private set; }
    public double? ReferenceMousePathLength { get; private set; }
    public int InactivityThresholdMs { get; private set; } = 3000;
    public bool IncludeOutOfAppInInactivity { get; private set; }
    public int MinorErrorWeight { get; private set; } = 1;
    public int MajorErrorWeight { get; private set; } = 2;
    public int CriticalErrorWeight { get; private set; } = 3;
    public double GazeBoundaryHysteresis { get; private set; } = 0.03;
    public int GazeMinimumStableDurationMs { get; private set; } = 150;
    public string ReferenceStateRouteJson { get; private set; } = "[]";
    public string ExpectedResultJson { get; private set; } = "{}";
    public string MetricAlgorithmVersion { get; private set; } = "1.0";
    public string? TaskKey { get; private set; }

    internal void SetTaskKey(string key)
    {
        var value = Guard.Required(key, nameof(TaskKey), 80);
        if (!System.Text.RegularExpressions.Regex.IsMatch(value, "^[A-Za-z0-9][A-Za-z0-9_-]*$"))
            throw new DomainRuleViolationException("TaskKey must be an identifier.");
        TaskKey = value;
    }

    internal static ExperimentTask Create(
        Guid experimentInterfaceId,
        string title,
        string instructions,
        int defaultPresentationOrder,
        TaskCompletionMode completionMode,
        int? referenceMeaningfulActionCount = null,
        double? referenceMousePathLength = null,
        int inactivityThresholdMs = 3000,
        bool includeOutOfAppInInactivity = false,
        int minorErrorWeight = 1,
        int majorErrorWeight = 2,
        int criticalErrorWeight = 3,
        double gazeBoundaryHysteresis = 0.03,
        int gazeMinimumStableDurationMs = 150,
        string referenceStateRouteJson = "[]",
        string expectedResultJson = "{}",
        string metricAlgorithmVersion = "1.0")
    {
        return new ExperimentTask(
            Guid.NewGuid(),
            experimentInterfaceId,
            title,
            instructions,
            defaultPresentationOrder,
            completionMode,
            referenceMeaningfulActionCount,
            referenceMousePathLength,
            inactivityThresholdMs,
            includeOutOfAppInInactivity,
            minorErrorWeight,
            majorErrorWeight,
            criticalErrorWeight,
            gazeBoundaryHysteresis,
            gazeMinimumStableDurationMs,
            referenceStateRouteJson,
            expectedResultJson,
            metricAlgorithmVersion);
    }
}
