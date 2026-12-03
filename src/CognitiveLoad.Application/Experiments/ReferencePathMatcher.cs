using System.Text.Json;
using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Application.Experiments;

public static class ReferencePathMatcher
{
	public static (ReferenceStepPath Path, double Similarity)? Closest(IEnumerable<ReferenceStepPath> paths,
		string actualJson)
	{
		var ranked = paths.Where(x => x.Status == ReferencePathStatus.Ready)
			.Select(path => (Path: path, Similarity: Similarity(actualJson, path.SemanticActionsJson)))
			.OrderByDescending(x => x.Similarity).ThenBy(x => x.Path.PathIndex)
			.ThenBy(x => x.Path.FinishedAt).ThenBy(x => x.Path.Id).ToArray();
		return ranked.Length == 0 ? null : ranked[0];
	}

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
		// Use stable target fingerprints where both recordings have them. Older recordings
		// fall back to semantic action names. Coordinates and speed never choose the path.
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

	private static (string Action, string? Target)[]? Read(string json)
	{
		try
		{
			using var document = JsonDocument.Parse(json);
			if (document.RootElement.ValueKind != JsonValueKind.Array)
			{
				return null;
			}
			return document.RootElement.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String
				? (Action: x.GetString() ?? "", Target: (string?)null)
				: (Action: Text(x, "action") ?? "", Target: Text(x, "targetKey")))
				.Where(x => x.Action.Length > 0).ToArray();
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static string? Text(JsonElement item, string key) => item.ValueKind == JsonValueKind.Object
		&& item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
		? value.GetString() : null;
}
