using System.Text.Json;
using CognitiveLoad.Infrastructure.Experiments;

namespace CognitiveLoad.ArchitectureTests.Experiments;

public sealed class ExternalCompletionSignatureTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Automatic_screens_and_alternative_paths_preserve_hashed_evidence».
	/// </summary>
	[Fact]
	public void Automatic_screens_and_alternative_paths_preserve_hashed_evidence()
	{
		var screen = new
		{
			text = new[]
			{
				new string ('a', 64)
			},
			structure = Array.Empty<string>(),
			state = Array.Empty<string>(),
			media = Array.Empty<string>(),
			opaque = false
		};
		var rule = JsonSerializer.Serialize(new { version = 3, origin = "https://example.org", before = screen,
			after = screen, actions = new[] { new string ('b',
			64) } });
		Assert.True(ExternalResultRules.IsUsable(rule));
		Assert.False(ExternalResultRules.IsReviewed(rule));
		Assert.True(ExternalResultRules.IsUsable(ExternalResultRules.Alternatives([rule, rule])));
		Assert.False(ExternalResultRules.IsUsable(rule.Replace(new string ('a', 64), "private filename")));
		Assert.False(ExternalResultRules.IsUsable(rule.Replace("\"opaque\":false",
			"\"opaque\":false,\"html\":\"raw\"")));
	}

	/// <summary>
	/// Перевіряє сценарій «Alternative_paths_keep_their_complete_conditions».
	/// </summary>
	[Fact]
	public void Alternative_paths_keep_their_complete_conditions()
	{
		var firstPath = Rule('a');
		Assert.True(ExternalResultRules.IsReviewed(firstPath));
		var secondPath = Rule('b');
		using var result = JsonDocument.Parse(ReferenceSetupService.CommonSignature([firstPath, secondPath]));
		var root = result.RootElement;
		Assert.True(ExternalResultRules.IsUsable(root));
		var alternatives = root.GetProperty("alternatives");
		Assert.Equal(2, alternatives.GetArrayLength());
		Assert.Equal(new string ('a', 64), alternatives[0].GetProperty("assertions")[0].GetProperty("key").GetString());
		Assert.Equal(new string ('b', 64), alternatives[1].GetProperty("assertions")[0].GetProperty("key").GetString());
	}

	/// <summary>
	/// Перевіряє сценарій «Reviewed_modes_validate_required_evidence».
	/// </summary>
	[Theory]
	[InlineData("result", 1, 0, true)]
	[InlineData("action", 0, 1, true)]
	[InlineData("both", 1, 1, true)]
	[InlineData("action", 0, 0, false)]
	[InlineData("both", 1, 0, false)]
	[InlineData("result", 1, 1, false)]
	[InlineData("invalid", 1, 1, false)]
	public void Reviewed_modes_validate_required_evidence(string mode, int assertionCount, int actionCount, bool valid)
	{
		var rule = JsonSerializer.Serialize(new { version = 2, origin = "https://example.org",
			pageIdentity = new string ('c',
			64), reviewed = true, mode, assertions = Enumerable.Range(0,
			assertionCount).Select(_ => new { key = new string ('a',
			64), property = "visible", value = true }), actions = Enumerable.Range(0,
			actionCount).Select(SelectValue) });
		Assert.Equal(valid, ExternalResultRules.IsUsable(rule));
		Assert.Equal(valid, ExternalResultRules.IsReviewed(rule));
	}

	/// <summary>
	/// Перевіряє сценарій «Table_conditions_preserve_row_groups_and_reject_raw_values».
	/// </summary>
	[Fact]
	public void Table_conditions_preserve_row_groups_and_reject_raw_values()
	{
		var value = new string ('a', 64);
		var rule = JsonSerializer.Serialize(new { version = 2, origin = "https://example.org",
			pageIdentity = new string ('c',
			64), reviewed = true, mode = "result", actions = Array.Empty<string>(),
				assertions = Array.Empty<object>(), tables = new[] { new { key = new string ('b',
			64), rows = new[] { new[] { new { column = new string ('d',
			64), value } } } } } });
		Assert.True(ExternalResultRules.IsReviewed(rule));
		Assert.True(ExternalResultRules.IsUsable(ExternalResultRules.Alternatives([rule])));
		Assert.False(ExternalResultRules.IsUsable(rule.Replace(value, "raw cell text")));
		Assert.False(ExternalResultRules.IsUsable(rule.Replace("\"mode\":\"result\"", "\"mode\":\"action\"")));
	}

	/// <summary>
	/// Перевіряє сценарій «Table_comparison_operators_validate_parameters».
	/// </summary>
	[Theory]
	[InlineData("equals", null, true)]
	[InlineData("not-empty", null, true)]
	[InlineData("empty", null, true)]
	[InlineData("starts-with", 3, true)]
	[InlineData("ends-with", 3, true)]
	[InlineData("length-equals", 5, true)]
	[InlineData("length-equals", 0, true)]
	[InlineData("starts-with", 0, false)]
	[InlineData("ends-with", null, false)]
	[InlineData("length-equals", -1, false)]
	[InlineData("length-equals", 4097, false)]
	[InlineData("not-empty", 2, false)]
	[InlineData("unknown", null, false)]
	public void Table_comparison_operators_validate_parameters(string comparison, int? length, bool valid)
	{
		var cell = new Dictionary<string, object>
		{
			["column"] = new string ('d', 64),
			["value"] = new string ('a', 64),
			["operator"] = comparison
		};
		if (length.HasValue)
		{
			cell["length"] = length.Value;
		}

		var json = JsonSerializer.Serialize(new { version = 2, origin = "https://example.org",
			pageIdentity = new string ('c',
			64), reviewed = true, assertions = Array.Empty<object>(), tables = new[] { new { key = new string ('b',
			64), rows = new[] { new[] { cell } } } } });
		Assert.Equal(valid, ExternalResultRules.IsReviewed(json));
		Assert.False(ExternalResultRules.IsUsable(json.Replace(new string ('a', 64), "private text")));
	}

	/// <summary>
	/// Перевіряє сценарій «Invalid_or_legacy_rules_are_not_automatic_proof».
	/// </summary>
	[Theory]
	[InlineData("{}")]
	[InlineData("null")]
	[InlineData("{\"minSelectedControls\":1}")]
	[InlineData("{\"version\":2,\"alternatives\":[null]}")]
	[InlineData("{\"version\":2,\"alternatives\":[]}")]
	public void Invalid_or_legacy_rules_are_not_automatic_proof(string json)
	{
		Assert.False(ExternalResultRules.IsUsable(json));
		Assert.Equal("{}", ReferenceSetupService.CommonSignature([Rule('a'), json]));
	}

	/// <summary>
	/// Перевіряє сценарій «Unreviewed_rules_cannot_be_used».
	/// </summary>
	[Fact]
	public void Unreviewed_rules_cannot_be_used()
	{
		Assert.False(ExternalResultRules.IsUsable(Rule('a').Replace("\"reviewed\":true", "\"reviewed\":false")));
	}

	#endregion


	#region Приватні методи

	private static string Rule(char key)
	{
		return JsonSerializer.Serialize(new { version = 2, origin = "https://example.org",
			pageIdentity = new string ('c',
			64), reviewed = true, assertions = new[] { new { key = new string (key,
			64), property = "selected", value = true } } });
	}

	private string SelectValue(int _)
	{
		return new string ('b', 64);
	}

	#endregion
}
