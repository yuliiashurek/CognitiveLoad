using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Application.Sessions;

public static class ConditionOrderPlanner
{

	#region Публічні методи

	/// <summary>
	/// Визначає порядок показу умов, циклічно зміщуючи їх для наступних проходжень.
	/// </summary>
	public static IReadOnlyList<Guid> Assign(IReadOnlyList<ExperimentInterface> interfaces, long ordinal)
	{
		if (ordinal <= 0)
		{
			throw new ArgumentOutOfRangeException(nameof(ordinal));
		}

		var orderedInterfaces = interfaces.OrderBy(GetDefaultPresentationOrder);
		var orderedIds = new List<Guid>();
		foreach (var experimentInterface in orderedInterfaces)
		{
			orderedIds.Add(experimentInterface.Id);
		}

		var ordered = orderedIds.ToArray();
		if (ordered.Length < 2 || HasInterfaceWithoutCondition(interfaces))
		{
			return ordered;
		}

		// Після останньої умови продовжуємо з початку, зберігаючи взаємний порядок.
		var offset = (int)((ordinal - 1) % ordered.Length);
		var result = new Guid[ordered.Length];
		for (var index = 0; index < ordered.Length; index++)
		{
			var sourceIndex = (int)(((long)index + offset) % ordered.Length);
			result[index] = ordered[sourceIndex];
		}

		return result;
	}

	#endregion


	#region Приватні методи

	private static int GetDefaultPresentationOrder(ExperimentInterface item)
	{
		return item.DefaultPresentationOrder;
	}

	private static bool HasInterfaceWithoutCondition(IReadOnlyList<ExperimentInterface> interfaces)
	{
		foreach (var experimentInterface in interfaces)
		{
			if (experimentInterface.ConditionCode is null)
			{
				return true;
			}
		}

		return false;
	}

	#endregion
}
