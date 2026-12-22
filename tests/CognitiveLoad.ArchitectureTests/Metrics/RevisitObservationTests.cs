using System.Text.Json;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Domain.Metrics;
using CognitiveLoad.Infrastructure.Metrics;

namespace CognitiveLoad.ArchitectureTests.Metrics;

public class RevisitObservationTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Partial_recording_uses_actual_returns_without_claiming_full_coverage».
	/// </summary>
	[Theory]
	[InlineData(0)]
	[InlineData(.1)]
	[InlineData(.205)]
	public void Partial_recording_uses_actual_returns_without_claiming_full_coverage(double coverage)
	{
		var result = RevisitObservation.Evaluate(["screen-v3:A", "screen-v3:A", "screen-v3:B", "screen-v3:A"], true,
			coverage, true);
		Assert.True(result.Eligible);
		Assert.Equal(1d / 3, result.Rate);
		Assert.Equal(3, result.States.Count);
		Assert.Equal("limited", result.CoverageLevel);
	}

	/// <summary>
	/// Перевіряє сценарій «Single_observed_page_has_zero_observed_returns_with_limited_scope».
	/// </summary>
	[Fact]
	public void Single_observed_page_has_zero_observed_returns_with_limited_scope()
	{
		var result = RevisitObservation.Evaluate(["page:recorded"], true, 0);
		Assert.True(result.Eligible);
		Assert.Equal(0, result.Rate);
		Assert.Equal("limited", result.CoverageLevel);
		Assert.Equal("observed-pages", result.Scope);
	}

	/// <summary>
	/// Перевіряє сценарій «Missing_observation_and_task_checkpoints_do_not_become_zero_returns».
	/// </summary>
	[Fact]
	public void Missing_observation_and_task_checkpoints_do_not_become_zero_returns()
	{
		var result = RevisitObservation.Evaluate(["step:1", "", "step:2"], true, 1, true);
		Assert.False(result.Eligible);
		Assert.Null(result.Rate);
		Assert.Empty(result.States);
	}

	/// <summary>
	/// Перевіряє сценарій «Route_only_observation_stays_limited_even_with_continuous_observer_health».
	/// </summary>
	[Fact]
	public void Route_only_observation_stays_limited_even_with_continuous_observer_health()
	{
		Assert.Equal("limited", RevisitObservation.Evaluate(["screen-v3:A"], true, 1, false).CoverageLevel);
		Assert.Equal("standard", RevisitObservation.Evaluate(["screen-v3:A"], true, .9, true).CoverageLevel);
		Assert.Equal("limited", RevisitObservation.Evaluate(["page:recorded"], true, 1, true).CoverageLevel);
		Assert.Equal("standard", RevisitObservation.Evaluate(["known-hosted-state"], false, 0).CoverageLevel);
	}

	/// <summary>
	/// Перевіряє сценарій «Quality_update_preserves_task_result_reference_and_other_measurement_metadata».
	/// </summary>
	[Fact]
	public void Quality_update_preserves_task_result_reference_and_other_measurement_metadata()
	{
		var original = JsonSerializer.Serialize(new { TaskSuccess = true, ReferenceActiveTimeMs = 1234,
			GazeEligibleForAnalysis = true, GazeQualityPolicy = CaptureQuality.PolicyVersion });
		var update = RevisitQualityRefresh.Evaluate(original,
			(long)(MetricQualityFlag.FocusLostDuringTask | MetricQualityFlag.NoLogicalStateVisits),
			["screen-v3:A", "screen-v3:B", "screen-v3:A"], true, .1, true);
		Assert.True(RevisitQualityRefresh.IsCurrent(update.InputsJson));
		Assert.True(((MetricQualityFlag)update.QualityFlags).HasFlag(MetricQualityFlag.PartialScreenObservation));
		Assert.False(((MetricQualityFlag)update.QualityFlags).HasFlag(MetricQualityFlag.IncompleteScreenObservation));
		Assert.False(((MetricQualityFlag)update.QualityFlags).HasFlag(MetricQualityFlag.NoLogicalStateVisits));
		Assert.True(((MetricQualityFlag)update.QualityFlags).HasFlag(MetricQualityFlag.FocusLostDuringTask));
		using var json = JsonDocument.Parse(update.InputsJson);
		Assert.True(json.RootElement.GetProperty("TaskSuccess").GetBoolean());
		Assert.Equal(1234, json.RootElement.GetProperty("ReferenceActiveTimeMs").GetInt32());
		Assert.True(json.RootElement.GetProperty("GazeEligibleForAnalysis").GetBoolean());
		Assert.Equal(.1, json.RootElement.GetProperty("ScreenObservationCoverage").GetDouble());
	}

	#endregion
}
