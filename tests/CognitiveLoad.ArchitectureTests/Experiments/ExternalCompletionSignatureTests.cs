using System.Text.Json;
using CognitiveLoad.Infrastructure.Experiments;

namespace CognitiveLoad.ArchitectureTests.Experiments;

public sealed class ExternalCompletionSignatureTests
{
    [Fact]
    public void Automatic_screens_and_alternative_paths_preserve_hashed_evidence()
    {
        var screen = new { text = new[] { new string('a', 64) }, structure = Array.Empty<string>(),
            state = Array.Empty<string>(), media = Array.Empty<string>(), opaque = false };
        var rule = JsonSerializer.Serialize(new { version = 3, origin = "https://example.org", before = screen,
            after = screen, actions = new[] { new string('b', 64) } });
        Assert.True(ExternalResultRules.IsUsable(rule));
        Assert.True(ExternalResultRules.IsUsable(ExternalResultRules.Alternatives([rule, rule])));
        Assert.False(ExternalResultRules.IsUsable(rule.Replace(new string('a', 64), "private filename")));
        Assert.False(ExternalResultRules.IsUsable(rule.Replace("\"opaque\":false", "\"opaque\":false,\"html\":\"raw\"")));
    }
    [Fact]
    public void Alternative_paths_keep_their_complete_conditions()
    {
        var firstPath = Rule('a');
        var secondPath = Rule('b');

        using var result = JsonDocument.Parse(ReferenceSetupService.CommonSignature([firstPath, secondPath]));
        var root = result.RootElement;
        Assert.True(ExternalResultRules.IsUsable(root));
        var alternatives = root.GetProperty("alternatives");
        Assert.Equal(2, alternatives.GetArrayLength());
        Assert.Equal(new string('a', 64), alternatives[0].GetProperty("assertions")[0].GetProperty("key").GetString());
        Assert.Equal(new string('b', 64), alternatives[1].GetProperty("assertions")[0].GetProperty("key").GetString());
    }

    private static string Rule(char key) => JsonSerializer.Serialize(new {
        version = 2, origin = "https://example.org", pageIdentity = new string('c', 64), reviewed = true,
        assertions = new[] { new { key = new string(key, 64), property = "selected", value = true } }
    });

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

    [Fact]
    public void Unreviewed_rules_cannot_be_used() => Assert.False(ExternalResultRules.IsUsable(
        Rule('a').Replace("\"reviewed\":true", "\"reviewed\":false")));
}
