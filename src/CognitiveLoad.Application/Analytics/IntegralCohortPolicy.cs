using CognitiveLoad.Application.Models;

namespace CognitiveLoad.Application.Analytics;

public static class IntegralCohortPolicy
{
	public const int MinimumPassages = 5;
	public const string Version = "interface-cohort-5-extreme-v1";

	// Screening uses measurements, never TLX or prediction residuals. Source records remain intact.
	public static void Apply(IReadOnlyList<ExperimentDatasetRow> rows)
	{
		foreach (var row in rows) row.IntegralIndexVersion += "+" + Version;
		foreach (var reference in rows.Where(r => r.IsVerification))
		{
			reference.IntegralIndex = reference.IntegralIndexDifference = null;
			reference.IntegralIndexStatus = "reference-execution";
			reference.IntegralIndexNote = "Еталон є базою порівняння. Інтегральний показник обчислюється для проходжень учасників.";
		}
		foreach (var cohort in rows.Where(r => !r.IsVerification).GroupBy(r => r.ExperimentInterfaceId))
		{
			bool Ready(ExperimentDatasetRow r) => (r.IntegralIndex.HasValue || r.IntegralIndexStatus == "awaiting-model") && r.FinishedAt.HasValue && !r.TechnicalFailure;
			var candidates = cohort.Where(Ready).ToArray();
			var extremes = new Dictionary<Guid, string>();
			foreach (var task in candidates.GroupBy(r => r.ExperimentTaskId))
			{
				var values = task.ToArray();
				if (values.Select(r => r.SessionId).Distinct().Count() < MinimumPassages) continue;
				Screen(values, r => r.RelativeTaskCompletionTime ?? r.TaskCompletionTime, "час відносно еталона", extremes);
				Screen(values, r => 1 + r.InteractionOverhead, "кількість дій відносно еталона", extremes);
				Screen(values, r => 1 + r.RelativeMousePathLength, "шлях миші відносно еталона", extremes);
				Screen(values.Where(r => r.GazeEligibleForAnalysis == true).ToArray(), r => r.QuadrantGazeDwellDuration, "тривалість перебування погляду", extremes);
			}
			var excludedSessions = candidates.Where(r => extremes.ContainsKey(r.SessionTaskExecutionId)).Select(r => r.SessionId).ToHashSet();
			var eligible = cohort.GroupBy(r => r.SessionId).Count(g => !excludedSessions.Contains(g.Key)
				&& g.All(Ready));
			foreach (var row in cohort)
			{
				if (excludedSessions.Contains(row.SessionId))
				{
					row.IntegralIndex = row.IntegralIndexDifference = null;
					row.IntegralIndexStatus = "extreme-outlier";
					row.IntegralIndexNote = "Виключено з інтегрального розрахунку: екстремальне відхилення ("
						+ string.Join(", ", candidates.Where(r => r.SessionId == row.SessionId && extremes.ContainsKey(r.SessionTaskExecutionId)).Select(r => extremes[r.SessionTaskExecutionId]).Distinct())
						+ "). Запис і вимірювання збережені для перевірки.";
				}
				else if (Ready(row) && eligible < MinimumPassages)
				{
					row.IntegralIndex = row.IntegralIndexDifference = null;
					row.IntegralIndexStatus = "insufficient-interface-passages";
					row.IntegralIndexNote = $"Потрібно {MinimumPassages} придатних проходжень цього інтерфейсу. Зараз: {eligible}. Еталони й екстремальні відхилення не враховуються.";
				}
			}
		}
	}

	private static void Screen(ExperimentDatasetRow[] rows, Func<ExperimentDatasetRow, double?> read,
		string label, Dictionary<Guid, string> excluded)
	{
		var data = rows.Select(read).Where(x => x.HasValue && double.IsFinite(x.Value) && x.Value > 0).Select(x => x!.Value).Order().ToArray();
		if (data.Length < MinimumPassages) return;
		double Quantile(double p) { var position = (data.Length - 1) * p; var lower = (int)position; return data[lower] + (data[Math.Min(lower + 1, data.Length - 1)] - data[lower]) * (position - lower); }
		var median = Quantile(.5); var q1 = Quantile(.25); var q3 = Quantile(.75);
		var deviations = data.Select(x => Math.Abs(x - median)).Order().ToArray();
		var mad = (deviations[(data.Length - 1) / 2] + deviations[data.Length / 2]) / 2;
		foreach (var row in rows)
		{
			if (read(row) is not double value || !double.IsFinite(value) || value <= 0) continue;
			// Deliberately stricter than the usual potential-outlier rule: >10-fold, outer fence, and robust |z|>6.
			var ratio = Math.Max(value / median, median / value);
			var outside = value < q1 - 3 * (q3 - q1) || value > q3 + 3 * (q3 - q1);
			if (ratio > 10 && outside && (mad <= 1e-12 || .67448975 * Math.Abs(value - median) / mad > 6))
				excluded[row.SessionTaskExecutionId] = excluded.TryGetValue(row.SessionTaskExecutionId, out var previous) ? previous + ", " + label : label;
		}
	}
}
