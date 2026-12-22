using CognitiveLoad.Application.Models;

namespace CognitiveLoad.Application.Analytics;

public static class IntegralCohortPolicy
{
	public const int MinimumPassages = 5;
	public const string Version = "interface-cohort-5-extreme-v1";

	#region Публічні методи

	/// <summary>
	/// Перевіряє придатність проходжень кожного інтерфейсу та позначає екстремальні відхилення.
	/// Початкові вимірювання й відповіді опитування залишаються збереженими.
	/// </summary>
	public static void Apply(IReadOnlyList<ExperimentDatasetRow> rows)
	{
		foreach (var row in rows)
		{
			row.IntegralIndexVersion += "+" + Version;
		}

		foreach (var row in rows)
		{
			if (row.IsVerification)
			{
				row.IntegralIndex = row.IntegralIndexDifference = null;
				row.IntegralIndexStatus = "reference-execution";
				row.IntegralIndexNote = "Еталон є базою порівняння. Інтегральний показник обчислюється для проходжень учасників.";
			}
		}

		var participantRows = ParticipantRows(rows);
		foreach (var cohort in participantRows.GroupBy(GetInterfaceId))
		{
			var candidates = ReadyRows(cohort);
			var extremes = FindExtremes(candidates);
			var excludedSessions = ExcludedSessions(candidates, extremes);
			var eligibleCount = CountEligibleSessions(cohort, excludedSessions);
			ApplyCohortResults(cohort, candidates, extremes, excludedSessions, eligibleCount);
		}
	}

	#endregion


	#region Приватні методи

	private static IEnumerable<ExperimentDatasetRow> ParticipantRows(IReadOnlyList<ExperimentDatasetRow> rows)
	{
		foreach (var row in rows)
		{
			if (!row.IsVerification)
			{
				yield return row;
			}
		}
	}

	private static Guid GetInterfaceId(ExperimentDatasetRow row)
	{
		return row.ExperimentInterfaceId;
	}

	private static Guid GetTaskId(ExperimentDatasetRow row)
	{
		return row.ExperimentTaskId;
	}

	private static Guid GetSessionId(ExperimentDatasetRow row)
	{
		return row.SessionId;
	}

	private static bool IsReady(ExperimentDatasetRow row)
	{
		return (row.IntegralIndex.HasValue || row.IntegralIndexStatus == "awaiting-model")
			&& row.FinishedAt.HasValue && !row.TechnicalFailure;
	}

	private static ExperimentDatasetRow[] ReadyRows(IEnumerable<ExperimentDatasetRow> rows)
	{
		var result = new List<ExperimentDatasetRow>();
		foreach (var row in rows)
		{
			if (IsReady(row))
			{
				result.Add(row);
			}
		}

		return result.ToArray();
	}

	private static Dictionary<Guid, string> FindExtremes(ExperimentDatasetRow[] candidates)
	{
		var extremes = new Dictionary<Guid, string>();
		foreach (var task in candidates.GroupBy(GetTaskId))
		{
			var values = task.ToArray();
			var sessions = new HashSet<Guid>();
			foreach (var row in values)
			{
				sessions.Add(row.SessionId);
			}

			if (sessions.Count < MinimumPassages)
			{
				continue;
			}

			// Відбір спирається на вимірювання, а не на NASA-TLX чи похибку прогнозу.
			Screen(values, RelativeTime, "час відносно еталона", extremes);
			Screen(values, RelativeActions, "кількість дій відносно еталона", extremes);
			Screen(values, RelativeMousePath, "шлях миші відносно еталона", extremes);
			var gazeRows = new List<ExperimentDatasetRow>();
			foreach (var row in values)
			{
				if (row.GazeEligibleForAnalysis == true)
				{
					gazeRows.Add(row);
				}
			}

			Screen(gazeRows.ToArray(), GazeDwell, "тривалість перебування погляду", extremes);
		}

		return extremes;
	}

	private static double? RelativeTime(ExperimentDatasetRow row)
	{
		return row.RelativeTaskCompletionTime ?? row.TaskCompletionTime;
	}

	private static double? RelativeActions(ExperimentDatasetRow row)
	{
		return 1 + row.InteractionOverhead;
	}

	private static double? RelativeMousePath(ExperimentDatasetRow row)
	{
		return 1 + row.RelativeMousePathLength;
	}

	private static double? GazeDwell(ExperimentDatasetRow row)
	{
		return row.QuadrantGazeDwellDuration;
	}

