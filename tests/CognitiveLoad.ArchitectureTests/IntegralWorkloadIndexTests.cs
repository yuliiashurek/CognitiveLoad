using CognitiveLoad.Application.Analytics;
using CognitiveLoad.Application.Models;
using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.ArchitectureTests;

public class IntegralWorkloadIndexTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Matches_all_cached_excel_predictions».
	/// </summary>
	[Fact]
	public void Matches_all_cached_excel_predictions()
	{
		// Збережені значення колонок V та AN з аркуша «Розрахунок» файлу integral-excel-tested.xlsx.
		using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
			"Fixtures", "integral-excel.json")));
		Assert.Equal(114, document.RootElement.GetArrayLength());
		foreach (var item in document.RootElement.EnumerateArray())
		{
			var v = item.GetProperty("values");
			var count = item.GetProperty("count").GetInt32();
			var row = new ExperimentDatasetRow
			{
				TaskCompletionTime = v[0].GetDouble() * 1000,
				WeightedErrorRate = v[1].GetDouble(),
				InteractionOverhead = v[2].GetDouble(),
				InactivityRatio = v[3].GetDouble(),
				RelativeMousePathLength = v[4].GetDouble(),
				RevisitRate = v[5].GetDouble(),
				TaskSuccess = true,
				QuadrantGazeDwellDuration = count == 8 ? v[6].GetDouble() : null,
				ValidGazeSampleCount = count == 8 ? 1 : 0
			};
			var result = IntegralWorkloadIndex.Calculate(row,
				count == 8 ? GazeTrackingPolicy.Required : GazeTrackingPolicy.Disabled, count == 8, true);
			Assert.NotNull(result.Score);
			Assert.True(Math.Abs(result.Score.Value - item.GetProperty("expected").GetDouble()) < 1e-9,
				$"Excel mismatch for {item.GetProperty("code").GetString()}, {count} metrics");
		}
	}

	/// <summary>
	/// Перевіряє сценарій «Matches_independent_python_fit_and_camera_selection».
	/// </summary>
	[Theory]
	[InlineData(GazeTrackingPolicy.Disabled, false, 7, 67.92617662330802)]
	[InlineData(GazeTrackingPolicy.Disabled, true, 7, 67.92617662330802)]
	[InlineData(GazeTrackingPolicy.Optional, false, 7, 67.92617662330802)]
	[InlineData(GazeTrackingPolicy.Optional, true, 8, 61.15368673684779)]
	[InlineData(GazeTrackingPolicy.Required, true, 8, 61.15368673684779)]
	public void Matches_independent_python_fit_and_camera_selection(GazeTrackingPolicy policy, bool calibration,
		int count, double expected)
	{
		var result = IntegralWorkloadIndex.Calculate(Sample(), policy, calibration, true);
		Assert.Equal(count, result.MetricCount);
		Assert.Equal(expected, result.Score!.Value, 9);
		Assert.Equal(expected - 75, result.Difference!.Value, 9);
		Assert.Equal("preliminary", result.Status);
	}

	/// <summary>
	/// Перевіряє сценарій «Required_camera_never_silently_falls_back_to_seven».
	/// </summary>
	[Fact]
	public void Required_camera_never_silently_falls_back_to_seven()
	{
		foreach (var calibrated in new[]
		{
			true,
			false
		}

		)
		{
			var result = IntegralWorkloadIndex.Calculate(Sample(gaze: null), GazeTrackingPolicy.Required, calibrated,
				true);
			Assert.Null(result.Score);
			Assert.Equal(8, result.MetricCount);
			Assert.Equal("missing-gaze", result.Status);
		}
	}

	/// <summary>
	/// Перевіряє сценарій «Gaze_changes_eight_metric_score_but_not_disabled_camera_score».
	/// </summary>
	[Fact]
	public void Gaze_changes_eight_metric_score_but_not_disabled_camera_score()
	{
		var a = Sample(gaze: 400);
		var b = Sample(gaze: 1400);
		Assert.NotEqual(IntegralWorkloadIndex.Calculate(a, GazeTrackingPolicy.Optional, true, true).Score,
			IntegralWorkloadIndex.Calculate(b,
			GazeTrackingPolicy.Optional, true, true).Score);
		Assert.Equal(IntegralWorkloadIndex.Calculate(a, GazeTrackingPolicy.Disabled, true, true).Score,
			IntegralWorkloadIndex.Calculate(b,
			GazeTrackingPolicy.Disabled, true, true).Score);
	}

	/// <summary>
	/// Перевіряє сценарій «Tlx_is_only_used_for_difference_and_never_as_prediction_input».
	/// </summary>
	[Fact]
	public void Tlx_is_only_used_for_difference_and_never_as_prediction_input()
	{
		var a = IntegralWorkloadIndex.Calculate(Sample(tlx: 10), GazeTrackingPolicy.Disabled, false, true);
		var b = IntegralWorkloadIndex.Calculate(Sample(tlx: null), GazeTrackingPolicy.Disabled, false, true);
		Assert.Equal(a.Score, b.Score);
		Assert.Null(b.Difference);
		Assert.Equal(a.Score - 10, a.Difference);
	}

	/// <summary>
	/// Перевіряє сценарій «Missing_reference_incomplete_and_technical_failure_do_not_become_zero_scores».
	/// </summary>
	[Fact]
	public void Missing_reference_incomplete_and_technical_failure_do_not_become_zero_scores()
	{
		Assert.Equal("missing-metrics", IntegralWorkloadIndex.Calculate(Sample(mouse: null),
			GazeTrackingPolicy.Disabled, false, true).Status);
		Assert.Null(IntegralWorkloadIndex.Calculate(Sample(technical: true), GazeTrackingPolicy.Disabled, false,
			true).Score);
		Assert.Null(IntegralWorkloadIndex.Calculate(Sample(), GazeTrackingPolicy.Disabled, false, false).Score);
		Assert.Null(IntegralWorkloadIndex.Calculate(Sample(mouse: double.NaN), GazeTrackingPolicy.Disabled, false,
			true).Score);
	}

	/// <summary>
	/// Перевіряє сценарій «Mouse_path_shorter_than_reference_is_a_valid_relative_excess».
	/// </summary>
	[Fact]
	public void Mouse_path_shorter_than_reference_is_a_valid_relative_excess()
	{
		Assert.NotNull(IntegralWorkloadIndex.Calculate(Sample(mouse: -.5), GazeTrackingPolicy.Disabled, false, true)
			.Score);
		Assert.Null(IntegralWorkloadIndex.Calculate(Sample(mouse: -1.1), GazeTrackingPolicy.Disabled, false, true)
			.Score);
	}

	/// <summary>
	/// Перевіряє сценарій «Failure_coefficient_is_explicitly_unestimated».
	/// </summary>
	[Fact]
	public void Failure_coefficient_is_explicitly_unestimated()
	{
		var result = IntegralWorkloadIndex.Calculate(Sample(success: false), GazeTrackingPolicy.Disabled, false, true);
		Assert.Contains("Вплив неуспіху не оцінений", result.Note);
	}

	#endregion


	#region Приватні методи

	private static ExperimentDatasetRow Sample(double? gaze = 1221.7222222222222, double? mouse = 4.864854350217069,
		double? tlx = 75, bool technical = false, bool success = true)
	{
		return new()
		{
			TaskCompletionTime = 623010.737,
			WeightedErrorRate = .012987012987012988,
			InteractionOverhead = 1.4838709677419355,
			InactivityRatio = .2706336167044261,
			RelativeMousePathLength = mouse,
			RevisitRate = 0,
			TaskSuccess = success,
			QuadrantGazeDwellDuration = gaze,
			ValidGazeSampleCount = 288,
			RawNasaTlxScore = tlx,
			TechnicalFailure = technical,
			GazeEligibleForAnalysis = false,
			RevisitEligibleForAnalysis = false
		};
	}

	#endregion
}
