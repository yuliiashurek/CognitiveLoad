using System.Text.Json;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Telemetry;

namespace CognitiveLoad.Infrastructure.Metrics;

public record StepReferenceMetric(Guid StepId, int Order, string Instruction, Guid? ReferencePathId,
	int? PathIndex, double? Similarity, int? ReferenceActions, double? ReferenceMousePath, int? ActualActions,
	double? ActualMousePath, double? InteractionOverhead, double? RelativeMousePath, double? DurationMs, string Status,
	double? ReferenceActiveTimeMs = null);
public static class StepReferenceComparison
{

	#region Публічні методи

	/// <summary>
	/// Обчислює результат еталонного проходження.
	/// </summary>
	public static IReadOnlyList<StepReferenceMetric> Calculate(IReadOnlyList<ExperimentTaskStep> steps,
		IReadOnlyList<ReferenceStepPath> paths, IReadOnlyList<BrowserTelemetryEvent> actualEvents,
		IReadOnlyList<BrowserTelemetryEvent> referenceEvents, DateTimeOffset startedAt, DateTimeOffset finishedAt,
		IMetricCalculator calculator, MetricProtocol protocol)
	{
		var result = new List<StepReferenceMetric>();
		var completions = actualEvents.Where(WhereCalculate).OrderBy(GetClientWallClockAt).ThenBy(GetSequenceNumber)
			.ToArray();
		foreach (var step in steps.OrderBy(GetOrder))
		{
			var completion = completions.LastOrDefault(x => StepId(x) == step.Id);
			if (completion is null)
			{
				result.Add(new(step.Id, step.Order, step.Instruction, null, null, null, null, null, null, null, null,
					null, null, "incomplete"));
				continue;
			}

			using var payload = JsonDocument.Parse(completion.Payload);
			var actualJson = payload.RootElement.TryGetProperty("semanticActions",
				out var actions) ? actions.GetRawText() : "[]";
			var closest = ReferencePathMatcher.Closest(paths.Where(x => x.ExperimentTaskStepId == step.Id), actualJson);
			var prior = completions.LastOrDefault(x => x.ClientWallClockAt < completion.ClientWallClockAt);
			var start = prior?.ClientWallClockAt ?? startedAt;
			if (Number(payload.RootElement, "durationMs")is { } duration && duration >= 0)
			{
				start = new[]
				{
					start,
					completion.ClientWallClockAt.AddMilliseconds(-duration)
				}.Max();
			}

			var end = completion.ClientWallClockAt < finishedAt ? completion.ClientWallClockAt : finishedAt;
			start = start < startedAt ? startedAt : start;
			start = start > end ? end : start;
			var actual = Measure(actualEvents, start, end, step.Id, null, calculator, protocol);
			double? referenceMouse = closest is { } selected ? ReferenceMouse(selected.Path, referenceEvents,
				calculator, protocol) : null;
			int? referenceActions = closest?.Path.MeaningfulActionCount;
			var overhead = referenceActions > 0 ? (actual.MeaningfulActionCount - referenceActions.Value) / (double)referenceActions.Value : (double? )null;
			var relativeMouse = referenceMouse > 0
				&& actual.ActualMousePathLengthNormalized is { } mouse ? (mouse - referenceMouse.Value) / referenceMouse.Value : (double? )null;
			result.Add(new(step.Id, step.Order, step.Instruction, closest?.Path.Id, closest?.Path.PathIndex,
				closest?.Similarity, referenceActions, referenceMouse, actual.MeaningfulActionCount,
				actual.ActualMousePathLengthNormalized, overhead, relativeMouse, actual.TaskCompletionTimeMs,
				closest is null ? "missing-reference" : referenceMouse is null ? "missing-reference-mouse" : "matched",
				closest?.Path.ActiveDurationMs));
		}

		return result;
	}

	/// <summary>
	/// Обробляє операцію «Kind» для еталонного проходження.
	/// </summary>
	public static string? Kind(BrowserTelemetryEvent item)
	{
		return Text(item, "kind");
	}

	/// <summary>
	/// Визначає ідентифікатор кроку за даними події.
	/// </summary>
	public static Guid? StepId(BrowserTelemetryEvent item)
	{
		return Guid.TryParse(Text(item, "stepId"), out var id) ? id : null;
	}

	#endregion


	#region Приватні методи

	private static double? ReferenceMouse(ReferenceStepPath path, IReadOnlyList<BrowserTelemetryEvent> events,
		IMetricCalculator calculator, MetricProtocol protocol)
	{
		// Старі еталони зберігають повну початкову телеметрію, хоча їхня сумарна траєкторія
		// містила лише найкоротший шлях. Шукаємо точний записаний чекпоінт, а не пізніший пробний запис.
		var checkpointsSource = events;
		System.ArgumentNullException.ThrowIfNull(checkpointsSource, "source");
		var checkpointsItems = new List<BrowserTelemetryEvent>();
		foreach (var item2 in checkpointsSource)
		{
			if (!(Kind(item2) == "reference-step-checkpoint" && item2.ClientWallClockAt == path.FinishedAt
				&& StepId(item2) == path.ExperimentTaskStepId && PathIndex(item2) == path.PathIndex))
			{
				continue;
			}

			checkpointsItems.Add(item2);
		}

		var checkpoints = checkpointsItems.ToArray();
		if (checkpoints.Length != 1)
		{
			return null;
		}

		var checkpoint = checkpoints[0];
		var source = events.Where(x => x.SessionTaskExecutionId == checkpoint.SessionTaskExecutionId)
			.OrderBy(GetClientWallClockAt).ThenBy(GetSequenceNumber).ToArray();
		using var document = JsonDocument.Parse(checkpoint.Payload);
		var end = document.RootElement.TryGetProperty("resultObservedAt", out var at)
			&& DateTimeOffset.TryParse(at.GetString(),
			out var observed) ? observed : checkpoint.ClientWallClockAt;
		var start = source.LastOrDefault(x => Kind(x) == "reference-step-checkpoint"
			&& x.ClientWallClockAt < checkpoint.ClientWallClockAt)?.ClientWallClockAt ?? source.First()
			.ClientWallClockAt;
		return Measure(source, start, end, path.ExperimentTaskStepId, path.PathIndex, calculator, protocol)
			.ActualMousePathLengthNormalized;
	}

