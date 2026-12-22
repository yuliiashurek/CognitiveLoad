namespace CognitiveLoad.Application.Sessions;

public interface IParticipantSessionService
{
	/// <summary>
	/// Перевіряє право доступу до експерименту.
	/// </summary>
	Task<PublicExperimentView> ValidateAccessAsync(string rawToken, CancellationToken cancellationToken);
	/// <summary>
	/// Розпочинає виконання проходження.
	/// </summary>
	Task<StartedSessionView> StartAsync(string rawToken, StartSessionCommand command,
		CancellationToken cancellationToken);
	/// <summary>
	/// Повертає план проходження інтерфейсів і завдань.
	/// </summary>
	Task<SessionPlanView> GetPlanAsync(Guid sessionId, CancellationToken cancellationToken);
	/// <summary>
	/// Розпочинає виконання інтерфейсу.
	/// </summary>
	Task<SessionPlanView> StartInterfaceAsync(Guid sessionId, Guid interfaceExecutionId,
		CancellationToken cancellationToken);
	/// <summary>
	/// Виконує перехід між станами завдання.
	/// </summary>
	Task<SessionPlanView> TransitionTaskAsync(Guid sessionId, Guid interfaceExecutionId, Guid taskExecutionId,
		TaskExecutionTransition transition, CancellationToken cancellationToken, string? finalStateJson = null);
	/// <summary>
	/// Завершує виконання інтерфейсу.
	/// </summary>
	Task<SessionPlanView> CompleteInterfaceAsync(Guid sessionId, Guid interfaceExecutionId,
		CancellationToken cancellationToken);
	/// <summary>
	/// Завершує сесію учасника.
	/// </summary>
	Task<SessionPlanView> CompleteSessionAsync(Guid sessionId, CancellationToken cancellationToken);
	/// <summary>
	/// Фіксує припинення сесії учасником.
	/// </summary>
	Task<SessionPlanView> AbandonSessionAsync(Guid sessionId, CancellationToken cancellationToken);
}
