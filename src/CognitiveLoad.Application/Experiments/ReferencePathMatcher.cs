using System.Text.Json;
using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Application.Experiments;

public static class ReferencePathMatcher
{

	#region Публічні методи

	/// <summary>
	/// Обирає найбільш схожий підтверджений еталонний шлях.
	/// </summary>
	public static (ReferenceStepPath Path, double Similarity)? Closest(IEnumerable<ReferenceStepPath> paths,
		string actualJson)
	{
		var ranked = paths.Where(WhereClosest).Select(path => (Path: path, Similarity: Similarity(actualJson,
			path.SemanticActionsJson))).OrderByDescending(GetSimilarity).ThenBy(GetPathIndex).ThenBy(GetFinishedAt)
				.ThenBy(GetId).ToArray();
		return ranked.Length == 0 ? null : ranked[0];
	}

	/// <summary>
	/// Обчислює подібність послідовностей змістовних дій.
	/// </summary>
	public static double Similarity(string leftJson, string rightJson)
	{
		var left = Read(leftJson);
		var right = Read(rightJson);
		if (left is null || right is null)
		{
			return 0;
		}

		if (left.Length == 0 || right.Length == 0)
		{
			return left.Length == right.Length ? 1 : 0;
		}

		// Якщо обидва записи містять сталі ідентифікатори цілей, порівнюємо їх. Для старих записів
		// використовуємо назви змістовних дій. Координати та швидкість не впливають на вибір шляху.
		var previous = new int[right.Length + 1];
		foreach (var a in left)
		{
			var current = new int[right.Length + 1];
			for (var j = 1; j <= right.Length; j++)
			{
				var b = right[j - 1];
				var same = string.Equals(a.Action, b.Action, StringComparison.OrdinalIgnoreCase)
					&& (a.Target is null || b.Target is null || a.Target == b.Target);
				current[j] = same ? previous[j - 1] + 1 : Math.Max(previous[j], current[j - 1]);
			}

			previous = current;
		}

		return 2d * previous[^1] / (left.Length + right.Length);
	}

	#endregion


	#region Приватні методи

	private static (string Action, string? Target)[]? Read(string json)
	{
		try
		{
			using var document = JsonDocument.Parse(json);
			if (document.RootElement.ValueKind != JsonValueKind.Array)
			{
				return null;
			}

			var resultSource = document.RootElement.EnumerateArray();
			var resultItems = new List<(string Action, string? Target)>();
			foreach (var item2 in resultSource)
			{
				var selectedItem = item2.ValueKind == JsonValueKind.String ? (Action: item2.GetString() ?? "",
					Target: (string? )null) : (Action: Text(item2,
					"action") ?? "", Target: Text(item2,
					"targetKey"));
				if (!(selectedItem.Action.Length > 0))
				{
					continue;
				}

				resultItems.Add(selectedItem);
			}

			return resultItems.ToArray();
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static string? Text(JsonElement item, string key)
	{
		return item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var value)
			&& value.ValueKind == JsonValueKind.String ? value.GetString() : null;
	}

	private static bool WhereClosest(ReferenceStepPath x)
	{
		return x.Status == ReferencePathStatus.Ready;
	}

	private static double GetSimilarity((ReferenceStepPath Path, double Similarity) x)
	{
		return x.Similarity;
	}

	private static int GetPathIndex((ReferenceStepPath Path, double Similarity) x)
	{
		return x.Path.PathIndex;
	}

	private static DateTimeOffset? GetFinishedAt((ReferenceStepPath Path, double Similarity) x)
	{
		return x.Path.FinishedAt;
	}

	private static Guid GetId((ReferenceStepPath Path, double Similarity) x)
	{
		return x.Path.Id;
	}

	#endregion
}
