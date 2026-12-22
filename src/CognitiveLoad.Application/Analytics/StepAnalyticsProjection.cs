using System.Text.Json;
using CognitiveLoad.Application.Models;

namespace CognitiveLoad.Application.Analytics;

public static class StepAnalyticsProjection
{

	#region Публічні методи

	/// <summary>
	/// Повертає дані поточного компонента.
	/// </summary>
	public static IReadOnlyList<ExperimentStepMetric> Read(string? inputsJson)
	{
		if (string.IsNullOrWhiteSpace(inputsJson))
		{
			return[];
		}

		try
		{
			using var document = JsonDocument.Parse(inputsJson);
			if (document.RootElement.ValueKind != JsonValueKind.Object
				|| !document.RootElement.TryGetProperty("StepReferences",
				out var steps) || steps.ValueKind != JsonValueKind.Array)
			{
				return[];
			}

			var savedSteps = steps.Deserialize<ExperimentStepMetric[]>() ?? [];
			var result = new List<ExperimentStepMetric>();
			foreach (var step in savedSteps)
			{
				if (!IsValidStep(step))
				{
					continue;
				}

				// У збережених результатах можуть бути відсутні або непридатні вимірювання.
				var normalizedStep = step with
				{
					DurationMs = Valid(step.DurationMs),
					ReferenceActiveTimeMs = Valid(step.ReferenceActiveTimeMs),
					ActualActions = step.ActualActions is >= 0 ? step.ActualActions : null
				};
				result.Add(normalizedStep);
			}

			return result.OrderBy(GetStepOrder).ToArray();
		}
		catch (JsonException)
		{
			return[];
		}
	}

	#endregion


	#region Приватні методи

	private static bool IsValidStep(ExperimentStepMetric? step)
	{
		return step is not null && step.StepId != Guid.Empty && step.Order > 0;
	}

	private static int GetStepOrder(ExperimentStepMetric step)
	{
		return step.Order;
	}

	private static double? Valid(double? value)
	{
		return value is >= 0 && double.IsFinite(value.Value) ? value : null;
	}

	#endregion
}
