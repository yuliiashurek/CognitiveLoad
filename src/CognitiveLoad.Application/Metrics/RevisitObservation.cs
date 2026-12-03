namespace CognitiveLoad.Application.Metrics;

// Estimates returns within the actually observed navigation, including partial recordings.
public sealed record RevisitObservation(IReadOnlyList<string> States, double? Rate, bool Eligible,
	string CoverageLevel, string Scope)
{
	public const string PolicyVersion = "observed-navigation-partial-v2";
	public const double StandardScreenCoverage = .8;
	public static RevisitObservation Evaluate(IEnumerable<string> sequence, bool external,
		double coverage, bool? navigationAnchorsAvailable = null)
	{
		var states = new List<string>();
		foreach (var state in sequence)
		{
			// A completed task step is not a visited page or screen.
			if (string.IsNullOrWhiteSpace(state) || state.StartsWith("step:", StringComparison.Ordinal)) continue;
			if (states.Count == 0 || states[^1] != state) states.Add(state);
		}
		var eligible = states.Count > 0;
		var rate = eligible ? (states.Count - states.Distinct(StringComparer.Ordinal).Count()) / (double)states.Count : (double?)null;
		var screenNavigation = states.Any(x => x.StartsWith("screen-v3:", StringComparison.Ordinal));
		var standard = !external || screenNavigation && coverage >= StandardScreenCoverage && navigationAnchorsAvailable == true;
		var scope = screenNavigation ? "observed-screen-navigation"
			: external ? "observed-pages" : "hosted-logical-states";
		return new(states, rate, eligible, !eligible ? "insufficient" : standard ? "standard" : "limited", scope);
	}
}
