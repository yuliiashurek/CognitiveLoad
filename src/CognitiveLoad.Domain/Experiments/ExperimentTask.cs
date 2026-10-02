using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Experiments;

public sealed class ExperimentTask : Entity
{
    private readonly List<ExperimentTaskStep> _steps = [];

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
        string metricAlgorithmVersion = "1.0",
        TaskCompletionRuleType completionRuleType = TaskCompletionRuleType.Manual,
        string completionRuleJson = "{}",
        string significantActionsJson = "[]",
        string errorDefinitionsJson = "[]",
        TaskInstructionMode instructionMode = TaskInstructionMode.FullTask)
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
        if (!Enum.IsDefined(completionRuleType))
            throw new DomainRuleViolationException("Unknown task completion rule type.");
        CompletionRuleType = completionRuleType;
        CompletionRuleJson = Guard.Required(completionRuleJson, nameof(CompletionRuleJson), ConfigurationJsonMaxLength);
        SignificantActionsJson = Guard.Required(significantActionsJson, nameof(SignificantActionsJson), ConfigurationJsonMaxLength);
        ErrorDefinitionsJson = Guard.Required(errorDefinitionsJson, nameof(ErrorDefinitionsJson), ConfigurationJsonMaxLength);
        if (!Enum.IsDefined(instructionMode))
            throw new DomainRuleViolationException("Unknown task instruction mode.");
        InstructionMode = instructionMode;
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
    public TaskCompletionRuleType CompletionRuleType { get; private set; } = TaskCompletionRuleType.Manual;
    public string CompletionRuleJson { get; private set; } = "{}";
    public string SignificantActionsJson { get; private set; } = "[]";
    public string ErrorDefinitionsJson { get; private set; } = "[]";
    public TaskInstructionMode InstructionMode { get; private set; } = TaskInstructionMode.FullTask;
    public IReadOnlyCollection<ExperimentTaskStep> Steps => _steps.AsReadOnly();

    internal ExperimentTaskStep AddStep(int order, string instruction, bool isRequired = true)
    {
        if (_steps.Any(x => x.Order == order))
            throw new DomainRuleViolationException($"Task step order {order} is already used.");
        var step = new ExperimentTaskStep(Id, order, instruction, isRequired);
        _steps.Add(step);
        return step;
    }

    internal void UpdateStep(Guid stepId, int order, string instruction, bool isRequired)
    {
        var step = _steps.SingleOrDefault(x => x.Id == stepId)
            ?? throw new DomainRuleViolationException("The step does not belong to this task.");
        if (_steps.Any(x => x.Id != stepId && x.Order == order))
            throw new DomainRuleViolationException($"Task step order {order} is already used.");
        step.Update(order, instruction, isRequired);
    }

    internal void RemoveStep(Guid stepId)
    {
        var step = _steps.SingleOrDefault(x => x.Id == stepId)
            ?? throw new DomainRuleViolationException("The step does not belong to this task.");
        _steps.Remove(step);
    }

    internal void RevisePresentation(string title, string instructions,
        IReadOnlyDictionary<Guid, string> stepInstructions)
    {
        Title = Guard.Required(title, nameof(title), TitleMaxLength);
        Instructions = Guard.Required(instructions, nameof(instructions), InstructionsMaxLength);
        if (stepInstructions.Count != _steps.Count || _steps.Any(step => !stepInstructions.ContainsKey(step.Id)))
            throw new DomainRuleViolationException("Text revision must include every existing task step.");
        foreach (var step in _steps)
            step.ReviseInstruction(stepInstructions[step.Id]);
    }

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
        string metricAlgorithmVersion = "1.0",
        TaskCompletionRuleType completionRuleType = TaskCompletionRuleType.Manual,
        string completionRuleJson = "{}",
        string significantActionsJson = "[]",
        string errorDefinitionsJson = "[]",
        TaskInstructionMode instructionMode = TaskInstructionMode.FullTask)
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
            metricAlgorithmVersion,
            completionRuleType,
            completionRuleJson,
            significantActionsJson,
            errorDefinitionsJson,
            instructionMode);
    }
}
