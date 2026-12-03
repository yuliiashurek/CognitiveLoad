using System.Text.Json;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Telemetry;

namespace CognitiveLoad.Infrastructure.Metrics;

public sealed record StepReferenceMetric(Guid StepId, int Order, string Instruction, Guid? ReferencePathId,
	int? PathIndex, double? Similarity, int? ReferenceActions, double? ReferenceMousePath,
	int? ActualActions, double? ActualMousePath, double? InteractionOverhead, double? RelativeMousePath,
	double? DurationMs, string Status, double? ReferenceActiveTimeMs = null);

public static class StepReferenceComparison
{
	public static IReadOnlyList<StepReferenceMetric> Calculate(IReadOnlyList<ExperimentTaskStep> steps,
		IReadOnlyList<ReferenceStepPath> paths, IReadOnlyList<BrowserTelemetryEvent> actualEvents,
		IReadOnlyList<BrowserTelemetryEvent> referenceEvents, DateTimeOffset startedAt,
		DateTimeOffset finishedAt, IMetricCalculator calculator, MetricProtocol protocol)
	{
		var result = new List<StepReferenceMetric>();
		var completions = actualEvents.Where(x => Kind(x) == "participant-step-completed")
			.OrderBy(x => x.ClientWallClockAt).ThenBy(x => x.SequenceNumber).ToArray();
		foreach (var step in steps.OrderBy(x => x.Order))
		{
			var completion = completions.LastOrDefault(x => StepId(x) == step.Id);
			if (completion is null)
			{
				result.Add(new(step.Id, step.Order, step.Instruction, null, null, null, null, null,
					null, null, null, null, null, "incomplete"));
				continue;
			}
			using var payload = JsonDocument.Parse(completion.Payload);
			var actualJson = payload.RootElement.TryGetProperty("semanticActions", out var actions)
				? actions.GetRawText() : "[]";
			var closest = ReferencePathMatcher.Closest(paths.Where(x => x.ExperimentTaskStepId == step.Id), actualJson);
			var prior = completions.LastOrDefault(x => x.ClientWallClockAt < completion.ClientWallClockAt);
			var start = prior?.ClientWallClockAt ?? startedAt;
			if (Number(payload.RootElement, "durationMs") is { } duration && duration >= 0)
			{
				start = new[] { start, completion.ClientWallClockAt.AddMilliseconds(-duration) }.Max();
			}
			var end = completion.ClientWallClockAt < finishedAt ? completion.ClientWallClockAt : finishedAt;
			start = start < startedAt ? startedAt : start;
			start = start > end ? end : start;
			var actual = Measure(actualEvents, start, end, step.Id, null, calculator, protocol);
			double? referenceMouse = closest is { } selected
				? ReferenceMouse(selected.Path, referenceEvents, calculator, protocol) : null;
			int? referenceActions = closest?.Path.MeaningfulActionCount;
			var overhead = referenceActions > 0
				? (actual.MeaningfulActionCount - referenceActions.Value) / (double)referenceActions.Value : (double?)null;
			var relativeMouse = referenceMouse > 0 && actual.ActualMousePathLengthNormalized is { } mouse
				? (mouse - referenceMouse.Value) / referenceMouse.Value : (double?)null;
			result.Add(new(step.Id, step.Order, step.Instruction, closest?.Path.Id, closest?.Path.PathIndex,
				closest?.Similarity, referenceActions, referenceMouse, actual.MeaningfulActionCount,
				actual.ActualMousePathLengthNormalized, overhead, relativeMouse, actual.TaskCompletionTimeMs,
				closest is null ? "missing-reference" : referenceMouse is null ? "missing-reference-mouse" : "matched", closest?.Path.ActiveDurationMs));
		}
		return result;
	}

