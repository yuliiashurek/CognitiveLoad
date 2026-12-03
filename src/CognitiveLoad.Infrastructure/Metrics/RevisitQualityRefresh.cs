using System.Text.Json.Nodes;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Domain.Metrics;

namespace CognitiveLoad.Infrastructure.Metrics;

public static class RevisitQualityRefresh
{
	public static bool IsCurrent(string json) => JsonNode.Parse(json)?["RevisitPolicy"]?.GetValue<string>() == RevisitObservation.PolicyVersion;

	public static (string InputsJson, long QualityFlags, RevisitObservation Observation) Evaluate(string inputsJson,
		long qualityFlags, IEnumerable<string> states, bool external, double coverage, bool? navigationAnchorsAvailable)
	{
		var observation = RevisitObservation.Evaluate(states, external, coverage, navigationAnchorsAvailable);
		var inputs = JsonNode.Parse(inputsJson)!.AsObject();
		inputs["RevisitPolicy"] = RevisitObservation.PolicyVersion;
		inputs["StateSequence"] = new JsonArray(observation.States.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());
		inputs["RevisitEligibleForAnalysis"] = observation.Eligible;
		inputs["RevisitCoverageLevel"] = observation.CoverageLevel;
		inputs["RevisitObservationScope"] = observation.Scope;
		inputs["RevisitObservedStateCount"] = observation.States.Count;
		inputs["RevisitUniqueStateCount"] = observation.States.Distinct(StringComparer.Ordinal).Count();
		inputs["ScreenObservationCoverage"] = coverage;
		inputs["ScreenNavigationAnchorsAvailable"] = navigationAnchorsAvailable;
		inputs["ScreenCoverageUse"] = "quality-diagnostic-not-exclusion";
		var flags = (MetricQualityFlag)qualityFlags & ~(MetricQualityFlag.NoLogicalStateVisits
			| MetricQualityFlag.IncompleteScreenObservation | MetricQualityFlag.PartialScreenObservation);
		if (!observation.Eligible) flags |= MetricQualityFlag.NoLogicalStateVisits;
		if (external && !observation.Eligible) flags |= MetricQualityFlag.IncompleteScreenObservation;
		else if (external && observation.CoverageLevel == "limited") flags |= MetricQualityFlag.PartialScreenObservation;
		return (inputs.ToJsonString(), (long)flags, observation);
	}
}
