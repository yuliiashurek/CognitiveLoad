namespace CognitiveLoad.Contracts;

public static class ExperimentComparison
{

	#region Публічні методи

	// Відсутні вимірювання не замінюємо нулями; порівнюємо повні набори в межах однієї сесії.
	/// <summary>
	/// Перевіряє придатність вимірювань для порівняння.
	/// </summary>
	public static IReadOnlyList<ExperimentDatasetRow> Eligible(IEnumerable<ExperimentDatasetRow> rows)
	{
		return rows.Where(WhereEligible).ToArray();
	}

	/// <summary>
	/// Відбирає повні набори вимірювань для порівняння.
	/// </summary>
	public static IReadOnlyList<ExperimentDatasetRow> CompleteSets(IEnumerable<ExperimentDatasetRow> rows,
		IReadOnlyCollection<Guid> interfaces)
	{
		var eligible = Eligible(rows);
		var sessions = eligible.GroupBy(GetSessionId)
			.Where(g => interfaces.All(id => g.Any(r => r.ExperimentInterfaceId == id))).Select(GetKey).ToHashSet();
		var resultSource = eligible;
		System.ArgumentNullException.ThrowIfNull(resultSource, "source");
		var resultItems = new List<ExperimentDatasetRow>();
		foreach (var item in resultSource)
		{
			if (!(sessions.Contains(item.SessionId)))
			{
				continue;
			}

			resultItems.Add(item);
		}

		return resultItems.ToArray();
	}

	/// <summary>
	/// Обчислює середнє значення придатних вимірювань.
	/// </summary>
	public static (double? Mean, int Count) Mean(IEnumerable<ExperimentDatasetRow> rows,
		Func<ExperimentDatasetRow, double?> select)
	{
		var valuesSource = rows.Select(select);
		System.ArgumentNullException.ThrowIfNull(valuesSource, "source");
		var valuesItems = new List<double>();
		foreach (var item2 in valuesSource)
		{
			if (!(item2.HasValue && double.IsFinite(item2.Value)))
			{
				continue;
			}

			var selectedItem = item2!.Value;
			valuesItems.Add(selectedItem);
		}

		var values = valuesItems.ToArray();
		return (values.Length == 0 ? null : values.Average(), values.Length);
	}

	#endregion


	#region Приватні методи

	private static bool WhereEligible(ExperimentDatasetRow r)
	{
		return !r.IsVerification && !r.TechnicalFailure && r.FinishedAt.HasValue && r.TaskSuccess.HasValue;
	}

	private static Guid GetSessionId(ExperimentDatasetRow r)
	{
		return r.SessionId;
	}

	private static Guid GetKey(IGrouping<Guid, ExperimentDatasetRow> g)
	{
		return g.Key;
	}

	#endregion
}
