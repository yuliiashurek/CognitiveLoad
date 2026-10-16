using CognitiveLoad.Infrastructure.Metrics;

namespace CognitiveLoad.ArchitectureTests.Metrics;

public sealed class CompletionAttemptPolicyTests
{
    [Fact]
    public void Unconfirmed_and_confirmed_failures_share_a_counter_per_step()
    {
        var policy = new CompletionAttemptPolicy();
        string Payload(Guid id, string kind) => System.Text.Json.JsonSerializer.Serialize(new { stepId = id, kind, severity = "Minor" });
        var first = Guid.NewGuid(); var second = Guid.NewGuid();
        Assert.Equal("Minor", policy.Classify("state-changed", Payload(first, "verification-unconfirmed")));
        Assert.Equal("Minor", policy.Classify("error", Payload(first, "failed-completion-attempt")));
        Assert.Equal("Minor", policy.Classify("state-changed", Payload(second, "verification-unconfirmed")));
        Assert.Equal("Major", policy.Classify("state-changed", Payload(first, "verification-unconfirmed")));
        Assert.Equal("Major", policy.Classify("error", Payload(first, "failed-completion-attempt")));
        Assert.Null(policy.Classify("state-changed", Payload(first, "participant-step-completed")));
        Assert.Null(policy.Classify("technical-failure", Payload(first, "verification-unconfirmed")));
        Assert.Equal(4, policy.Attempts[first]); Assert.Equal(1, policy.Attempts[second]);
        Assert.Equal("Critical", policy.Classify("error", "{\"severity\":\"Critical\"}"));
    }
}
