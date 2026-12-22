using CognitiveLoad.Infrastructure.Metrics;

namespace CognitiveLoad.ArchitectureTests.Metrics;

public class CompletionAttemptPolicyTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Unconfirmed_and_confirmed_failures_share_a_counter_per_step».
	/// </summary>
	[Fact]
	public void Unconfirmed_and_confirmed_failures_share_a_counter_per_step()
	{
		var policy = new CompletionAttemptPolicy();
		var first = Guid.NewGuid();
		var second = Guid.NewGuid();
		Assert.Equal("Minor", policy.Classify("state-changed", SerializePayload(first, "verification-unconfirmed")));
		Assert.Equal("Minor", policy.Classify("error", SerializePayload(first, "failed-completion-attempt")));
		Assert.Equal("Minor", policy.Classify("state-changed", SerializePayload(second, "verification-unconfirmed")));
		Assert.Equal("Major", policy.Classify("state-changed", SerializePayload(first, "verification-unconfirmed")));
		Assert.Equal("Major", policy.Classify("error", SerializePayload(first, "failed-completion-attempt")));
		Assert.Null(policy.Classify("state-changed", SerializePayload(first, "participant-step-completed")));
		Assert.Null(policy.Classify("technical-failure", SerializePayload(first, "verification-unconfirmed")));
		Assert.Equal(4, policy.Attempts[first]);
		Assert.Equal(1, policy.Attempts[second]);
		Assert.Equal("Critical", policy.Classify("error", "{\"severity\":\"Critical\"}"));
	}

	#endregion


	#region Приватні методи

	private string SerializePayload(Guid id, string kind)
	{
		return System.Text.Json.JsonSerializer.Serialize(new { stepId = id, kind, severity = "Minor" });
	}

	#endregion
}
