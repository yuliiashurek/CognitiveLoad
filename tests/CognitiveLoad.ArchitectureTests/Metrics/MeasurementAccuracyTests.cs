using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Domain.Metrics;

namespace CognitiveLoad.ArchitectureTests.Metrics;

public sealed class MeasurementAccuracyTests
{
	private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «One_hz_gaze_produces_an_explicit_coarse_estimate_without_extrapolation».
	/// </summary>
	[Fact]
	public void One_hz_gaze_produces_an_explicit_coarse_estimate_without_extrapolation()
	{
		var gazeSource = Enumerable.Range(0, 10);
		System.ArgumentNullException.ThrowIfNull(gazeSource, "source");
		var gazeItems = new List<GazeMetricSample>();
		foreach (var item in gazeSource)
		{
			var result1 = Start.AddSeconds(item);
			var selectedItem = new GazeMetricSample(result1, true, true, .2, .2);
			gazeItems.Add(selectedItem);
		}

		var gaze = gazeItems.ToArray();
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(12), true, false, new(1, 1, 3000,
			false), [], [], gaze));
		Assert.True(result.QualityFlags.HasFlag(MetricQualityFlag.LowFrequencyGazeEstimate));
		Assert.True(result.QualityFlags.HasFlag(MetricQualityFlag.DiscontinuousGazeData));
		Assert.False(result.QualityFlags.HasFlag(MetricQualityFlag.InsufficientGazeData));
		Assert.Equal(9000, result.QuadrantGazeDwellMeanMs);
		Assert.Equal(Start.AddSeconds(9), Assert.Single(result.GazeDwellIntervals).FinishedAt);
	}

	/// <summary>
	/// Перевіряє сценарій «Coarse_gaze_does_not_bridge_outside_invalid_focus_or_long_gaps».
	/// </summary>
	[Fact]
	public void Coarse_gaze_does_not_bridge_outside_invalid_focus_or_long_gaps()
	{
		var gazeSource2 = Enumerable.Range(0, 15);
		System.ArgumentNullException.ThrowIfNull(gazeSource2, "source");
		var gazeItems2 = new List<GazeMetricSample>();
		foreach (var item2 in gazeSource2)
		{
			var result2 = Start.AddSeconds(item2);
			var selectedItem2 = new GazeMetricSample(result2, true, true, .2, .2);
			gazeItems2.Add(selectedItem2);
		}

		var gaze = gazeItems2.ToArray();
		gaze[3] = gaze[3] with
		{
			IsInsideMeasuredArea = false
		};
		gaze[6] = gaze[6] with
		{
			IsValid = false
		};
		gaze[14] = gaze[14] with
		{
			Timestamp = Start.AddSeconds(20)
		};
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(21), true, false, new(1, 1, 3000,
			false), [new(Start.AddSeconds(9.2),
			"focus-lost"), new(Start.AddSeconds(9.8),
			"focus-restored")], [], gaze));
		Assert.Equal(new double[] { 2000, 1000, 2000, 3000 }, result.GazeDwellIntervals.Select(GetDurationMs));
	}

	/// <summary>
	/// Перевіряє сценарій «Coarse_gaze_does_not_treat_a_quadrant_change_as_observed_residence».
	/// </summary>
	[Fact]
	public void Coarse_gaze_does_not_treat_a_quadrant_change_as_observed_residence()
	{
		var gazeSource3 = Enumerable.Range(0, 10);
		System.ArgumentNullException.ThrowIfNull(gazeSource3, "source");
		var gazeItems3 = new List<GazeMetricSample>();
		foreach (var item3 in gazeSource3)
		{
			var result3 = Start.AddSeconds(item3);
			var selectedItem3 = new GazeMetricSample(result3, true, true, item3 % 2 == 0 ? .2 : .8, .2);
			gazeItems3.Add(selectedItem3);
		}

		var gaze = gazeItems3.ToArray();
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(10), true, false, new(1, 1, 3000,
			false), [], [], gaze));
		Assert.Null(result.QuadrantGazeDwellMeanMs);
		Assert.Empty(result.GazeDwellIntervals);
	}

	/// <summary>
	/// Перевіряє сценарій «Very_sparse_gaze_cannot_create_a_coarse_estimate».
	/// </summary>
	[Fact]
	public void Very_sparse_gaze_cannot_create_a_coarse_estimate()
	{
		var gazeSource4 = Enumerable.Range(0, 10);
		System.ArgumentNullException.ThrowIfNull(gazeSource4, "source");
		var gazeItems4 = new List<GazeMetricSample>();
		foreach (var item4 in gazeSource4)
		{
			var result4 = Start.AddSeconds(item4 * 3);
			var selectedItem4 = new GazeMetricSample(result4, true, true, .2, .2);
			gazeItems4.Add(selectedItem4);
		}

		var gaze = gazeItems4.ToArray();
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(30), true, false, new(1, 1, 3000,
			false), [], [], gaze));
		Assert.Null(result.QuadrantGazeDwellMeanMs);
		Assert.False(result.QualityFlags.HasFlag(MetricQualityFlag.LowFrequencyGazeEstimate));
	}

	/// <summary>
	/// Перевіряє сценарій «Mixed_camera_cadence_keeps_supported_slow_segments_without_using_long_outages».
	/// </summary>
	[Fact]
	public void Mixed_camera_cadence_keeps_supported_slow_segments_without_using_long_outages()
	{
		var gaze = Enumerable.Range(0, 21).Select(SelectValue).Concat(Enumerable.Range(1, 10).Select(SelectValue2))
			.Concat([new GazeMetricSample(Start.AddSeconds(50),
			true, true, .2, .2)]).ToArray();
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(51), true, false, new(1, 1, 3000,
			false), [], [], gaze));
		Assert.True(result.QualityFlags.HasFlag(MetricQualityFlag.LowFrequencyGazeEstimate));
		Assert.Equal(7000, Assert.Single(result.GazeDwellIntervals).DurationMs);
		Assert.Equal(Start.AddSeconds(7), result.GazeDwellIntervals[0].FinishedAt);
		Assert.Equal(7000, result.QuadrantGazeDwellMeanMs);
	}

	/// <summary>
	/// Перевіряє сценарій «Focus_loss_between_camera_frames_breaks_high_rate_dwell».
	/// </summary>
	[Fact]
	public void Focus_loss_between_camera_frames_breaks_high_rate_dwell()
	{
		var gazeSource5 = Enumerable.Range(0, 6);
		System.ArgumentNullException.ThrowIfNull(gazeSource5, "source");
		var gazeItems5 = new List<GazeMetricSample>();
		foreach (var item5 in gazeSource5)
		{
			var result5 = Start.AddMilliseconds(item5 * 100);
			var selectedItem5 = new GazeMetricSample(result5, true, true, .2, .2);
			gazeItems5.Add(selectedItem5);
		}

		var gaze = gazeItems5.ToArray();
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, 1, 3000,
			false), [new(Start.AddMilliseconds(150),
			"focus-lost"), new(Start.AddMilliseconds(175),
			"focus-restored")], [], gaze));
		Assert.Equal(new double[] { 100, 300 }, result.GazeDwellIntervals.Select(GetDurationMs));
		Assert.DoesNotContain(result.GazeDwellIntervals,
			DoesNotContainFocus_loss_between_camera_frames_breaks_high_rate_dwell);
	}

	/// <summary>
	/// Перевіряє сценарій «Duplicate_instants_do_not_create_quadrant_changes_or_inflate_dwell».
	/// </summary>
	[Fact]
	public void Duplicate_instants_do_not_create_quadrant_changes_or_inflate_dwell()
	{
		var gaze = Enumerable.Range(0, 11).SelectMany(SelectValue3).ToArray();
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, 1, 3000,
			false, GazeMinimumStableDurationMs: 0), [], [], gaze));
		var dwell = Assert.Single(result.GazeDwellIntervals);
		Assert.Equal("Q1", dwell.Quadrant);
		Assert.Equal(1000, dwell.DurationMs);
	}

	/// <summary>
	/// Перевіряє сценарій «Typing_resets_inactivity_without_inflating_semantic_actions».
	/// </summary>
	[Fact]
	public void Typing_resets_inactivity_without_inflating_semantic_actions()
	{
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(8), true, false, new(1, 1, 3000,
			false), [new(Start,
			"meaningful-interaction"), new(Start.AddSeconds(2),
			"input-activity"), new(Start.AddSeconds(4),
			"input-activity"), new(Start.AddSeconds(6),
			"input-activity")], [], []));
		Assert.Equal(1, result.MeaningfulActionCount);
		Assert.Equal(0, result.InactivityRatio);
	}

	/// <summary>
	/// Перевіряє сценарій «Unconfirmed_or_abandoned_tasks_do_not_invent_critical_errors».
	/// </summary>
	[Fact]
	public void Unconfirmed_or_abandoned_tasks_do_not_invent_critical_errors()
	{
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(1), false, false, new(1, 1, 3000,
			false), [new(Start,
			"meaningful-interaction")], [], []));
		Assert.Equal(0, result.DerivedCriticalErrorCount);
		Assert.Equal(0, result.WeightedErrorSum);
	}

	/// <summary>
	/// Перевіряє сценарій «Out_of_task_events_and_points_do_not_contaminate_metrics».
	/// </summary>
	[Fact]
	public void Out_of_task_events_and_points_do_not_contaminate_metrics()
	{
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, 1, 3000,
			false), [new(Start.AddSeconds(-1),
			"meaningful-interaction"), new(Start,
			"meaningful-interaction"), new(Start.AddSeconds(2),
			"error", ErrorSeverity: ErrorSeverity.Critical)], [], []));
		Assert.Equal(1, result.MeaningfulActionCount);
		Assert.Equal(0, result.WeightedErrorSum);
	}

	/// <summary>
	/// Перевіряє сценарій «Missing_gaze_frames_never_become_a_long_dwell».
	/// </summary>
	[Fact]
	public void Missing_gaze_frames_never_become_a_long_dwell()
	{
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(10), true, false, new(1, 1, 3000,
			false), [], [], [new(Start,
			true, true, .2, .2), new(Start.AddMilliseconds(100),
			true, true, .2, .2), new(Start.AddSeconds(9),
			true, true, .2, .2), new(Start.AddMilliseconds(9100),
			true, true, .2, .2)]));
		Assert.Equal(2, result.GazeDwellIntervals.Count);
		Assert.All(result.GazeDwellIntervals, AllMissing_gaze_frames_never_become_a_long_dwell);
	}

	/// <summary>
	/// Перевіряє сценарій «Pointer_exit_breaks_path_and_does_not_report_minus_one_hundred_percent».
	/// </summary>
	[Fact]
	public void Pointer_exit_breaks_path_and_does_not_report_minus_one_hundred_percent()
	{
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, 1, 3000,
			false), [new(Start.AddMilliseconds(50),
			"pointer-leave")], [new(Start,
			0, 0, NormalizedX: 0, NormalizedY: 0, ViewportWidth: 100, ViewportHeight: 100),
				new(Start.AddMilliseconds(100),
			100, 100, NormalizedX: 1, NormalizedY: 1, ViewportWidth: 100, ViewportHeight: 100)], []));
		Assert.Equal(0, result.ActualMousePathLength);
		Assert.Null(result.RelativeMousePathLength);
	}

	#endregion


	#region Приватні методи

	private double GetDurationMs(CalculatedInterval x)
	{
		return x.DurationMs;
	}

	private GazeMetricSample SelectValue(int i)
	{
		var result6 = Start.AddMilliseconds(i * 100);
		return new GazeMetricSample(result6, true, true, .2, .2);
	}

	private GazeMetricSample SelectValue2(int i)
	{
		var result7 = Start.AddSeconds(2).AddMilliseconds(i * 500);
		return new GazeMetricSample(result7, true, true, .2, .2);
	}

	private bool DoesNotContainFocus_loss_between_camera_frames_breaks_high_rate_dwell(CalculatedInterval x)
	{
		return x.StartedAt < Start.AddMilliseconds(150) && x.FinishedAt > Start.AddMilliseconds(175);
	}

	private IEnumerable<GazeMetricSample> SelectValue3(int i)
	{
		return new[]
		{
			new GazeMetricSample(Start.AddMilliseconds(i * 100), true, true, .8, .8, i * 2),
			new GazeMetricSample(Start.AddMilliseconds(i * 100), true, true, .2, .2, i * 2 + 1)
		};
	}

	private void AllMissing_gaze_frames_never_become_a_long_dwell(CalculatedInterval x)
	{
		Assert.Equal(100, x.DurationMs);
	}

	#endregion
}
