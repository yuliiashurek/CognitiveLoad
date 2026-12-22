using System.Text.Json;
using CognitiveLoad.Domain.Telemetry;

namespace CognitiveLoad.Infrastructure.Telemetry;

// Сумісність із записами кроків, створеними до появи змістовних подій від власних елементів прототипу.
// Початкова телеметрія незмінна; еталони та показники використовують однаковий відбір натискань.
public static class ExternalReferenceActions
{

	#region Публічні методи

	/// <summary>
	/// Відбирає змістовні натискання для попереднього формату записів.
	/// </summary>
	public static IReadOnlyList<BrowserTelemetryEvent> LegacyClicks(IReadOnlyCollection<BrowserTelemetryEvent> events)
	{
		if (events.Any(AnyLegacyClicks) || !events.Any(AnyLegacyClicks2))
		{
			return[];
		}

		var resultSource = events;
		System.ArgumentNullException.ThrowIfNull(resultSource, "source");
		var resultItems = new List<BrowserTelemetryEvent>();
		foreach (var item in resultSource)
		{
			if (!(item.EventType == "click" && IsWorkClick(item.Payload)))
			{
				continue;
			}

			resultItems.Add(item);
		}

		return resultItems.ToArray();
	}

	/// <summary>
	/// Перевіряє належність натискання до роботи з досліджуваним інтерфейсом.
	/// </summary>
	public static bool IsWorkClick(string payload)
	{
		using var doc = JsonDocument.Parse(payload);
		var root = doc.RootElement;
		if (!root.TryGetProperty("element", out var element) || element.ValueKind != JsonValueKind.Object)
		{
			return false;
		}

		if (!element.TryGetProperty("rect", out var rect) || rect.ValueKind != JsonValueKind.Object)
		{
			return false;
		}

		// Попередня панель із закритим тіньовим деревом відображалася в подіях натискань як зовнішній DIV.
		// Розміри та відступи взято з панелі кроків розширення, а не із селекторів сайту.
		var panel = element.TryGetProperty("tag", out var tag) && tag.GetString() == "div" && Number(element,
			"domDepth") == 2 && Number(rect,
			"y") == 12 && Number(rect,
			"width") == 324 && Number(root,
			"viewportWidth")is { } viewport && Number(rect,
			"x")is { } left && Math.Abs(left + 324 + 12 - viewport) < 1;
		return !panel;
	}

	#endregion


	#region Приватні методи

	private static bool IsStepEvent(string payload)
	{
		using var doc = JsonDocument.Parse(payload);
		return doc.RootElement.TryGetProperty("kind", out var kind) && kind.ValueKind == JsonValueKind.String
			&& kind.GetString()is "reference-step-checkpoint" or "participant-step-completed";
	}

	private static double? Number(JsonElement root, string key)
	{
		return root.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Number
			&& value.TryGetDouble(out var number) ? number : null;
	}

	private static bool AnyLegacyClicks(BrowserTelemetryEvent x)
	{
		return x.EventType == "meaningful-interaction";
	}

	private static bool AnyLegacyClicks2(BrowserTelemetryEvent x)
	{
		return x.EventType == "state-changed" && IsStepEvent(x.Payload);
	}

	#endregion
}