	private static double? ReferenceMouse(ReferenceStepPath path, IReadOnlyList<BrowserTelemetryEvent> events,
		IMetricCalculator calculator, MetricProtocol protocol)
	{
		// Old references retain full raw telemetry even though their aggregate trajectory
		// stored only the shortest route. Locate the exact recorded checkpoint, not a newer rehearsal.
		var checkpoints = events.Where(x => Kind(x) == "reference-step-checkpoint"
			&& x.ClientWallClockAt == path.FinishedAt && StepId(x) == path.ExperimentTaskStepId
			&& PathIndex(x) == path.PathIndex).ToArray();
		if (checkpoints.Length != 1)
		{
			return null;
		}
		var checkpoint = checkpoints[0];
		var source = events.Where(x => x.SessionTaskExecutionId == checkpoint.SessionTaskExecutionId)
			.OrderBy(x => x.ClientWallClockAt).ThenBy(x => x.SequenceNumber).ToArray();
		using var document = JsonDocument.Parse(checkpoint.Payload);
		var end = document.RootElement.TryGetProperty("resultObservedAt", out var at)
			&& DateTimeOffset.TryParse(at.GetString(), out var observed) ? observed : checkpoint.ClientWallClockAt;
		var start = source.LastOrDefault(x => Kind(x) == "reference-step-checkpoint"
			&& x.ClientWallClockAt < checkpoint.ClientWallClockAt)?.ClientWallClockAt
			?? source.First().ClientWallClockAt;
		return Measure(source, start, end, path.ExperimentTaskStepId, path.PathIndex, calculator, protocol)
			.ActualMousePathLengthNormalized;
	}

	private static MetricCalculation Measure(IReadOnlyList<BrowserTelemetryEvent> events,
		DateTimeOffset start, DateTimeOffset end, Guid stepId, int? pathIndex,
		IMetricCalculator calculator, MetricProtocol protocol)
	{
		var hasScopedPoints = events.Any(x => x.EventType == "pointer" && StepId(x) == stepId
			&& (pathIndex is null || PathIndex(x) == pathIndex));
		var scoped = events.Where(x => x.ClientWallClockAt >= start && x.ClientWallClockAt <= end)
			.Where(x => StepId(x) is not { } id || id == stepId)
			.Where(x => pathIndex is null || PathIndex(x) is not { } index || index == pathIndex)
			.Where(x => x.EventType != "pointer" || !hasScopedPoints || StepId(x) == stepId).ToArray();
		var timeline = scoped.Select(x => new MetricTimelineEvent(x.ClientWallClockAt, x.EventType,
			SequenceNumber: x.SequenceNumber)).ToList();
		timeline.AddRange(ExternalActions(scoped));
		var points = scoped.Where(x => x.EventType == "pointer").Select(x =>
		{
			using var doc = JsonDocument.Parse(x.Payload);
			var p = doc.RootElement;
			return new MouseMetricSample(x.ClientWallClockAt, Number(p, "clientX") ?? double.NaN,
				Number(p, "clientY") ?? double.NaN, x.SequenceNumber, Number(p, "normalizedX"),
				Number(p, "normalizedY"), Number(p, "viewportWidth"), Number(p, "viewportHeight"),
				Number(p, "devicePixelRatio"), x.DocumentInstanceId.ToString());
		}).ToArray();
		return calculator.Calculate(new(start, end, true, false, protocol, timeline, points, [],
			CompareWithReference: false, ExpectGaze: false));
	}

	private static IEnumerable<MetricTimelineEvent> ExternalActions(BrowserTelemetryEvent[] events) =>
		Telemetry.ExternalReferenceActions.LegacyClicks(events).Select(x =>
			new MetricTimelineEvent(x.ClientWallClockAt, "meaningful-interaction", SequenceNumber: x.SequenceNumber));

	public static string? Kind(BrowserTelemetryEvent item) => Text(item, "kind");
	public static Guid? StepId(BrowserTelemetryEvent item) => Guid.TryParse(Text(item, "stepId"), out var id) ? id : null;
	private static int? PathIndex(BrowserTelemetryEvent item)
	{
		using var document = JsonDocument.Parse(item.Payload);
		return document.RootElement.TryGetProperty("pathIndex", out var index) && index.TryGetInt32(out var value) ? value : null;
	}
	private static string? Text(BrowserTelemetryEvent item, string name)
	{
		using var document = JsonDocument.Parse(item.Payload);
		return document.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
			? value.GetString() : null;
	}
	private static double? Number(JsonElement root, string name) => root.TryGetProperty(name, out var value)
		&& value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number)
		? number : null;
}
