using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Sessions;

public sealed class SessionInterfaceExecution : Entity
{
    private readonly List<SessionTaskExecution> _taskExecutions = [];

    private SessionInterfaceExecution()
    {
    }

    private SessionInterfaceExecution(
        Guid id,
        Guid sessionId,
        Guid experimentInterfaceId,
        int presentationOrder,
        IEnumerable<TaskPresentation> tasks)
        : base(id)
    {
        SessionId = Guard.Identifier(sessionId, nameof(SessionId));
        ExperimentInterfaceId = Guard.Identifier(
            experimentInterfaceId,
            nameof(ExperimentInterfaceId));
        PresentationOrder = Guard.Positive(presentationOrder, nameof(PresentationOrder));
        Status = InterfaceExecutionStatus.Pending;

        var taskList = tasks?.ToArray()
            ?? throw new DomainRuleViolationException("Task presentations are required.");
        if (taskList.Length == 0)
        {
            throw new DomainRuleViolationException(
                "An interface execution must contain at least one task execution.");
        }

        if (taskList.Select(item => item.ExperimentTaskId).Distinct().Count() != taskList.Length)
        {
            throw new DomainRuleViolationException(
                "A task cannot appear more than once in an interface execution.");
        }

        if (taskList.Select(item => item.PresentationOrder).Distinct().Count() != taskList.Length)
        {
            throw new DomainRuleViolationException(
                "Task presentation orders must be unique within an interface execution.");
        }

        _taskExecutions.AddRange(taskList.Select(item => SessionTaskExecution.Create(
            Id,
            item.ExperimentTaskId,
            item.PresentationOrder)));
    }

    public Guid SessionId { get; private set; }

    public Guid ExperimentInterfaceId { get; private set; }

    public InterfaceExecutionStatus Status { get; private set; }

    public int PresentationOrder { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    public IReadOnlyCollection<SessionTaskExecution> TaskExecutions => _taskExecutions.AsReadOnly();

    internal static SessionInterfaceExecution Create(
        Guid sessionId,
        Guid experimentInterfaceId,
        int presentationOrder,
        IEnumerable<TaskPresentation> tasks)
    {
        return new SessionInterfaceExecution(
            Guid.NewGuid(),
            sessionId,
            experimentInterfaceId,
            presentationOrder,
            tasks);
    }

    internal void Start(DateTimeOffset startedAt)
    {
        EnsureStatus(InterfaceExecutionStatus.Pending);
        Status = InterfaceExecutionStatus.InProgress;
        StartedAt = startedAt;
    }

    internal void StartTask(Guid taskExecutionId, DateTimeOffset startedAt)
    {
        EnsureStatus(InterfaceExecutionStatus.InProgress);

        if (_taskExecutions.Any(item => item.Status == TaskExecutionStatus.InProgress))
        {
            throw new DomainRuleViolationException(
                "Only one task can be in progress in an interface execution at a time.");
        }

        GetTaskExecution(taskExecutionId).Start(startedAt);
    }

    internal void CompleteTask(Guid taskExecutionId, DateTimeOffset finishedAt,
        TaskResultValidity? resultValidity = null, string? finalStateJson = null)
    {
        EnsureStatus(InterfaceExecutionStatus.InProgress);
        GetTaskExecution(taskExecutionId).Complete(finishedAt, resultValidity, finalStateJson);
    }

    internal void FailTask(Guid taskExecutionId, DateTimeOffset finishedAt)
    {
        EnsureStatus(InterfaceExecutionStatus.InProgress);
        GetTaskExecution(taskExecutionId).Fail(finishedAt);
    }

    internal void SkipTask(Guid taskExecutionId, DateTimeOffset finishedAt)
    {
        EnsureStatus(InterfaceExecutionStatus.InProgress);
        GetTaskExecution(taskExecutionId).Skip(finishedAt);
    }

    internal void Complete(DateTimeOffset finishedAt)
    {
        EnsureStatus(InterfaceExecutionStatus.InProgress);

        if (_taskExecutions.Any(item =>
                item.Status is TaskExecutionStatus.Pending or TaskExecutionStatus.InProgress))
        {
            throw new DomainRuleViolationException(
                "All task executions must reach a terminal state before interface completion.");
        }

        Finish(InterfaceExecutionStatus.Completed, finishedAt);
    }

    internal void Fail(DateTimeOffset finishedAt)
    {
        EnsureStatus(InterfaceExecutionStatus.InProgress);
        Finish(InterfaceExecutionStatus.Failed, finishedAt);
    }

    internal void Skip(DateTimeOffset finishedAt)
    {
        EnsureStatus(InterfaceExecutionStatus.Pending);
        Status = InterfaceExecutionStatus.Skipped;
        FinishedAt = finishedAt;
    }

    private void Finish(InterfaceExecutionStatus status, DateTimeOffset finishedAt)
    {
        Guard.Chronological(StartedAt!.Value, finishedAt, nameof(FinishedAt));
        Status = status;
        FinishedAt = finishedAt;
    }

    private SessionTaskExecution GetTaskExecution(Guid taskExecutionId)
    {
        return _taskExecutions.SingleOrDefault(item => item.Id == taskExecutionId)
            ?? throw new DomainRuleViolationException(
                "The task execution does not belong to this interface execution.");
    }

    private void EnsureStatus(InterfaceExecutionStatus expected)
    {
        if (Status != expected)
        {
            throw new DomainRuleViolationException(
                $"Interface execution must be {expected} for this operation.");
        }
    }
}
