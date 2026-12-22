using CognitiveLoad.Domain.Common;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;

namespace CognitiveLoad.Application.Sessions;

public class SessionFactory : ISessionFactory
{

	#region Публічні методи

	/// <summary>
	/// Створює сесію та планує виконання інтерфейсів після перевірки доступу й порядку умов.
	/// </summary>
	public Session Create(Experiment experiment, ExperimentAccessLink accessLink, string anonymousCode,
		IReadOnlyList<Guid> interfacePresentationOrder, DateTimeOffset startedAt)
	{
		ArgumentNullException.ThrowIfNull(experiment);
		ArgumentNullException.ThrowIfNull(accessLink);
		ArgumentNullException.ThrowIfNull(interfacePresentationOrder);
		if (experiment.Status != ExperimentStatus.Published)
		{
			throw new DomainRuleViolationException("A session can only start for a published experiment.");
		}

		if (accessLink.ExperimentId != experiment.Id || !HasAccessLink(experiment, accessLink.Id))
		{
			throw new DomainRuleViolationException("The access link does not belong to the experiment.");
		}

		if (!accessLink.IsUsableAt(startedAt))
		{
			throw new DomainRuleViolationException("The access link is not active at session start.");
		}

		var distinctIds = new HashSet<Guid>(interfacePresentationOrder);
		if (IsPresentationOrderInvalid(distinctIds.Count, accessLink, experiment, interfacePresentationOrder))
		{
			throw new DomainRuleViolationException("The interface presentation order must contain every experiment interface exactly once.");
		}

		var interfacesById = new Dictionary<Guid, ExperimentInterface>();
		foreach (var experimentInterface in experiment.Interfaces)
		{
			interfacesById.Add(experimentInterface.Id, experimentInterface);
		}

		if (HasUnknownInterface(distinctIds, interfacesById))
		{
			throw new DomainRuleViolationException("The presentation order contains an interface from another experiment.");
		}

		var session = Session.Start(accessLink.Id, anonymousCode, startedAt, accessLink.IsVerification);
		for (var index = 0; index < interfacePresentationOrder.Count; index++)
		{
			var interfaceId = interfacePresentationOrder[index];
			var experimentInterface = interfacesById[interfaceId];
			var taskPlan = CreateTaskPlan(experimentInterface);
			session.ScheduleInterface(experimentInterface.Id, index + 1, taskPlan);
		}

		return session;
	}

	#endregion


	#region Приватні методи

	private static bool HasAccessLink(Experiment experiment, Guid linkId)
	{
		foreach (var link in experiment.AccessLinks)
		{
			if (link.Id == linkId)
			{
				return true;
			}
		}

		return false;
	}

	private static bool IsPresentationOrderInvalid(int distinctCount, ExperimentAccessLink accessLink,
		Experiment experiment, IReadOnlyList<Guid> presentationOrder)
	{
		var missesInterfaces = !accessLink.IsVerification && distinctCount != experiment.Interfaces.Count;
		return distinctCount == 0 || missesInterfaces || distinctCount != presentationOrder.Count;
	}

	private static bool HasUnknownInterface(HashSet<Guid> interfaceIds,
		Dictionary<Guid, ExperimentInterface> interfacesById)
	{
		foreach (var interfaceId in interfaceIds)
		{
			if (!interfacesById.ContainsKey(interfaceId))
			{
				return true;
			}
		}

		return false;
	}

	private static IEnumerable<TaskPresentation> CreateTaskPlan(ExperimentInterface experimentInterface)
	{
		// Завдання залишаються впорядкованими незалежно від порядку умов експерименту.
		var orderedTasks = experimentInterface.Tasks.OrderBy(GetDefaultPresentationOrder);
		foreach (var task in orderedTasks)
		{
			yield return new TaskPresentation(task.Id, task.DefaultPresentationOrder);
		}
	}

	private static int GetDefaultPresentationOrder(ExperimentTask task)
	{
		return task.DefaultPresentationOrder;
	}

	#endregion
}
