using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Sessions;

public sealed class SessionTaskExecution : Entity
{
    private SessionTaskExecution()
    {
    }

    private SessionTaskExecution(
        Guid id,
        Guid sessionInterfaceExecutionId,
        Guid experimentTaskId,
        int presentationOrder)
        : base(id)
    {
        SessionInterfaceExecutionId = Guard.Identifier(
            sessionInterfaceExecutionId,
            nameof(SessionInterfaceExecutionId));
        ExperimentTaskId = Guard.Identifier(experimentTaskId, nameof(ExperimentTaskId));
        PresentationOrder = Guard.Positive(presentationOrder, nameof(PresentationOrder));
        Status = TaskExecutionStatus.Pending;
    }

    public Guid SessionInterfaceExecutionId { get; private set; }

    public Guid ExperimentTaskId { get; private set; }

    public TaskExecutionStatus Status { get; private set; }

    public int PresentationOrder { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }
    public TaskResultValidity? ResultValidity { get; private set; }
    public string? FinalStateJson { get; private set; }

    internal static SessionTaskExecution Create(
        Guid sessionInterfaceExecutionId,
        Guid experimentTaskId,
        int presentationOrder)
    {
        return new SessionTaskExecution(
            Guid.NewGuid(),
            sessionInterfaceExecutionId,
            experimentTaskId,
            presentationOrder);
    }

    internal void Start(DateTimeOffset startedAt)
    {
        EnsureStatus(TaskExecutionStatus.Pending);
        Status = TaskExecutionStatus.InProgress;
        StartedAt = startedAt;
    }

    internal void Complete(DateTimeOffset finishedAt, TaskResultValidity? resultValidity = null,
        string? finalStateJson = null)
    {
        EnsureStatus(TaskExecutionStatus.InProgress);
        if (resultValidity.HasValue && !Enum.IsDefined(resultValidity.Value))
            throw new DomainRuleViolationException("Unknown task result validity.");
        ResultValidity = resultValidity;
        FinalStateJson = finalStateJson;
        Finish(TaskExecutionStatus.Completed, finishedAt);
    }

    internal void Fail(DateTimeOffset finishedAt)
    {
        EnsureStatus(TaskExecutionStatus.InProgress);
        Finish(TaskExecutionStatus.Failed, finishedAt);
    }

    internal void Skip(DateTimeOffset finishedAt)
    {
        EnsureStatus(TaskExecutionStatus.Pending);
        Status = TaskExecutionStatus.Skipped;
        FinishedAt = finishedAt;
    }

    private void Finish(TaskExecutionStatus status, DateTimeOffset finishedAt)
    {
        Guard.Chronological(StartedAt!.Value, finishedAt, nameof(FinishedAt));
        Status = status;
        FinishedAt = finishedAt;
    }

    private void EnsureStatus(TaskExecutionStatus expected)
    {
        if (Status != expected)
        {
            throw new DomainRuleViolationException(
                $"Task execution must be {expected} for this operation.");
        }
    }
}
