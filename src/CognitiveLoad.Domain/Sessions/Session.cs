using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Sessions;

public sealed class Session : Entity, IAggregateRoot
{
    private readonly List<SessionInterfaceExecution> _interfaceExecutions = [];

    private Session()
    {
    }

    private Session(
        Guid id,
        Guid experimentAccessLinkId,
        Participant participant,
        DateTimeOffset startedAt,
        bool isVerification)
        : base(id)
    {
        ExperimentAccessLinkId = Guard.Identifier(
            experimentAccessLinkId,
            nameof(ExperimentAccessLinkId));
        Participant = participant ?? throw new DomainRuleViolationException("Participant is required.");
        ParticipantId = participant.Id;
        Status = SessionStatus.InProgress;
        StartedAt = startedAt;
        IsVerification = isVerification;
    }

    public Guid ExperimentAccessLinkId { get; private set; }

    public Guid ParticipantId { get; private set; }

    public Participant Participant { get; private set; } = null!;
    public bool IsVerification { get; private set; }

    public SessionStatus Status { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    public DateTimeOffset? AbandonedAt { get; private set; }

    public IReadOnlyCollection<SessionInterfaceExecution> InterfaceExecutions =>
        _interfaceExecutions.AsReadOnly();

    public static Session Start(
        Guid experimentAccessLinkId,
        string anonymousCode,
        DateTimeOffset startedAt,
        bool isVerification = false)
    {
        var participant = Participant.Create(anonymousCode, startedAt);
        return new Session(Guid.NewGuid(), experimentAccessLinkId, participant, startedAt, isVerification);
    }

    public SessionInterfaceExecution ScheduleInterface(
        Guid experimentInterfaceId,
        int presentationOrder,
        IEnumerable<TaskPresentation> tasks)
    {
        EnsureInProgress();

        if (_interfaceExecutions.Any(item => item.Status != InterfaceExecutionStatus.Pending))
        {
            throw new DomainRuleViolationException(
                "The session plan cannot change after interface execution has started.");
        }

        var order = Guard.Positive(presentationOrder, nameof(presentationOrder));
        if (_interfaceExecutions.Any(item => item.ExperimentInterfaceId == experimentInterfaceId))
        {
            throw new DomainRuleViolationException(
                "The interface is already scheduled in this session.");
        }

        if (_interfaceExecutions.Any(item => item.PresentationOrder == order))
        {
            throw new DomainRuleViolationException(
                $"Interface presentation order {order} is already used in this session.");
        }

        var execution = SessionInterfaceExecution.Create(
            Id,
            experimentInterfaceId,
            order,
            tasks);

        _interfaceExecutions.Add(execution);
        return execution;
    }

    public void StartInterface(Guid executionId, DateTimeOffset startedAt)
    {
        EnsureInProgress();

        if (_interfaceExecutions.Any(item => item.Status == InterfaceExecutionStatus.InProgress))
        {
            throw new DomainRuleViolationException(
                "Only one interface can be in progress in a session at a time.");
        }
        var execution = GetInterfaceExecution(executionId);
        if (_interfaceExecutions.Any(item => item.PresentationOrder < execution.PresentationOrder
            && (item.Status is InterfaceExecutionStatus.Pending or InterfaceExecutionStatus.InProgress)))
            throw new DomainRuleViolationException("Earlier interface conditions must finish before this one starts.");
        execution.Start(startedAt);
    }

    public void StartTask(Guid interfaceExecutionId, Guid taskExecutionId, DateTimeOffset startedAt)
    {
        EnsureInProgress();
        GetInterfaceExecution(interfaceExecutionId).StartTask(taskExecutionId, startedAt);
    }

    public void CompleteTask(Guid interfaceExecutionId, Guid taskExecutionId, DateTimeOffset finishedAt,
        TaskResultValidity? resultValidity = null, string? finalStateJson = null)
    {
        EnsureInProgress();
        GetInterfaceExecution(interfaceExecutionId).CompleteTask(taskExecutionId, finishedAt, resultValidity, finalStateJson);
    }

    public void FailTask(Guid interfaceExecutionId, Guid taskExecutionId, DateTimeOffset finishedAt)
    {
        EnsureInProgress();
        GetInterfaceExecution(interfaceExecutionId).FailTask(taskExecutionId, finishedAt);
    }

    public void SkipTask(Guid interfaceExecutionId, Guid taskExecutionId, DateTimeOffset finishedAt)
    {
        EnsureInProgress();
        GetInterfaceExecution(interfaceExecutionId).SkipTask(taskExecutionId, finishedAt);
    }

    public void CompleteInterface(Guid executionId, DateTimeOffset finishedAt)
    {
        EnsureInProgress();
        GetInterfaceExecution(executionId).Complete(finishedAt);
    }

    public void FailInterface(Guid executionId, DateTimeOffset finishedAt)
    {
        EnsureInProgress();
        GetInterfaceExecution(executionId).Fail(finishedAt);
    }

    public void SkipInterface(Guid executionId, DateTimeOffset finishedAt)
    {
        EnsureInProgress();
        GetInterfaceExecution(executionId).Skip(finishedAt);
    }

    public void Complete(DateTimeOffset finishedAt)
    {
        EnsureInProgress();

        if (_interfaceExecutions.Count == 0)
        {
            throw new DomainRuleViolationException(
                "A session cannot complete without interface executions.");
        }

        if (_interfaceExecutions.Any(item =>
                item.Status is InterfaceExecutionStatus.Pending
                    or InterfaceExecutionStatus.InProgress))
        {
            throw new DomainRuleViolationException(
                "All interface executions must reach a terminal state before session completion.");
        }

        Guard.Chronological(StartedAt, finishedAt, nameof(FinishedAt));
        Status = SessionStatus.Completed;
        FinishedAt = finishedAt;
    }

    public void Abandon(DateTimeOffset abandonedAt)
    {
        EnsureInProgress();
        Guard.Chronological(StartedAt, abandonedAt, nameof(AbandonedAt));
        Status = SessionStatus.Abandoned;
        AbandonedAt = abandonedAt;

        // An in-progress interface remains in its factual state. Abandonment is a session outcome.
    }

    public void Cancel(DateTimeOffset finishedAt)
    {
        EnsureInProgress();
        Guard.Chronological(StartedAt, finishedAt, nameof(FinishedAt));
        Status = SessionStatus.Cancelled;
        FinishedAt = finishedAt;
    }

    private SessionInterfaceExecution GetInterfaceExecution(Guid executionId)
    {
        return _interfaceExecutions.SingleOrDefault(item => item.Id == executionId)
            ?? throw new DomainRuleViolationException(
                "The interface execution does not belong to this session.");
    }

    private void EnsureInProgress()
    {
        if (Status != SessionStatus.InProgress)
        {
            throw new DomainRuleViolationException("The session is no longer in progress.");
        }
    }
}
