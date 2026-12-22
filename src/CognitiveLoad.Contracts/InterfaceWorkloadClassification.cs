namespace CognitiveLoad.Contracts;

public record InterfaceWorkloadSummary(Guid InterfaceId, double? Mean, int Count, string Category, string Label);
public sealed record InterfaceWorkloadClassification(int SampleCount,
	IReadOnlyList<InterfaceWorkloadSummary> Interfaces)
{
	// Межі категорій для шкали 0–100 є правилами застосунку та не пройшли емпіричної перевірки.
	// Середня категорія симетрична відносно середини шкали: 50 ± 10.
	public const double ModerateMinimum = 40;
	public const double ModerateMaximum = 60;

	#region Публічні методи

	/// <summary>
	/// Визначає категорію навантаження за значенням показника.
	/// </summary>
	public static string Category(double? score)
	{
		return score is not double value || !double.IsFinite(value)
			|| value is < 0 or > 100 ? "missing" : value < ModerateMinimum ? "lower" : value > ModerateMaximum ? "higher" : "typical";
	}

	/// <summary>
	/// Обчислює результат оцінювання навантаження.
	/// </summary>
	public static InterfaceWorkloadClassification Calculate(IEnumerable<ExperimentDatasetRow> rows,
		IReadOnlyCollection<Guid> interfaceIds)
	{
		var eligibleSource = rows;
		System.ArgumentNullException.ThrowIfNull(eligibleSource, "source");
		var eligibleItems = new List<ExperimentDatasetRow>();
		foreach (var item in eligibleSource)
		{
			if (!(interfaceIds.Contains(item.ExperimentInterfaceId) && !item.IsVerification
				&& item.IntegralIndex is double score && double.IsFinite(score) && score is >= 0 and <= 100))
			{
				continue;
			}

			eligibleItems.Add(item);
		}

		var eligible = eligibleItems.ToArray();
		var summaries = interfaceIds.Select(id =>
		{
			var values = eligible.Where(r => r.ExperimentInterfaceId == id).Select(r => r.IntegralIndex!.Value)
				.ToArray();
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

	#endregion
}
