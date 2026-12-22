using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Sessions;

public class Session : Entity, IAggregateRoot
{
	private readonly List<SessionInterfaceExecution> _interfaceExecutions = [];
	public Guid ExperimentAccessLinkId { get; private set; }
	public Guid ParticipantId { get; private set; }
	public Participant Participant { get; private set; } = null!;
	public bool IsVerification { get; private set; }
	public SessionStatus Status { get; private set; }
	public DateTimeOffset StartedAt { get; private set; }
	public DateTimeOffset? FinishedAt { get; private set; }
	public DateTimeOffset? AbandonedAt { get; private set; }
	public IReadOnlyCollection<SessionInterfaceExecution> InterfaceExecutions => _interfaceExecutions.AsReadOnly();


	#region Публічні методи

	/// <summary>
	/// Розпочинає виконання проходження.
	/// </summary>
	public static Session Start(Guid experimentAccessLinkId, string anonymousCode, DateTimeOffset startedAt,
		bool isVerification = false)
	{
		var participant = Participant.Create(anonymousCode, startedAt);
		var result = Guid.NewGuid();
		return new Session(result, experimentAccessLinkId, participant, startedAt, isVerification);
	}

	/// <summary>
	/// Додає інтерфейс до плану проходження.
	/// </summary>
	public SessionInterfaceExecution ScheduleInterface(Guid experimentInterfaceId, int presentationOrder,
		IEnumerable<TaskPresentation> tasks)
	{
		EnsureInProgress();
		if (_interfaceExecutions.Any(AnyScheduleInterface))
		{
			throw new DomainRuleViolationException("The session plan cannot change after interface execution has started.");
		}

		var order = Guard.Positive(presentationOrder, nameof(presentationOrder));
		if (_interfaceExecutions.Any(item => item.ExperimentInterfaceId == experimentInterfaceId))
		{
			throw new DomainRuleViolationException("The interface is already scheduled in this session.");
		}

		if (_interfaceExecutions.Any(item => item.PresentationOrder == order))
		{
			throw new DomainRuleViolationException($"Interface presentation order {order} is already used in this session.");
		}

		var execution = SessionInterfaceExecution.Create(Id, experimentInterfaceId, order, tasks);
		_interfaceExecutions.Add(execution);
		return execution;
	}

	/// <summary>
	/// Розпочинає виконання інтерфейсу.
	/// </summary>
	public void StartInterface(Guid executionId, DateTimeOffset startedAt)
	{
		EnsureInProgress();
		if (_interfaceExecutions.Any(AnyStartInterface))
		{
			throw new DomainRuleViolationException("Only one interface can be in progress in a session at a time.");
		}

		var execution = GetInterfaceExecution(executionId);
		if (_interfaceExecutions.Any(item => item.PresentationOrder < execution.PresentationOrder
			&& (item.Status is InterfaceExecutionStatus.Pending or InterfaceExecutionStatus.InProgress)))
		{
			throw new DomainRuleViolationException("Earlier interface conditions must finish before this one starts.");
		}

		execution.Start(startedAt);
	}

	/// <summary>
	/// Розпочинає виконання завдання.
	/// </summary>
	public void StartTask(Guid interfaceExecutionId, Guid taskExecutionId, DateTimeOffset startedAt)
	{
		EnsureInProgress();
		GetInterfaceExecution(interfaceExecutionId).StartTask(taskExecutionId, startedAt);
	}

	/// <summary>
	/// Завершує завдання та фіксує його результат.
	/// </summary>
	public void CompleteTask(Guid interfaceExecutionId, Guid taskExecutionId, DateTimeOffset finishedAt,
		TaskResultValidity? resultValidity = null, string? finalStateJson = null)
	{
		EnsureInProgress();
		GetInterfaceExecution(interfaceExecutionId).CompleteTask(taskExecutionId, finishedAt, resultValidity,
			finalStateJson);
	}

	/// <summary>
	/// Фіксує невдале виконання завдання.
	/// </summary>
	public void FailTask(Guid interfaceExecutionId, Guid taskExecutionId, DateTimeOffset finishedAt)
	{
		EnsureInProgress();
		GetInterfaceExecution(interfaceExecutionId).FailTask(taskExecutionId, finishedAt);
	}

