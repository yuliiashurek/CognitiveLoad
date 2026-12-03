using System.Text.Json.Nodes;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Domain.Metrics;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Metrics;

public static class GazeQualityRefresh
{
	public static bool IsCurrent(string inputsJson)
	{
		var inputs = JsonNode.Parse(inputsJson)!.AsObject();
		return inputs["GazeQualityPolicy"]?.GetValue<string>() == CaptureQuality.PolicyVersion
			&& inputs["GazeEstimationPolicy"]?.GetValue<string>() == MetricCalculator.GazeEstimationPolicyVersion;
	}

	// Only gaze-derived values are refreshed. References, other metrics and frozen predictions stay intact.
	public static async Task RecalculateAsync(CognitiveLoadDbContext db, TaskMetricResult metric,
		IReadOnlyList<GazeMetricSample> samples, DateTimeOffset start, DateTimeOffset end, MetricProtocol protocol,
		bool expected, DateTimeOffset calculatedAt, CancellationToken ct)
	{
		var inputs = JsonNode.Parse(metric.InputsJson)!.AsObject();
		protocol = protocol with
		{
			GazeBoundaryHysteresis = inputs["GazeBoundaryHysteresis"]?.GetValue<double>() ?? protocol.GazeBoundaryHysteresis,
			GazeMinimumStableDurationMs = inputs["GazeMinimumStableDurationMs"]?.GetValue<int>() ?? protocol.GazeMinimumStableDurationMs
		};
		var focus = await db.TaskFocusIntervals.AsNoTracking().Where(x => x.TaskMetricResultId == metric.Id)
			.Select(x => new CalculatedInterval(x.StartedAt, x.FinishedAt, x.DurationMs, null, false, null)).ToArrayAsync(ct);
		var clipped = samples.Where(x => x.Timestamp >= start && x.Timestamp <= end).ToArray();
		var ordered = MetricCalculator.OrderGazeSamples(clipped);
		var quality = CaptureQuality.Gaze(ordered, start, end, focus, protocol);
		var dwell = MetricCalculator.GazeDwells(ordered, protocol, focus);
		var sampling = MetricCalculator.GazeSampling(ordered);
		var flags = (MetricQualityFlag)metric.QualityFlags & ~(MetricQualityFlag.InsufficientGazeData
			| MetricQualityFlag.InvalidGazeData | MetricQualityFlag.DiscontinuousGazeData | MetricQualityFlag.LowFrequencyGazeEstimate);
		if (expected && dwell.Count == 0) flags |= MetricQualityFlag.InsufficientGazeData;
		if (expected && ordered.Any(x => !x.IsValid)) flags |= MetricQualityFlag.InvalidGazeData;
		if (expected && ordered.Zip(ordered.Skip(1)).Any(x => (x.Second.Timestamp - x.First.Timestamp).TotalMilliseconds > 250))
			flags |= MetricQualityFlag.DiscontinuousGazeData;
		if (expected && sampling.MaximumGapMs > 250) flags |= MetricQualityFlag.LowFrequencyGazeEstimate;
		inputs["GazeEstimationPolicy"] = MetricCalculator.GazeEstimationPolicyVersion;
		inputs["GazeBoundaryHysteresis"] = protocol.GazeBoundaryHysteresis;
		inputs["GazeMinimumStableDurationMs"] = protocol.GazeMinimumStableDurationMs;
		inputs["GazeMedianIntervalMs"] = sampling.MedianIntervalMs;
		inputs["GazeMaximumGapMs"] = sampling.MaximumGapMs;
		var assessment = Evaluate(inputs.ToJsonString(), (long)flags, quality, expected);
		db.Entry(metric).CurrentValues.SetValues(new
		{
			assessment.InputsJson, assessment.QualityFlags, CalculatedAt = calculatedAt,
			QuadrantGazeDwellMeanMs = dwell.Count > 0 ? dwell.Average(x => x.DurationMs) : (double?)null,
			ValidGazeSampleCount = clipped.Count(x => x.IsValid && x.IsInsideMeasuredArea),
			InvalidGazeSampleCount = clipped.Count(x => !x.IsValid),
			OutsideMeasuredAreaGazeSampleCount = clipped.Count(x => x.IsValid && !x.IsInsideMeasuredArea)
		});
		db.RemoveRange(await db.GazeDwellIntervals.Where(x => x.TaskMetricResultId == metric.Id).ToArrayAsync(ct));
		db.AddRange(dwell.Select(x => new GazeDwellInterval
		{
			TaskMetricResultId = metric.Id, Quadrant = x.Quadrant!, StartedAt = x.StartedAt,
			FinishedAt = x.FinishedAt, DurationMs = x.DurationMs
		}));
	}

	// Metadata-only update for freshly calculated gaze measurements.
	public static (string InputsJson, long QualityFlags) Evaluate(string inputsJson, long qualityFlags, CaptureQuality quality, bool expected)
	{
		var inputs = JsonNode.Parse(inputsJson)!.AsObject();
		inputs["GazeQualityPolicy"] = CaptureQuality.PolicyVersion;
		inputs["GazeMinimumCoverage"] = CaptureQuality.MinimumGazeCoverage;
		inputs["GazeStandardCoverage"] = CaptureQuality.StandardGazeCoverage;
		inputs["GazeEligibleForAnalysis"] = expected && quality.Eligible;
		inputs["GazeCoverageLevel"] = !expected ? "not-requested" : !quality.Eligible ? "insufficient"
			: quality.LimitedCoverage ? "limited" : "standard";
		inputs["GazeObservedCoverage"] = quality.Coverage;
		inputs["GazeP90IntervalMs"] = quality.P90IntervalMs;
		inputs["GazeUsableSampleCount"] = quality.UsableSamples;
		inputs["GazeMaximumObservedGapMs"] = quality.MaximumObservedGapMs;
		inputs["GazeInclusionBasis"] = "unique-samples-and-bounded-observed-segments";
		inputs["GazeMinimumUsableSamples"] = CaptureQuality.MinimumGazeUsableSamples;
		inputs["GazeMinimumObservedTimeMs"] = CaptureQuality.MinimumGazeObservedTimeMs;
		inputs["GazeObservedDurationMs"] = quality.ObservedDurationMs;
		inputs["GazeDwellDurationMs"] = quality.DwellDurationMs;
		inputs["GazeDwellCount"] = quality.DwellCount;
		inputs["GazeMaximumSupportedGapMs"] = quality.MaximumSupportedGapMs;
		var flags = (MetricQualityFlag)qualityFlags & ~(MetricQualityFlag.LowGazeCoverage | MetricQualityFlag.PartialGazeCoverage);
		if (expected && !quality.Eligible) flags |= MetricQualityFlag.LowGazeCoverage;
		if (expected && quality.LimitedCoverage) flags |= MetricQualityFlag.PartialGazeCoverage;
		return (inputs.ToJsonString(), (long)flags);
	}
}