	private static MetricCalculation Measure(IReadOnlyList<BrowserTelemetryEvent> events, DateTimeOffset start,
		DateTimeOffset end, Guid stepId, int? pathIndex, IMetricCalculator calculator, MetricProtocol protocol)
	{
		var hasScopedPoints = events.Any(x => x.EventType == "pointer" && StepId(x) == stepId && (pathIndex is null
			|| PathIndex(x) == pathIndex));
		var scopedSource = events;
		System.ArgumentNullException.ThrowIfNull(scopedSource, "source");
		var scopedItems = new List<BrowserTelemetryEvent>();
		foreach (var item3 in scopedSource)
		{
			if (!(item3.ClientWallClockAt >= start && item3.ClientWallClockAt <= end))
			{
				continue;
			}

			if (!(StepId(item3)is not { } id || id == stepId))
			{
				continue;
			}

			if (!(pathIndex is null || PathIndex(item3)is not { } index || index == pathIndex))
			{
				continue;
			}

			if (!(item3.EventType != "pointer" || !hasScopedPoints || StepId(item3) == stepId))
			{
				continue;
			}

			scopedItems.Add(item3);
		}

		var scoped = scopedItems.ToArray();
		var timelineSource = scoped;
		System.ArgumentNullException.ThrowIfNull(timelineSource, "source");
		var timelineItems = new List<MetricTimelineEvent>();
		foreach (var item4 in timelineSource)
		{
			var selectedItem = new MetricTimelineEvent(item4.ClientWallClockAt, item4.EventType,
				SequenceNumber: item4.SequenceNumber);
			timelineItems.Add(selectedItem);
		}

		var timeline = timelineItems;
		timeline.AddRange(ExternalActions(scoped));
		var points = scoped.Where(WhereMeasure).Select(SelectMeasure).ToArray();
		return calculator.Calculate(new(start, end, true, false, protocol, timeline, points, [],
			CompareWithReference: false, ExpectGaze: false));
	}

	private static IEnumerable<MetricTimelineEvent> ExternalActions(BrowserTelemetryEvent[] events)
	{
		return Telemetry.ExternalReferenceActions.LegacyClicks(events)
			.Select(x => new MetricTimelineEvent(x.ClientWallClockAt,
			"meaningful-interaction", SequenceNumber: x.SequenceNumber));
	}

	private static int? PathIndex(BrowserTelemetryEvent item)
	{
		using var document = JsonDocument.Parse(item.Payload);
		return document.RootElement.TryGetProperty("pathIndex", out var index)
			&& index.TryGetInt32(out var value) ? value : null;
	}

	private static string? Text(BrowserTelemetryEvent item, string name)
	{
		using var document = JsonDocument.Parse(item.Payload);
		return document.RootElement.TryGetProperty(name, out var value)
			&& value.ValueKind == JsonValueKind.String ? value.GetString() : null;
	}

	private static double? Number(JsonElement root, string name)
	{
		return root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
			&& value.TryGetDouble(out var number) && double.IsFinite(number) ? number : null;
	}

	private static bool WhereCalculate(BrowserTelemetryEvent x)
	{
		return Kind(x) == "participant-step-completed";
	}

	private static DateTimeOffset GetClientWallClockAt(BrowserTelemetryEvent x)
	{
		return x.ClientWallClockAt;
	}

	private static long GetSequenceNumber(BrowserTelemetryEvent x)
	{
		return x.SequenceNumber;
	}

	private static int GetOrder(ExperimentTaskStep x)
	{
		return x.Order;
	}

	private static bool WhereMeasure(BrowserTelemetryEvent x)
	{
		return x.EventType == "pointer";
	}

	private static MouseMetricSample SelectMeasure(BrowserTelemetryEvent x)
	{
		using var doc = JsonDocument.Parse(x.Payload);
		var p = doc.RootElement;
		var result1 = x.ClientWallClockAt;
		var result2 = Number(p, "clientX") ?? double.NaN;
		var result3 = Number(p, "clientY") ?? double.NaN;
		var result4 = x.SequenceNumber;
		var result5 = Number(p, "normalizedX");
		var result6 = Number(p, "normalizedY");
		var result7 = Number(p, "viewportWidth");
		var result8 = Number(p, "viewportHeight");
		var result9 = Number(p, "devicePixelRatio");
		var convertedString = x.DocumentInstanceId.ToString();
		return new MouseMetricSample(result1, result2, result3, result4, result5, result6, result7, result8, result9,
			convertedString);
	}

	#endregion
}
