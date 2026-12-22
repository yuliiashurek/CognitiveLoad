using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;

namespace CognitiveLoad.Application.Sessions;

public interface ISessionFactory
{
	/// <summary>
	/// Створює новий об'єкт проходження.
	/// </summary>
	Session Create(Experiment experiment, ExperimentAccessLink accessLink, string anonymousCode,
		IReadOnlyList<Guid> interfacePresentationOrder, DateTimeOffset startedAt);
}
