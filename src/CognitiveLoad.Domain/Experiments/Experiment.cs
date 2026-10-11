using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Experiments;

public sealed class Experiment : Entity, IAggregateRoot
{
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 4000;

    private readonly List<ExperimentInterface> _interfaces = [];
    private readonly List<ExperimentAccessLink> _accessLinks = [];

    private Experiment()
    {
    }

    private Experiment(
        Guid id,
        string title,
        string? description,
        DateTimeOffset createdAt)
        : base(id)
    {
        Title = Guard.Required(title, nameof(Title), TitleMaxLength);
        Description = Guard.Optional(description, nameof(Description), DescriptionMaxLength);
        CreatedAt = createdAt;
        Status = ExperimentStatus.Draft;
    }

    public string Title { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public ExperimentStatus Status { get; private set; }

    public GazeTrackingPolicy GazeTrackingPolicy { get; private set; } = GazeTrackingPolicy.Disabled;
    public bool IsPilot { get; private set; }
    public bool IsPublic { get; private set; }
    public bool AllowRepeatParticipation { get; private set; }
    public bool RequiresPostTaskAssessment { get; private set; }
    public PostTaskAssessmentPolicy PostTaskAssessmentPolicy { get; private set; } = PostTaskAssessmentPolicy.Disabled;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public IReadOnlyCollection<ExperimentInterface> Interfaces => _interfaces.AsReadOnly();

    public IReadOnlyCollection<ExperimentAccessLink> AccessLinks => _accessLinks.AsReadOnly();

    public static Experiment Create(
        string title,
        string? description,
        DateTimeOffset createdAt,
        bool isPilot = false,
        bool requiresPostTaskAssessment = false)
    {
        var experiment = new Experiment(Guid.NewGuid(), title, description, createdAt);
        experiment.IsPilot = isPilot;
        experiment.RequiresPostTaskAssessment = requiresPostTaskAssessment;
        experiment.PostTaskAssessmentPolicy = requiresPostTaskAssessment
            ? PostTaskAssessmentPolicy.AfterEachTask
            : PostTaskAssessmentPolicy.Disabled;
        return experiment;
    }

    public void SetAudienceVisibility(bool isPublic) {
        if (Status is ExperimentStatus.Closed or ExperimentStatus.Archived) throw new DomainRuleViolationException("Closed experiment audience cannot be changed.");
        IsPublic = isPublic;
    }

    public void SetParticipationPolicy(bool isPublic, bool allowRepeatParticipation)
    {
        EnsureDraft(); IsPublic = isPublic; AllowRepeatParticipation = allowRepeatParticipation;
    }

    public void UpdateDetails(string title, string? description)
    {
        EnsureDraft();
        Title = Guard.Required(title, nameof(Title), TitleMaxLength);
        Description = Guard.Optional(description, nameof(Description), DescriptionMaxLength);
    }

    public void SetGazeTrackingPolicy(GazeTrackingPolicy policy)
    {
        EnsureDraft();
        if (!Enum.IsDefined(policy))
        {
            throw new DomainRuleViolationException("Unknown gaze tracking policy.");
        }
        GazeTrackingPolicy = policy;
    }

    public void SetPostTaskAssessmentPolicy(PostTaskAssessmentPolicy policy)
    {
        EnsureDraft();
        if (!Enum.IsDefined(policy))
            throw new DomainRuleViolationException("Unknown post-task assessment policy.");
        PostTaskAssessmentPolicy = policy;
        RequiresPostTaskAssessment = policy == PostTaskAssessmentPolicy.AfterEachTask;
    }

    public ExperimentInterface AddInterface(
        string name,
        string? description,
        string startUrl,
        string versionLabel,
        int defaultPresentationOrder)
    {
        return AddInterface(
            name,
            description,
            InterfaceDeliveryMode.External,
            startUrl,
            null,
            versionLabel,
            defaultPresentationOrder);
    }

    public ExperimentInterface AddInterface(
        string name,
        string? description,
        InterfaceDeliveryMode deliveryMode,
        string? startUrl,
        string? hostedTemplateKey,
        string versionLabel,
        int defaultPresentationOrder,
        string? conditionCode = null,
        string? allowedOrigin = null,
        bool trackingEnabled = true)
    {
        EnsureDraft();

        var normalizedName = Guard.Required(
            name,
            nameof(ExperimentInterface.Name),
            ExperimentInterface.NameMaxLength);
        var order = Guard.Positive(defaultPresentationOrder, nameof(defaultPresentationOrder));

        if (_interfaces.Any(item => item.DefaultPresentationOrder == order))
        {
            throw new DomainRuleViolationException(
                $"Interface presentation order {order} is already used in this experiment.");
        }

        if (_interfaces.Any(item => string.Equals(
                item.Name,
                normalizedName,
                StringComparison.OrdinalIgnoreCase)))
        {
            throw new DomainRuleViolationException(
                $"Interface name '{normalizedName}' is already used in this experiment.");
        }

        var experimentInterface = ExperimentInterface.Create(
            Id,
            normalizedName,
            description,
            deliveryMode,
            startUrl,
            hostedTemplateKey,
            versionLabel,
            order,
            allowedOrigin,
            trackingEnabled);

        if (conditionCode is not null)
        {
            if (_interfaces.Any(item => string.Equals(item.ConditionCode, conditionCode, StringComparison.OrdinalIgnoreCase)))
                throw new DomainRuleViolationException("Interface condition code is already used in this experiment.");
            experimentInterface.SetConditionCode(conditionCode);
        }

        _interfaces.Add(experimentInterface);
        return experimentInterface;
    }

    public ExperimentTask AddTask(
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
        string? taskKey = null,
        TaskCompletionRuleType completionRuleType = TaskCompletionRuleType.Manual,
        string completionRuleJson = "{}",
        string significantActionsJson = "[]",
        string errorDefinitionsJson = "[]",
        TaskInstructionMode instructionMode = TaskInstructionMode.FullTask)
    {
        EnsureDraft();

        var experimentInterface = _interfaces.SingleOrDefault(item => item.Id == experimentInterfaceId)
            ?? throw new DomainRuleViolationException(
                "The interface does not belong to this experiment.");

        var task = experimentInterface.AddTask(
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
        if (taskKey is not null)
        {
            if (experimentInterface.Tasks.Any(item => item.Id != task.Id && string.Equals(item.TaskKey, taskKey, StringComparison.OrdinalIgnoreCase)))
                throw new DomainRuleViolationException("Task key is already used in this interface.");
            task.SetTaskKey(taskKey);
        }
        return task;
    }

    public ExperimentTaskStep AddTaskStep(Guid taskId, int order, string instruction, bool isRequired = true)
    {
        EnsureDraft();
        return FindTask(taskId).AddStep(order, instruction, isRequired);
    }

    public void UpdateTaskStep(Guid taskId, Guid stepId, int order, string instruction, bool isRequired)
    {
        EnsureDraft();
        FindTask(taskId).UpdateStep(stepId, order, instruction, isRequired);
    }

    public void RemoveTaskStep(Guid taskId, Guid stepId)
    {
        EnsureDraft();
        FindTask(taskId).RemoveStep(stepId);
    }

    public void ReviseTaskPresentation(Guid taskId, string title, string instructions,
        IReadOnlyDictionary<Guid, string> stepInstructions)
    {
        if (Status is ExperimentStatus.Closed or ExperimentStatus.Archived)
            throw new DomainRuleViolationException("A closed experiment cannot be revised.");
        FindTask(taskId).RevisePresentation(title, instructions, stepInstructions);
    }

    private ExperimentTask FindTask(Guid taskId) => _interfaces.SelectMany(x => x.Tasks)
        .SingleOrDefault(x => x.Id == taskId)
        ?? throw new DomainRuleViolationException("The task does not belong to this experiment.");

    public void UpdateInterface(
        Guid experimentInterfaceId,
        string name,
        string? description,
        InterfaceDeliveryMode deliveryMode,
        string? startUrl,
        string? hostedTemplateKey,
        string versionLabel,
        int defaultPresentationOrder,
        string? allowedOrigin = null,
        bool trackingEnabled = true)
    {
        EnsureDraft();
        var definition = _interfaces.SingleOrDefault(item => item.Id == experimentInterfaceId)
            ?? throw new DomainRuleViolationException(
                "The interface does not belong to this experiment.");
        var normalizedName = Guard.Required(
            name,
            nameof(ExperimentInterface.Name),
            ExperimentInterface.NameMaxLength);
        var order = Guard.Positive(defaultPresentationOrder, nameof(defaultPresentationOrder));
        if (_interfaces.Any(item => item.Id != experimentInterfaceId
            && item.DefaultPresentationOrder == order))
        {
            throw new DomainRuleViolationException(
                $"Interface presentation order {order} is already used in this experiment.");
        }
        if (_interfaces.Any(item => item.Id != experimentInterfaceId
            && string.Equals(item.Name, normalizedName, StringComparison.OrdinalIgnoreCase)))
        {
            throw new DomainRuleViolationException(
                $"Interface name '{normalizedName}' is already used in this experiment.");
        }
        definition.UpdateDefinition(
            normalizedName,
            description,
            deliveryMode,
            startUrl,
            hostedTemplateKey,
            versionLabel,
            order,
            allowedOrigin,
            trackingEnabled);
    }

    public void Publish(DateTimeOffset publishedAt)
    {
        EnsureDraft();

        if (_interfaces.Count == 0)
        {
            throw new DomainRuleViolationException(
                "An experiment must contain at least one interface before publication.");
        }

        if (_interfaces.Any(item => item.Tasks.Count == 0))
        {
            throw new DomainRuleViolationException(
                "Every experiment interface must contain at least one task before publication.");
        }
        if (RequiresPostTaskAssessment && _interfaces.Any(item => item.Tasks.Count != 1))
            throw new DomainRuleViolationException("Assessment-required Hosted experiments currently support one task per interface.");

        foreach (var group in _interfaces.SelectMany(item => item.Tasks)
            .Where(task => task.TaskKey is not null)
            .GroupBy(task => task.TaskKey!, StringComparer.OrdinalIgnoreCase))
        {
            if (group.Select(task => task.Instructions).Distinct(StringComparer.Ordinal).Count() > 1
                || group.Select(task => task.ExpectedResultJson).Distinct(StringComparer.Ordinal).Count() > 1)
                throw new DomainRuleViolationException($"Logical task '{group.Key}' must use identical instructions and expected result across conditions.");
        }

        Guard.Chronological(CreatedAt, publishedAt, nameof(PublishedAt));
        Status = ExperimentStatus.Published;
        PublishedAt = publishedAt;
    }

    public ExperimentAccessLink IssueAccessLink(
        byte[] tokenHash,
        DateTimeOffset createdAt,
        DateTimeOffset? expiresAt = null,
        bool isVerification = false)
    {
        if (Status != ExperimentStatus.Published)
        {
            throw new DomainRuleViolationException(
                "Access links can only be issued for a published experiment.");
        }

        if (_accessLinks.Any(item => item.TokenHash.SequenceEqual(tokenHash)))
        {
            throw new DomainRuleViolationException("The access token hash is already registered.");
        }

        var link = ExperimentAccessLink.Create(Id, tokenHash, createdAt, expiresAt, isVerification);
        _accessLinks.Add(link);
        return link;
    }

    public void Close(DateTimeOffset closedAt)
    {
        if (Status != ExperimentStatus.Published || PublishedAt is null)
        {
            throw new DomainRuleViolationException("Only a published experiment can be closed.");
        }

        Guard.Chronological(PublishedAt.Value, closedAt, nameof(ClosedAt));
        Status = ExperimentStatus.Closed;
        ClosedAt = closedAt;
    }

    public void Archive()
    {
        if (Status != ExperimentStatus.Closed)
        {
            throw new DomainRuleViolationException("Only a closed experiment can be archived.");
        }

        Status = ExperimentStatus.Archived;
    }

    private void EnsureDraft()
    {
        if (Status != ExperimentStatus.Draft)
        {
            throw new DomainRuleViolationException(
                "Published experiment definitions are immutable.");
        }
    }
}
