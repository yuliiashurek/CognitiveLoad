namespace CognitiveLoad.Contracts;

public sealed record InterfaceWorkloadSummary(Guid InterfaceId, double? Mean, int Count, string Category, string Label);

public sealed record InterfaceWorkloadClassification(int SampleCount,
	IReadOnlyList<InterfaceWorkloadSummary> Interfaces)
{
	// Fixed product interpretation of the 0–100 index, not empirically validated cutoffs.
	// The central band is symmetric around the scale midpoint (50 ± 10).
	public const double ModerateMinimum = 40;
	public const double ModerateMaximum = 60;

	public static string Category(double? score) => score is not double value
		|| !double.IsFinite(value) || value is < 0 or > 100 ? "missing"
		: value < ModerateMinimum ? "lower" : value > ModerateMaximum ? "higher" : "typical";

	public static InterfaceWorkloadClassification Calculate(IEnumerable<ExperimentDatasetRow> rows,
		IReadOnlyCollection<Guid> interfaceIds)
	{
		var eligible = rows.Where(r => interfaceIds.Contains(r.ExperimentInterfaceId)
			&& !r.IsVerification
			&& r.IntegralIndex is double score && double.IsFinite(score) && score is >= 0 and <= 100).ToArray();
		var summaries = interfaceIds.Select(id =>
		{
			var values = eligible.Where(r => r.ExperimentInterfaceId == id).Select(r => r.IntegralIndex!.Value).ToArray();
			double? mean = values.Length == 0 ? null : values.Average();
			var category = Category(mean);
			var label = category switch
			{
				"lower" => "Низьке навантаження",
				"higher" => "Високе навантаження",
				"typical" => "Помірне навантаження",
				_ => "Немає оцінок"
			};
			return new InterfaceWorkloadSummary(id, mean, values.Length, category, label);
		}).ToArray();
		return new(eligible.Length, summaries);
	}
}
