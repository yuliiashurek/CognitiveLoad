using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Experiments;

public enum MouseCoordinateSystem : short
{
    LegacyPixels = 1,
    NormalizedViewport = 2
}

// A researcher observation for one immutable task/interface definition, not a participant Session.
public sealed class ReferenceExecution : Entity
{
    private ReferenceExecution() { }

    private ReferenceExecution(Guid taskId, string templateKey, string interfaceVersion,
        string expectedResultJson, string actualResultJson, string actionsJson,
        string navigationJson, string mouseTrajectoryJson, int actionCount,
        double mousePathLength, double rawMousePathLength, MouseCoordinateSystem mouseCoordinateSystem,
        int viewportWidth, int viewportHeight, double devicePixelRatio, DateTimeOffset recordedAt) : base(Guid.NewGuid())
    {
        ExperimentTaskId = Guard.Identifier(taskId, nameof(taskId));
        HostedTemplateKey = Guard.Required(templateKey, nameof(templateKey), 120);
        InterfaceVersion = Guard.Required(interfaceVersion, nameof(interfaceVersion), 80);
        ExpectedResultJson = Guard.Required(expectedResultJson, nameof(expectedResultJson), 16_000);
        ActualResultJson = Guard.Required(actualResultJson, nameof(actualResultJson), 16_000);
        ActionsJson = Guard.Required(actionsJson, nameof(actionsJson), 100_000);
        NavigationJson = Guard.Required(navigationJson, nameof(navigationJson), 100_000);
        MouseTrajectoryJson = Guard.Required(mouseTrajectoryJson, nameof(mouseTrajectoryJson), 1_000_000);
        ActionCount = Guard.Positive(actionCount, nameof(actionCount));
        if (!double.IsFinite(mousePathLength) || mousePathLength <= 0)
            throw new DomainRuleViolationException("A positive finite reference mouse path is required.");
        MousePathLength = mousePathLength;
        if (!double.IsFinite(rawMousePathLength) || rawMousePathLength <= 0)
            throw new DomainRuleViolationException("A positive finite raw reference mouse path is required.");
        if (mouseCoordinateSystem != MouseCoordinateSystem.NormalizedViewport)
            throw new DomainRuleViolationException("New reference executions must use normalized viewport coordinates.");
        if (viewportWidth <= 0 || viewportHeight <= 0 || !double.IsFinite(devicePixelRatio) || devicePixelRatio <= 0)
            throw new DomainRuleViolationException("Valid viewport metadata is required.");
        RawMousePathLength = rawMousePathLength;
        MouseCoordinateSystem = mouseCoordinateSystem;
        ViewportWidth = viewportWidth;
        ViewportHeight = viewportHeight;
        DevicePixelRatio = devicePixelRatio;
        RecordedAt = recordedAt;
    }

    public Guid ExperimentTaskId { get; private set; }
    public string HostedTemplateKey { get; private set; } = "";
    public string InterfaceVersion { get; private set; } = "";
    public string ExpectedResultJson { get; private set; } = "{}";
    public string ActualResultJson { get; private set; } = "{}";
    public string ActionsJson { get; private set; } = "[]";
    public string NavigationJson { get; private set; } = "[]";
    public string MouseTrajectoryJson { get; private set; } = "[]";
    public int ActionCount { get; private set; }
    public double MousePathLength { get; private set; }
    public double? RawMousePathLength { get; private set; }
    public MouseCoordinateSystem MouseCoordinateSystem { get; private set; }
    public int? ViewportWidth { get; private set; }
    public int? ViewportHeight { get; private set; }
    public double? DevicePixelRatio { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }

    public static ReferenceExecution Record(Guid taskId, string templateKey, string interfaceVersion,
        string expectedResultJson, string actualResultJson, string actionsJson,
        string navigationJson, string mouseTrajectoryJson, int actionCount,
        double mousePathLength, double rawMousePathLength, MouseCoordinateSystem mouseCoordinateSystem,
        int viewportWidth, int viewportHeight, double devicePixelRatio, DateTimeOffset recordedAt) =>
        new(taskId, templateKey, interfaceVersion, expectedResultJson, actualResultJson,
            actionsJson, navigationJson, mouseTrajectoryJson, actionCount, mousePathLength, rawMousePathLength,
            mouseCoordinateSystem, viewportWidth, viewportHeight, devicePixelRatio, recordedAt);

    public void Confirm(DateTimeOffset at)
    {
        if (ConfirmedAt is not null)
            throw new DomainRuleViolationException("Reference execution is already confirmed.");
        Guard.Chronological(RecordedAt, at, nameof(ConfirmedAt));
        ConfirmedAt = at;
    }
}
