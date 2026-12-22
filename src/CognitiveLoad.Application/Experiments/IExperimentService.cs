namespace CognitiveLoad.Application.Experiments;

public interface IExperimentService
{
	/// <summary>
	/// Створює новий об'єкт експерименту.
	/// </summary>
	Task<ExperimentView> CreateAsync(CreateExperimentCommand command, CancellationToken cancellationToken);
	/// <summary>
	/// Зберігає зміни експерименту.
	/// </summary>
	Task<ExperimentView> UpdateAsync(Guid id, UpdateExperimentCommand command, CancellationToken cancellationToken);
	/// <summary>
	/// Видаляє запис експерименту.
	/// </summary>
	Task DeleteAsync(Guid id, CancellationToken cancellationToken);
	/// <summary>
	/// Повертає дані експерименту.
	/// </summary>
	Task<ExperimentView> GetAsync(Guid id, CancellationToken cancellationToken);
	/// <summary>
	/// Повертає дані експерименту.
	/// </summary>
	Task<IReadOnlyList<ExperimentSummaryView>> ListAsync(CancellationToken cancellationToken);
	/// <summary>
	/// Додає інтерфейс до експерименту.
	/// </summary>
	Task<ExperimentView> AddInterfaceAsync(Guid experimentId, AddExperimentInterfaceCommand command,
		CancellationToken cancellationToken);
	/// <summary>
	/// Оновлює опис і налаштування інтерфейсу.
	/// </summary>
	Task<ExperimentView> UpdateInterfaceAsync(Guid experimentId, Guid interfaceId,
		AddExperimentInterfaceCommand command, CancellationToken cancellationToken);
	/// <summary>
	/// Установлює правила збирання даних погляду.
	/// </summary>
	Task<ExperimentView> SetGazeTrackingPolicyAsync(Guid experimentId, SetGazeTrackingPolicyCommand command,
		CancellationToken cancellationToken);
	/// <summary>
	/// Установлює порядок опитування після виконання завдань.
	/// </summary>
	Task<ExperimentView> SetPostTaskAssessmentPolicyAsync(Guid experimentId, SetPostTaskAssessmentPolicyCommand command,
		CancellationToken cancellationToken);
	/// <summary>
	/// Додає завдання до інтерфейсу експерименту.
	/// </summary>
	Task<ExperimentView> AddTaskAsync(Guid experimentId, Guid interfaceId, AddExperimentTaskCommand command,
		CancellationToken cancellationToken);
	/// <summary>
	/// Додає окремий крок завдання.
	/// </summary>
	Task<ExperimentView> AddTaskStepAsync(Guid experimentId, Guid taskId, UpsertExperimentTaskStepCommand command,
		CancellationToken cancellationToken);
	/// <summary>
	/// Оновлює інструкцію та налаштування кроку завдання.
	/// </summary>
	Task<ExperimentView> UpdateTaskStepAsync(Guid experimentId, Guid taskId, Guid stepId,
		UpsertExperimentTaskStepCommand command, CancellationToken cancellationToken);
	/// <summary>
	/// Видаляє крок завдання.
	/// </summary>
	Task<ExperimentView> DeleteTaskStepAsync(Guid experimentId, Guid taskId, Guid stepId,
		CancellationToken cancellationToken);
	/// <summary>
	/// Оновлює текст завдання та його кроків.
	/// </summary>
	Task<ExperimentView> ReviseTaskPresentationAsync(Guid experimentId, Guid taskId,
		ReviseExperimentTaskPresentationCommand command, CancellationToken cancellationToken);
	/// <summary>
	/// Публікує експеримент після перевірки його готовності.
	/// </summary>
	Task<ExperimentView> PublishAsync(Guid experimentId, CancellationToken cancellationToken);
	/// <summary>
	/// Створює посилання для доступу до експерименту.
	/// </summary>
	Task<CreatedAccessLinkView> CreateAccessLinkAsync(Guid experimentId, CreateAccessLinkCommand command,
		CancellationToken cancellationToken);
	/// <summary>
	/// Припиняє виконання експерименту.
	/// </summary>
	Task<ExperimentView> CloseAsync(Guid experimentId, CancellationToken cancellationToken);
}
