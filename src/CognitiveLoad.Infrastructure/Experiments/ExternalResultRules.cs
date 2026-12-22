using System.Text.Json;
using System.Text.RegularExpressions;

namespace CognitiveLoad.Infrastructure.Experiments;

public static class ExternalResultRules
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє, чи підтверджено еталонні дані.
	/// </summary>
	public static bool IsReviewed(string json)
	{
		if (!IsUsable(json))
		{
			return false;
		}

		using var document = JsonDocument.Parse(json);
		var rule = document.RootElement;
		return rule.TryGetProperty("alternatives", out var alternatives) ? alternatives.EnumerateArray()
			.All(AllIsReviewed) : rule.GetProperty("version").GetInt32() == 2 && rule.GetProperty("reviewed")
			.ValueKind == JsonValueKind.True;
	}

	/// <summary>
	/// Перевіряє придатність даних для подальшої обробки.
	/// </summary>
	public static bool IsUsable(string json)
	{
		try
		{
			using var document = JsonDocument.Parse(json);
			return IsUsable(document.RootElement);
		}
		catch (JsonException)
		{
			return false;
		}
	}

	/// <summary>
	/// Перевіряє придатність даних для подальшої обробки.
	/// </summary>
	public static bool IsUsable(JsonElement rule)
	{
		if (rule.ValueKind != JsonValueKind.Object || !rule.TryGetProperty("version", out var version)
			|| version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var v) || v is not (2 or 3))
		{
			return false;
		}

		if (rule.TryGetProperty("alternatives", out var alternatives))
		{
			return rule.EnumerateObject().All(AllIsUsable) && alternatives.ValueKind == JsonValueKind.Array
				&& alternatives.GetArrayLength()is> 0 and <= 100 && alternatives.EnumerateArray().All(AllIsUsable2);
		}

		if (v == 3)
		{
			return rule.EnumerateObject().All(AllIsUsable3) && rule.TryGetProperty("origin",
				out var automaticOrigin) && automaticOrigin.ValueKind == JsonValueKind.String
				&& Uri.TryCreate(automaticOrigin.GetString(),
				UriKind.Absolute, out var automaticUri) && automaticUri.Scheme is "https" or "http"
					&& automaticUri.GetLeftPart(UriPartial.Authority) == automaticOrigin.GetString()
					&& rule.TryGetProperty("before",
				out var before) && ValidScreen(before) && rule.TryGetProperty("after",
				out var after) && ValidScreen(after) && rule.TryGetProperty("actions",
				out var actions) && ValidHashes(actions,
				100);
		}

		return rule.EnumerateObject().All(AllIsUsable4) && rule.TryGetProperty("pageIdentity",
			out var pageIdentity) && pageIdentity.ValueKind == JsonValueKind.String
			&& Regex.IsMatch(pageIdentity.GetString()!,
			"^[a-f0-9]{64}$") && rule.TryGetProperty("origin",
			out var origin) && origin.ValueKind == JsonValueKind.String && Uri.TryCreate(origin.GetString(),
			UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http"
				&& uri.GetLeftPart(UriPartial.Authority) == origin.GetString() && rule.TryGetProperty("reviewed",
			out var reviewed) && reviewed.ValueKind == JsonValueKind.True && rule.TryGetProperty("assertions",
			out var assertions) && ValidObservations(assertions,
			100) && (!rule.TryGetProperty("tables",
			out var tables) || ValidTables(tables)) && ValidCompletionMode(rule,
			assertions);
	}

	/// <summary>
	/// Перевіряє коректність описів таблиць.
	/// </summary>
	public static bool ValidTables(JsonElement tables)
	{
		return tables.ValueKind == JsonValueKind.Array && tables.GetArrayLength() <= 100 && tables.EnumerateArray()
			.All(AllValidTables);
	}

	/// <summary>
	/// Перевіряє коректність контрольних значень.
	/// </summary>
	public static bool ValidHashes(JsonElement items, int maximum)
	{
		return items.ValueKind == JsonValueKind.Array && items.GetArrayLength() <= maximum && items.EnumerateArray()
			.All(AllValidHashes);
	}

	/// <summary>
	/// Перевіряє коректність опису стану екрана.
	/// </summary>
	public static bool ValidScreen(JsonElement screen)
	{
		return screen.ValueKind == JsonValueKind.Object && screen.EnumerateObject().All(AllValidScreen)
			&& screen.TryGetProperty("text",
			out var text) && ValidHashes(text,
			384) && screen.TryGetProperty("structure",
			out var structure) && ValidHashes(structure,
			128) && screen.TryGetProperty("state",
			out var state) && ValidHashes(state,
			128) && screen.TryGetProperty("media",
			out var media) && ValidHashes(media,
			64) && screen.TryGetProperty("opaque",
			out var opaque) && opaque.ValueKind is JsonValueKind.True or JsonValueKind.False;
	}

	/// <summary>
	/// Перевіряє придатність записаних спостережень.
	/// </summary>
	public static bool ValidObservations(JsonElement items, int maximum)
	{
		return items.ValueKind == JsonValueKind.Array && items.GetArrayLength() <= maximum && items.EnumerateArray()
			.All(AllValidObservations);
	}

	/// <summary>
	/// Повертає альтернативні варіанти еталонного проходження.
	/// </summary>
	public static string Alternatives(IReadOnlyList<string> rules)
	{
		// Шлях визначається повним набором ознак. Не відкидаємо ознаки, що відрізняють його від інших шляхів.
		if (rules.Count == 0 || rules.Count > 100 || rules.Any(AnyAlternatives))
		{
			return "{}";
		}

		return JsonSerializer.Serialize(new { version = 2, alternatives = rules.Distinct()
			.Select(SelectAlternatives).ToArray() });
	}

	#endregion


	#region Приватні методи

	private static bool ValidCompletionMode(JsonElement rule, JsonElement assertions)
	{
		var count = assertions.GetArrayLength() + (rule.TryGetProperty("tables",
			out var tables) ? tables.GetArrayLength() : 0);
		if (!rule.TryGetProperty("mode", out var mode))
		{
			return !rule.TryGetProperty("actions", out _) && count > 0;
		}

		if (mode.ValueKind != JsonValueKind.String || !rule.TryGetProperty("actions", out var actions)
			|| !ValidHashes(actions,
			100))
		{
			return false;
		}

		return mode.GetString() switch
		{
			"result" => count > 0 && actions.GetArrayLength() == 0,
			"action" => count == 0 && actions.GetArrayLength() > 0,
			"both" => count > 0 && actions.GetArrayLength() > 0,
			_ => false
		};
	}

	private static bool ValidTableOperator(JsonElement cell)
	{
		var comparison = "equals";
		if (cell.TryGetProperty("operator", out var op))
		{
			if (op.ValueKind != JsonValueKind.String)
			{
				return false;
			}

			comparison = op.GetString();
		}

		var hasLength = cell.TryGetProperty("length", out var length);
		return comparison switch
		{
			"equals" or "not-empty" or "empty" => !hasLength,
			"starts-with" or "ends-with" or "length-equals" => hasLength
				&& length.ValueKind == JsonValueKind.Number && length.TryGetInt32(out var count)
				&& count >= (comparison == "length-equals" ? 0 : 1) && count <= 4096,
			_ => false
		};
	}

	private static bool IsHash(JsonElement value)
	{
		return value.ValueKind == JsonValueKind.String && Regex.IsMatch(value.GetString()!, "^[a-f0-9]{64}$");
	}

	private static bool AllIsReviewed(JsonElement x)
	{
		return x.GetProperty("version").GetInt32() == 2 && x.TryGetProperty("reviewed", out var reviewed)
			&& reviewed.ValueKind == JsonValueKind.True;
	}

	private static bool AllIsUsable(JsonProperty x)
	{
		return x.Name is "version" or "alternatives";
	}

	private static bool AllIsUsable2(JsonElement x)
	{
		return x.ValueKind == JsonValueKind.Object && !x.TryGetProperty("alternatives", out _) && IsUsable(x);
	}

	private static bool AllIsUsable3(JsonProperty x)
	{
		return x.Name is "version" or "origin" or "before" or "after" or "actions";
	}

	private static bool AllIsUsable4(JsonProperty x)
	{
		return x.Name is "version" or "origin" or "pageIdentity" or "reviewed" or "assertions" or "mode" or "actions" or "tables";
	}

	private static bool AllValidTables(JsonElement t)
	{
		return t.ValueKind == JsonValueKind.Object && t.EnumerateObject().All(p => p.Name is "key" or "rows")
			&& t.TryGetProperty("key",
			out var key) && IsHash(key) && t.TryGetProperty("rows",
			out var rows) && rows.ValueKind == JsonValueKind.Array && rows.GetArrayLength()is> 0 and <= 100
				&& rows.EnumerateArray().All(row => row.ValueKind == JsonValueKind.Array
				&& row.GetArrayLength()is> 0 and <= 100 && row.EnumerateArray()
				.All(c => c.ValueKind == JsonValueKind.Object && c.EnumerateObject()
				.All(p => p.Name is "column" or "value" or "operator" or "length") && c.TryGetProperty("column",
			out var column) && IsHash(column) && c.TryGetProperty("value",
			out var value) && IsHash(value) && ValidTableOperator(c)) && row.EnumerateArray()
				.Select(c => c.GetProperty("column").GetString()).Distinct().Count() == row.GetArrayLength());
	}

	private static bool AllValidHashes(JsonElement x)
	{
		return x.ValueKind == JsonValueKind.String && Regex.IsMatch(x.GetString()!, "^[a-f0-9]{64}$");
	}

	private static bool AllValidScreen(JsonProperty x)
	{
		return x.Name is "text" or "structure" or "state" or "media" or "opaque";
	}

	private static bool AllValidObservations(JsonElement x)
	{
		return x.ValueKind == JsonValueKind.Object && x.EnumerateObject()
			.All(p => p.Name is "key" or "property" or "value") && x.TryGetProperty("key",
			out var key) && key.ValueKind == JsonValueKind.String && Regex.IsMatch(key.GetString()!,
			"^[a-f0-9]{64}$") && x.TryGetProperty("property",
			out var property) && property.ValueKind == JsonValueKind.String
				&& property.GetString()is "visible" or "checked" or "selected" or "expanded" or "loaded" or "text" or "value"
				&& x.TryGetProperty("value",
			out var value) && (property.GetString()is "text" or "value" ? value.ValueKind == JsonValueKind.String
				&& Regex.IsMatch(value.GetString()!,
			"^[a-f0-9]{64}$") : value.ValueKind is JsonValueKind.True or JsonValueKind.False);
	}

	private static bool AnyAlternatives(string x)
	{
		return !IsUsable(x);
	}

	private static JsonElement SelectAlternatives(string x)
	{
		using var document = JsonDocument.Parse(x);
		return document.RootElement.Clone();
	}

	#endregion
}
