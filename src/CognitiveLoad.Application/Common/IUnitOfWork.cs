namespace CognitiveLoad.Application.Common;

public interface IUnitOfWork
{
	/// <summary>
	/// Зберігає накопичені зміни в базі даних.
	/// </summary>
	Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
