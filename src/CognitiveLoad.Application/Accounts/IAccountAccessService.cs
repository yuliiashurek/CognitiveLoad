namespace CognitiveLoad.Application.Accounts;

public interface IAccountAccessService
{
	/// <summary>
	/// Перевіряє наявність заповненого профілю користувача.
	/// </summary>
	Task<bool> HasProfileAsync(Guid accountId, CancellationToken ct);
	/// <summary>
	/// Перевіряє належність ресурсів поточному користувачу.
	/// </summary>
	Task<bool> OwnsResourcesAsync(Guid owner, Guid? experimentId, Guid? taskId, Guid? taskExecutionId,
		CancellationToken ct);
}