	private static HashSet<Guid> ExcludedSessions(ExperimentDatasetRow[] candidates, Dictionary<Guid, string> extremes)
	{
		var sessions = new HashSet<Guid>();
		foreach (var row in candidates)
		{
			if (extremes.ContainsKey(row.SessionTaskExecutionId))
			{
				sessions.Add(row.SessionId);
			}
		}

		return sessions;
	}

	private static int CountEligibleSessions(IEnumerable<ExperimentDatasetRow> cohort, HashSet<Guid> excludedSessions)
	{
		var count = 0;
		foreach (var session in cohort.GroupBy(GetSessionId))
		{
			if (excludedSessions.Contains(session.Key))
			{
				continue;
			}

			var ready = true;
			foreach (var row in session)
			{
				if (!IsReady(row))
				{
					ready = false;
					break;
				}
			}

			if (ready)
			{
				count = checked(count + 1);
			}
		}

		return count;
	}

	private static void ApplyCohortResults(IEnumerable<ExperimentDatasetRow> cohort, ExperimentDatasetRow[] candidates,
		Dictionary<Guid, string> extremes, HashSet<Guid> excludedSessions, int eligibleCount)
	{
		foreach (var row in cohort)
		{
			if (excludedSessions.Contains(row.SessionId))
			{
				row.IntegralIndex = row.IntegralIndexDifference = null;
				row.IntegralIndexStatus = "extreme-outlier";
				var reasons = ExclusionReasons(row.SessionId, candidates, extremes);
				row.IntegralIndexNote = "Виключено з інтегрального розрахунку: екстремальне відхилення (" + reasons + "). Запис і вимірювання збережені для перевірки.";
			}
			else if (IsReady(row) && eligibleCount < MinimumPassages)
			{
				row.IntegralIndex = row.IntegralIndexDifference = null;
				row.IntegralIndexStatus = "insufficient-interface-passages";
				row.IntegralIndexNote = $"Потрібно {MinimumPassages} придатних проходжень цього інтерфейсу. Зараз: {eligibleCount}. Еталони й екстремальні відхилення не враховуються.";
			}
		}
	}

	private static string ExclusionReasons(Guid sessionId, ExperimentDatasetRow[] candidates,
		Dictionary<Guid, string> extremes)
	{
		var seen = new HashSet<string>();
		var reasons = new List<string>();
		foreach (var row in candidates)
		{
			if (row.SessionId != sessionId || !extremes.TryGetValue(row.SessionTaskExecutionId, out var reason))
			{
				continue;
			}

			if (seen.Add(reason))
			{
				reasons.Add(reason);
			}
		}

		return string.Join(", ", reasons);
	}

	private static void Screen(ExperimentDatasetRow[] rows, Func<ExperimentDatasetRow, double?> read, string label,
		Dictionary<Guid, string> excluded)
	{
		var values = new List<double>();
		foreach (var row in rows)
		{
			var value = read(row);
			if (value.HasValue && double.IsFinite(value.Value) && value.Value > 0)
			{
				values.Add(value.Value);
			}
		}

		var data = values.ToArray();
		Array.Sort(data);
		if (data.Length < MinimumPassages)
		{
			return;
		}

		var median = Quantile(data, .5);
		var q1 = Quantile(data, .25);
		var q3 = Quantile(data, .75);
		var deviations = new double[data.Length];
		for (var index = 0; index < data.Length; index++)
		{
			deviations[index] = Math.Abs(data[index] - median);
		}

		Array.Sort(deviations);
		var mad = (deviations[(data.Length - 1) / 2] + deviations[data.Length / 2]) / 2;
		foreach (var row in rows)
		{
			if (read(row)is not double value || !double.IsFinite(value) || value <= 0)
			{
				continue;
			}

			// Для викиду одночасно потрібні значне відношення, вихід за межі та робастне відхилення.
			var ratio = Math.Max(value / median, median / value);
			var outside = value < q1 - 3 * (q3 - q1) || value > q3 + 3 * (q3 - q1);
			if (IsExtreme(ratio, outside, mad, value, median))
			{
				var hasPrevious = excluded.TryGetValue(row.SessionTaskExecutionId, out var previous);
				excluded[row.SessionTaskExecutionId] = hasPrevious ? previous + ", " + label : label;
			}
		}
	}

	private static double Quantile(double[] data, double p)
	{
		var position = (data.Length - 1) * p;
		var lower = (int)position;
		var upper = Math.Min(lower + 1, data.Length - 1);
		return data[lower] + (data[upper] - data[lower]) * (position - lower);
	}

	private static bool IsExtreme(double ratio, bool outside, double mad, double value, double median)
	{
		return ratio > 10 && outside && (mad <= 1e-12 || .67448975 * Math.Abs(value - median) / mad > 6);
	}

	#endregion
}
