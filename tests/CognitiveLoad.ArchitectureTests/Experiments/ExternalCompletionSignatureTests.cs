using System.Text.Json;
using CognitiveLoad.Infrastructure.Experiments;

namespace CognitiveLoad.ArchitectureTests.Experiments;

public sealed class ExternalCompletionSignatureTests
{
    [Fact]
    public void Automatic_reference_aggregation_preserves_common_checked_controls()
    {
        var firstPath = JsonSerializer.Serialize(new {
            requiredCheckedElementHashes = new[] { "ea1a1a1a1", "eb2b2b2b2", "ec3c3c3c3" },
            requiredElementHashes = new[] { "ed4d4d4d4" }
        });
        var secondPath = JsonSerializer.Serialize(new {
            requiredCheckedElementHashes = new[] { "ec3c3c3c3", "eb2b2b2b2", "ea1a1a1a1" },
            requiredElementHashes = new[] { "ee5e5e5e5" }
        });

        using var result = JsonDocument.Parse(ReferenceSetupService.CommonSignature([firstPath, secondPath]));
        var root = result.RootElement;
        Assert.False(root.TryGetProperty("requiredElementHashes", out _));
        Assert.Equal(new[] { "ea1a1a1a1", "eb2b2b2b2", "ec3c3c3c3" },
            root.GetProperty("requiredCheckedElementHashes").EnumerateArray().Select(x => x.GetString()).ToArray());
    }
}