	/// <summary>
	/// Позначає завдання як пропущене.
	/// </summary>
	public void SkipTask(Guid interfaceExecutionId, Guid taskExecutionId, DateTimeOffset finishedAt)
	{
		EnsureInProgress();
		GetInterfaceExecution(interfaceExecutionId).SkipTask(taskExecutionId, finishedAt);
	}

	/// <summary>
	/// Завершує виконання інтерфейсу.
	/// </summary>
	public void CompleteInterface(Guid executionId, DateTimeOffset finishedAt)
	{
		EnsureInProgress();
		GetInterfaceExecution(executionId).Complete(finishedAt);
	}

	/// <summary>
	/// Фіксує невдале виконання інтерфейсу.
	/// </summary>
	public void FailInterface(Guid executionId, DateTimeOffset finishedAt)
	{
		EnsureInProgress();
		GetInterfaceExecution(executionId).Fail(finishedAt);
	}

	/// <summary>
	/// Позначає інтерфейс як пропущений.
	/// </summary>
	public void SkipInterface(Guid executionId, DateTimeOffset finishedAt)
	{
		EnsureInProgress();
		GetInterfaceExecution(executionId).Skip(finishedAt);
	}

	/// <summary>
	/// Завершує поточну операцію проходження.
	/// </summary>
	public void Complete(DateTimeOffset finishedAt)
	{
		EnsureInProgress();
		if (_interfaceExecutions.Count == 0)
		{
			throw new DomainRuleViolationException("A session cannot complete without interface executions.");
		}

		if (_interfaceExecutions.Any(AnyComplete))
		{
			throw new DomainRuleViolationException("All interface executions must reach a terminal state before session completion.");
		}

		Guard.Chronological(StartedAt, finishedAt, nameof(FinishedAt));
		Status = SessionStatus.Completed;
		FinishedAt = finishedAt;
	}

	/// <summary>
	/// Припиняє виконання проходження.
	/// </summary>
	public void Abandon(DateTimeOffset abandonedAt)
	{
		EnsureInProgress();
		Guard.Chronological(StartedAt, abandonedAt, nameof(AbandonedAt));
		Status = SessionStatus.Abandoned;
		AbandonedAt = abandonedAt;
	// Поточний стан виконання інтерфейсу зберігається. Припинення проходження фіксується для всієї сесії.
	}

	/// <summary>
	/// Припиняє виконання проходження.
	/// </summary>
	public void Cancel(DateTimeOffset finishedAt)
	{
		EnsureInProgress();
		Guard.Chronological(StartedAt, finishedAt, nameof(FinishedAt));
		Status = SessionStatus.Cancelled;
		FinishedAt = finishedAt;
	}

	#endregion


	#region Приватні методи

	private Session()
	{
	}

	private Session(Guid id, Guid experimentAccessLinkId, Participant participant, DateTimeOffset startedAt,
		bool isVerification) : base(id)
	{
		ExperimentAccessLinkId = Guard.Identifier(experimentAccessLinkId, nameof(ExperimentAccessLinkId));
		Participant = participant ?? throw new DomainRuleViolationException("Participant is required.");
		ParticipantId = participant.Id;
		Status = SessionStatus.InProgress;
		StartedAt = startedAt;
		IsVerification = isVerification;
	}

	private SessionInterfaceExecution GetInterfaceExecution(Guid executionId)
	{
		return _interfaceExecutions.SingleOrDefault(item => item.Id == executionId) ?? throw new DomainRuleViolationException("The interface execution does not belong to this session.");
	}

	private void EnsureInProgress()
	{
		if (Status != SessionStatus.InProgress)
		{
			throw new DomainRuleViolationException("The session is no longer in progress.");
		}
	}

	private bool AnyScheduleInterface(SessionInterfaceExecution item)
	{
		return item.Status != InterfaceExecutionStatus.Pending;
	}

	private bool AnyStartInterface(SessionInterfaceExecution item)
	{
		return item.Status == InterfaceExecutionStatus.InProgress;
	}

	private bool AnyComplete(SessionInterfaceExecution item)
	{
		return item.Status is InterfaceExecutionStatus.Pending or InterfaceExecutionStatus.InProgress;
	}

	#endregion
}
