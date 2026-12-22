using System.Text.Json;

namespace CognitiveLoad.Infrastructure.Metrics;

// Створюємо окремий об'єкт для виконання завдання та обробляємо події у хронологічному порядку.
public sealed class CompletionAttemptPolicy
{
	public Dictionary<Guid, int> Attempts { get; } = [];


	#region Публічні методи

	/// <summary>
	/// Визначає категорію за переданими результатами оцінювання.
	/// </summary>
	public string? Classify(string eventType, string payload)
	{
		using var doc = JsonDocument.Parse(payload);
		var root = doc.RootElement;
		if (eventType is "error" or "state-changed" && root.TryGetProperty("kind", out var kind)
			&& kind.GetString()is "failed-completion-attempt" or "verification-unconfirmed"
			&& root.TryGetProperty("stepId",
			out var step) && Guid.TryParse(step.GetString(),
			out var id))
		{
			var attempt = Attempts.GetValueOrDefault(id) + 1;
			Attempts[id] = attempt;
			return attempt >= 3 ? "Major" : "Minor";
		}

		return eventType == "error" && root.TryGetProperty("severity", out var severity) ? severity.GetString() : null;
	}

	#endregion
}
