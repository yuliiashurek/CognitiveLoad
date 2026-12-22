using CognitiveLoad.Application.HostedInterfaces;
using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.ArchitectureTests.Experiments;

public class SurveyReferenceTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Both_variants_share_one_expected_final_state_but_not_one_reference_artifact».
	/// </summary>
	[Fact]
	public void Both_variants_share_one_expected_final_state_but_not_one_reference_artifact()
	{
		Assert.True(SurveyReferenceProtocol.IsSurvey(SurveyReferenceProtocol.VariantAKey));
		Assert.True(SurveyReferenceProtocol.IsSurvey(SurveyReferenceProtocol.VariantBKey));
		Assert.Equal(SurveyReferenceProtocol.ExpectedFinalState, SurveyReferenceProtocol.ExpectedFinalState);
		var taskA = Guid.NewGuid();
		var taskB = Guid.NewGuid();
		var a = ReferenceExecution.Record(taskA, SurveyReferenceProtocol.VariantAKey, "1.0.0",
			SurveyReferenceProtocol.ExpectedFinalState, SurveyReferenceProtocol.ExpectedFinalState, "[\"save\"]",
			"[\"GeneralSettings\"]", "[]", 1, 1, 10, MouseCoordinateSystem.NormalizedViewport, 1000, 800, 1,
			DateTimeOffset.UtcNow);
		var b = ReferenceExecution.Record(taskB, SurveyReferenceProtocol.VariantBKey, "1.0.0",
			SurveyReferenceProtocol.ExpectedFinalState, SurveyReferenceProtocol.ExpectedFinalState, "[\"save\"]",
			"[\"GeneralSettings\"]", "[]", 2, 2, 20, MouseCoordinateSystem.NormalizedViewport, 1000, 800, 1,
			DateTimeOffset.UtcNow);
		Assert.NotEqual(a.ExperimentTaskId, b.ExperimentTaskId);
		Assert.NotEqual(a.HostedTemplateKey, b.HostedTemplateKey);
		Assert.Equal(a.ExpectedResultJson, b.ExpectedResultJson);
		Assert.NotEqual(a.ActionCount, b.ActionCount);
		Assert.NotEqual(a.MousePathLength, b.MousePathLength);
	}

	/// <summary>
	/// Перевіряє сценарій «Final_state_is_checked_structurally_not_against_reference_click_path».
	/// </summary>
	[Fact]
	public void Final_state_is_checked_structurally_not_against_reference_click_path()
	{
		var expected = SurveyReferenceProtocol.ExpectedFinalState;
		Assert.True(SurveyReferenceProtocol.MatchesExpected(expected, expected));
		Assert.True(SurveyReferenceProtocol.MatchesExpected(expected,
			"{\"questions\":[{\"required\":true,\"max\":5,\"min\":1,\"type\":\"Rating\",\"text\":\"Наскільки ви задоволені сервісом?\"},{\"required\":false,\"type\":\"Text\",\"text\":\"Що варто покращити?\"}],\"status\":\"Active\",\"anonymous\":true,\"durationDays\":7,\"priority\":\"High\",\"title\":\"Оцінка сервісу\"}"));
		Assert.False(SurveyReferenceProtocol.MatchesExpected(expected, expected.Replace("\"High\"", "\"Normal\"")));
	}

	/// <summary>
	/// Перевіряє сценарій «Confirmed_reference_cannot_be_confirmed_twice».
	/// </summary>
	[Fact]
	public void Confirmed_reference_cannot_be_confirmed_twice()
	{
		var at = DateTimeOffset.UtcNow;
		var reference = ReferenceExecution.Record(Guid.NewGuid(), SurveyReferenceProtocol.VariantAKey, "1.0.0", "{}",
			"{}", "[]", "[]", "[]", 1, 1, 10, MouseCoordinateSystem.NormalizedViewport, 1000, 800, 1, at);
		reference.Confirm(at.AddSeconds(1));
		Assert.Throws<CognitiveLoad.Domain.Common.DomainRuleViolationException>(() => reference.Confirm(at.AddSeconds(2)));
	}

	#endregion
}
