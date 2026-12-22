namespace CognitiveLoad.Application.Metrics;

// Оцінює повернення лише в межах зафіксованої навігації, зокрема для часткових записів.
public record RevisitObservation(IReadOnlyList<string> States, double? Rate, bool Eligible, string CoverageLevel,
	string Scope)
{
	public const string PolicyVersion = "observed-navigation-partial-v2";
	public const double StandardScreenCoverage = .8;

	#region Публічні методи

	/// <summary>
	/// Обчислює результат поточного компонента.
	/// </summary>
	public static RevisitObservation Evaluate(IEnumerable<string> sequence, bool external, double coverage,
		bool? navigationAnchorsAvailable = null)
	{
		var states = new List<string>();
		foreach (var state in sequence)
		{
			// Завершення кроку завдання саме по собі не є відвідуванням сторінки чи екрана.
			if (string.IsNullOrWhiteSpace(state) || state.StartsWith("step:", StringComparison.Ordinal))
			{
				continue;
			}

			if (states.Count == 0 || states[^1] != state)
			{
				states.Add(state);
			}
		}

		var eligible = states.Count > 0;
		var rate = eligible ? (states.Count - states.Distinct(StringComparer.Ordinal)
			.Count()) / (double)states.Count : (double? )null;
		var screenNavigation = states.Any(AnyEvaluate);
		var standard = !external || screenNavigation && coverage >= StandardScreenCoverage
			&& navigationAnchorsAvailable == true;
		var scope = screenNavigation ? "observed-screen-navigation" : external ? "observed-pages" : "hosted-logical-states";
		return new(states, rate, eligible, !eligible ? "insufficient" : standard ? "standard" : "limited", scope);
	}

	#endregion


	#region Приватні методи

	private static bool AnyEvaluate(string x)
	{
		return x.StartsWith("screen-v3:", StringComparison.Ordinal);
	}

	#endregion
}
