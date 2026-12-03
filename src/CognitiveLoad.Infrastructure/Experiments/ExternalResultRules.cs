using System.Text.Json;
using System.Text.RegularExpressions;

namespace CognitiveLoad.Infrastructure.Experiments;

public static class ExternalResultRules
{
	public static bool IsReviewed(string json)
	{
		if (!IsUsable(json))
		{
			return false;
		}
		using var document = JsonDocument.Parse(json);
		var rule = document.RootElement;
		return rule.TryGetProperty("alternatives", out var alternatives)
			? alternatives.EnumerateArray().All(x => x.GetProperty("version").GetInt32() == 2
				&& x.TryGetProperty("reviewed", out var reviewed) && reviewed.ValueKind == JsonValueKind.True)
			: rule.GetProperty("version").GetInt32() == 2 && rule.GetProperty("reviewed").ValueKind == JsonValueKind.True;
	}

	public static bool IsUsable(string json)
	{
		try
		{
			using var document = JsonDocument.Parse(json);
			return IsUsable(document.RootElement);
		}
		catch (JsonException) { return false; }
	}

	public static bool IsUsable(JsonElement rule)
	{
		if (rule.ValueKind != JsonValueKind.Object
			|| !rule.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number
			|| !version.TryGetInt32(out var v) || v is not (2 or 3))
		{
			return false;
		}
		if (rule.TryGetProperty("alternatives", out var alternatives))
		{
			return rule.EnumerateObject().All(x => x.Name is "version" or "alternatives")
			&& alternatives.ValueKind == JsonValueKind.Array && alternatives.GetArrayLength() is > 0 and <= 100
			&& alternatives.EnumerateArray().All(x => x.ValueKind == JsonValueKind.Object
				&& !x.TryGetProperty("alternatives", out _) && IsUsable(x));
		}
		if (v == 3)
		{
			return rule.EnumerateObject().All(x => x.Name is "version" or "origin" or "before" or "after" or "actions")
		&& rule.TryGetProperty("origin", out var automaticOrigin) && automaticOrigin.ValueKind == JsonValueKind.String
		&& Uri.TryCreate(automaticOrigin.GetString(), UriKind.Absolute, out var automaticUri) && automaticUri.Scheme is "https" or "http"
		&& automaticUri.GetLeftPart(UriPartial.Authority) == automaticOrigin.GetString()
		&& rule.TryGetProperty("before", out var before) && ValidScreen(before)
		&& rule.TryGetProperty("after", out var after) && ValidScreen(after)
		&& rule.TryGetProperty("actions", out var actions) && ValidHashes(actions, 100);
		}
		return rule.EnumerateObject().All(
			x => x.Name is "version" or "origin" or "pageIdentity" or "reviewed" or "assertions" or "mode" or "actions" or "tables")
			&& rule.TryGetProperty("pageIdentity", out var pageIdentity) && pageIdentity.ValueKind == JsonValueKind.String
			&& Regex.IsMatch(pageIdentity.GetString()!, "^[a-f0-9]{64}$")
			&& rule.TryGetProperty("origin", out var origin) && origin.ValueKind == JsonValueKind.String
			&& Uri.TryCreate(origin.GetString(), UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http"
			&& uri.GetLeftPart(UriPartial.Authority) == origin.GetString()
			&& rule.TryGetProperty("reviewed", out var reviewed) && reviewed.ValueKind == JsonValueKind.True
			&& rule.TryGetProperty("assertions", out var assertions) && ValidObservations(assertions, 100)
			&& (!rule.TryGetProperty("tables", out var tables) || ValidTables(tables))
			&& ValidCompletionMode(rule, assertions);
	}

	private static bool ValidCompletionMode(JsonElement rule, JsonElement assertions)
	{
		var count = assertions.GetArrayLength() + (rule.TryGetProperty("tables", out var tables) ? tables.GetArrayLength() : 0);
		if (!rule.TryGetProperty("mode", out var mode))
		{
			return !rule.TryGetProperty("actions", out _) && count > 0;
		}
		if (mode.ValueKind != JsonValueKind.String || !rule.TryGetProperty("actions", out var actions)
			|| !ValidHashes(actions, 100))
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

	public static bool ValidTables(JsonElement tables) => tables.ValueKind == JsonValueKind.Array
		&& tables.GetArrayLength() <= 100 && tables.EnumerateArray().All(t => t.ValueKind == JsonValueKind.Object
			&& t.EnumerateObject().All(p => p.Name is "key" or "rows")
			&& t.TryGetProperty("key", out var key) && IsHash(key)
			&& t.TryGetProperty("rows", out var rows) && rows.ValueKind == JsonValueKind.Array && rows.GetArrayLength() is > 0 and <= 100
			&& rows.EnumerateArray().All(
				row => row.ValueKind == JsonValueKind.Array && row.GetArrayLength() is > 0 and <= 100
				&& row.EnumerateArray().All(c => c.ValueKind == JsonValueKind.Object && c.EnumerateObject().All(
					p => p.Name is "column" or "value" or "operator" or "length")
					&& c.TryGetProperty("column", out var column) && IsHash(column) && c.TryGetProperty("value",
						out var value) && IsHash(value) && ValidTableOperator(c))
				&& row.EnumerateArray().Select(c => c.GetProperty("column").GetString()).Distinct().Count() == row.GetArrayLength()));
	private static bool ValidTableOperator(JsonElement cell)
	{
		var comparison = "equals";
		if (cell.TryGetProperty("operator", out var op))
		{
			if (op.ValueKind != JsonValueKind.String) return false;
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
	private static bool IsHash(JsonElement value) => value.ValueKind == JsonValueKind.String && Regex.IsMatch(
		value.GetString()!, "^[a-f0-9]{64}$");

	public static bool ValidHashes(JsonElement items, int maximum) => items.ValueKind == JsonValueKind.Array
		&& items.GetArrayLength() <= maximum && items.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String
			&& Regex.IsMatch(x.GetString()!, "^[a-f0-9]{64}$"));

	public static bool ValidScreen(JsonElement screen) => screen.ValueKind == JsonValueKind.Object
		&& screen.EnumerateObject().All(x => x.Name is "text" or "structure" or "state" or "media" or "opaque")
		&& screen.TryGetProperty("text", out var text) && ValidHashes(text, 384)
		&& screen.TryGetProperty("structure", out var structure) && ValidHashes(structure, 128)
		&& screen.TryGetProperty("state", out var state) && ValidHashes(state, 128)
		&& screen.TryGetProperty("media", out var media) && ValidHashes(media, 64)
		&& screen.TryGetProperty("opaque", out var opaque) && opaque.ValueKind is JsonValueKind.True or JsonValueKind.False;

	public static bool ValidObservations(JsonElement items, int maximum)
	{
		return items.ValueKind == JsonValueKind.Array && items.GetArrayLength() <= maximum
			&& items.EnumerateArray().All(x => x.ValueKind == JsonValueKind.Object
				&& x.EnumerateObject().All(p => p.Name is "key" or "property" or "value")
				&& x.TryGetProperty("key", out var key) && key.ValueKind == JsonValueKind.String
				&& Regex.IsMatch(key.GetString()!, "^[a-f0-9]{64}$")
				&& x.TryGetProperty("property", out var property) && property.ValueKind == JsonValueKind.String
				&& property.GetString() is "visible" or "checked" or "selected" or "expanded" or "loaded" or "text" or "value"
				&& x.TryGetProperty("value", out var value) && (property.GetString() is "text" or "value"
					? value.ValueKind == JsonValueKind.String && Regex.IsMatch(value.GetString()!, "^[a-f0-9]{64}$")
					: value.ValueKind is JsonValueKind.True or JsonValueKind.False));
	}

	public static string Alternatives(IReadOnlyList<string> rules)
	{
		// A path is a complete conjunction; never intersect away its distinguishing evidence.
		if (rules.Count == 0 || rules.Count > 100 || rules.Any(x => !IsUsable(x)))
		{
			return "{}";
		}
		return JsonSerializer.Serialize(new
		{
			version = 2,
			alternatives = rules.Distinct().Select(x =>
		{
			using var document = JsonDocument.Parse(x);
			return document.RootElement.Clone();
		}).ToArray()
		});
	}
}
