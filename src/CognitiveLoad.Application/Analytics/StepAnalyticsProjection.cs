using System.Text.Json;
using CognitiveLoad.Application.Models;

namespace CognitiveLoad.Application.Analytics;

public static class StepAnalyticsProjection
{
	public static IReadOnlyList<ExperimentStepMetric> Read(string? inputsJson)
	{
		if (string.IsNullOrWhiteSpace(inputsJson)) return [];
		try
		{
			using var document = JsonDocument.Parse(inputsJson);
			if (document.RootElement.ValueKind != JsonValueKind.Object
				|| !document.RootElement.TryGetProperty("StepReferences", out var steps)
				|| steps.ValueKind != JsonValueKind.Array) return [];
			return (steps.Deserialize<ExperimentStepMetric[]>() ?? [])
				.Where(x => x is not null && x.StepId != Guid.Empty && x.Order > 0)
				.Select(x => x with
				{
					DurationMs = Valid(x.DurationMs),
					ReferenceActiveTimeMs = Valid(x.ReferenceActiveTimeMs),
					ActualActions = x.ActualActions is >= 0 ? x.ActualActions : null
				}).OrderBy(x => x.Order).ToArray();
		}
		catch (JsonException) { return []; }
	}

	private static double? Valid(double? value) => value is >= 0 && double.IsFinite(value.Value) ? value : null;
}
