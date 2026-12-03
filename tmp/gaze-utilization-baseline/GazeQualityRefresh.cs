using System.Text.Json.Nodes;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Domain.Metrics;

namespace CognitiveLoad.Infrastructure.Metrics;

public static class GazeQualityRefresh
{
	// Reassess inclusion only: raw samples, computed dwell, references and frozen predictions stay intact.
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
		var flags = (MetricQualityFlag)qualityFlags & ~(MetricQualityFlag.LowGazeCoverage | MetricQualityFlag.PartialGazeCoverage);
		if (expected && !quality.Eligible) flags |= MetricQualityFlag.LowGazeCoverage;
		if (expected && quality.LimitedCoverage) flags |= MetricQualityFlag.PartialGazeCoverage;
		return (inputs.ToJsonString(), (long)flags);
	}
}
