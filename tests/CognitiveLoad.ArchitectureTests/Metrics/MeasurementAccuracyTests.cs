using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Domain.Metrics;

namespace CognitiveLoad.ArchitectureTests.Metrics;

public sealed class MeasurementAccuracyTests
{
	private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
	[Fact]
	public void One_hz_gaze_produces_an_explicit_coarse_estimate_without_extrapolation()
	{
		var gaze = Enumerable.Range(0, 10).Select(i => new GazeMetricSample(Start.AddSeconds(i), true, true, .2, .2)).ToArray();
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(12), true, false,
			new(1, 1, 3000, false), [], [], gaze));
		Assert.True(result.QualityFlags.HasFlag(MetricQualityFlag.LowFrequencyGazeEstimate));
		Assert.True(result.QualityFlags.HasFlag(MetricQualityFlag.DiscontinuousGazeData));
		Assert.False(result.QualityFlags.HasFlag(MetricQualityFlag.InsufficientGazeData));
		Assert.Equal(9000, result.QuadrantGazeDwellMeanMs);
		Assert.Equal(Start.AddSeconds(9), Assert.Single(result.GazeDwellIntervals).FinishedAt);
	}

	[Fact]
	public void Coarse_gaze_does_not_bridge_outside_invalid_focus_or_long_gaps()
	{
		var gaze = Enumerable.Range(0, 15).Select(i => new GazeMetricSample(Start.AddSeconds(i), true, true, .2, .2)).ToArray();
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
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(21), true, false,
			new(1, 1, 3000, false), [new(Start.AddSeconds(9.2), "focus-lost"), new(Start.AddSeconds(9.8), "focus-restored")], [], gaze));
		Assert.Equal(new double[] { 2000, 1000, 2000, 3000 }, result.GazeDwellIntervals.Select(x => x.DurationMs));
	}

	[Fact]
	public void Coarse_gaze_does_not_treat_a_quadrant_change_as_observed_residence()
	{
		var gaze = Enumerable.Range(0, 10).Select(i => new GazeMetricSample(Start.AddSeconds(i), true, true, i % 2 == 0 ? .2 : .8, .2)).ToArray();
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(10), true, false,
			new(1, 1, 3000, false), [], [], gaze));
		Assert.Null(result.QuadrantGazeDwellMeanMs);
		Assert.Empty(result.GazeDwellIntervals);
	}

	[Fact]
	public void Very_sparse_gaze_cannot_create_a_coarse_estimate()
	{
		var gaze = Enumerable.Range(0, 10).Select(
			i => new GazeMetricSample(Start.AddSeconds(i * 3), true, true, .2, .2)).ToArray();
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(30), true, false,
			new(1, 1, 3000, false), [], [], gaze));
		Assert.Null(result.QuadrantGazeDwellMeanMs);
		Assert.False(result.QualityFlags.HasFlag(MetricQualityFlag.LowFrequencyGazeEstimate));
	}

	[Fact]
	public void Mixed_camera_cadence_keeps_supported_slow_segments_without_using_long_outages()
	{
		var gaze = Enumerable.Range(0, 21)
			.Select(i => new GazeMetricSample(Start.AddMilliseconds(i * 100), true, true, .2, .2))
			.Concat(Enumerable.Range(1, 10)
				.Select(i => new GazeMetricSample(Start.AddSeconds(2).AddMilliseconds(i * 500), true, true, .2, .2)))
			.Concat([new GazeMetricSample(Start.AddSeconds(50), true, true, .2, .2)])
			.ToArray();
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(51), true, false,
			new(1, 1, 3000, false), [], [], gaze));
		Assert.True(result.QualityFlags.HasFlag(MetricQualityFlag.LowFrequencyGazeEstimate));
		Assert.Equal(7000, Assert.Single(result.GazeDwellIntervals).DurationMs);
		Assert.Equal(Start.AddSeconds(7), result.GazeDwellIntervals[0].FinishedAt);
		Assert.Equal(7000, result.QuadrantGazeDwellMeanMs);
	}

	[Fact]
	public void Focus_loss_between_camera_frames_breaks_high_rate_dwell()
	{
		var gaze = Enumerable.Range(0, 6)
			.Select(i => new GazeMetricSample(Start.AddMilliseconds(i * 100), true, true, .2, .2)).ToArray();
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(1), true, false,
			new(1, 1, 3000, false), [new(Start.AddMilliseconds(150), "focus-lost"),
				new(Start.AddMilliseconds(175), "focus-restored")], [], gaze));
		Assert.Equal(new double[] { 100, 300 }, result.GazeDwellIntervals.Select(x => x.DurationMs));
		Assert.DoesNotContain(result.GazeDwellIntervals,
			x => x.StartedAt < Start.AddMilliseconds(150) && x.FinishedAt > Start.AddMilliseconds(175));
	}

	[Fact]
	public void Duplicate_instants_do_not_create_quadrant_changes_or_inflate_dwell()
	{
		var gaze = Enumerable.Range(0, 11).SelectMany(i => new[]
		{
			new GazeMetricSample(Start.AddMilliseconds(i * 100), true, true, .8, .8, i * 2),
			new GazeMetricSample(Start.AddMilliseconds(i * 100), true, true, .2, .2, i * 2 + 1)
		}).ToArray();
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(1), true, false,
			new(1, 1, 3000, false, GazeMinimumStableDurationMs: 0), [], [], gaze));
		var dwell = Assert.Single(result.GazeDwellIntervals);
		Assert.Equal("Q1", dwell.Quadrant);
		Assert.Equal(1000, dwell.DurationMs);
	}

	[Fact]
	public void Typing_resets_inactivity_without_inflating_semantic_actions()
	{
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(8), true, false,
			new(1, 1, 3000, false), [new(Start, "meaningful-interaction"), new(Start.AddSeconds(2), "input-activity"),
				new(Start.AddSeconds(4), "input-activity"), new(Start.AddSeconds(6), "input-activity")], [], []));
		Assert.Equal(1, result.MeaningfulActionCount);
		Assert.Equal(0, result.InactivityRatio);
	}
	[Fact]
	public void Unconfirmed_or_abandoned_tasks_do_not_invent_critical_errors()
	{
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(1), false, false,
			new(1, 1, 3000, false), [new(Start, "meaningful-interaction")], [], []));
		Assert.Equal(0, result.DerivedCriticalErrorCount);
		Assert.Equal(0, result.WeightedErrorSum);
	}
	[Fact]
	public void Out_of_task_events_and_points_do_not_contaminate_metrics()
	{
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(1), true, false,
			new(1, 1, 3000, false), [new(Start.AddSeconds(-1), "meaningful-interaction"), new(Start, "meaningful-interaction"),
				new(Start.AddSeconds(2), "error", ErrorSeverity: ErrorSeverity.Critical)], [], []));
		Assert.Equal(1, result.MeaningfulActionCount);
		Assert.Equal(0, result.WeightedErrorSum);
	}
	[Fact]
	public void Missing_gaze_frames_never_become_a_long_dwell()
	{
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(10), true, false,
			new(1, 1, 3000, false), [], [],
			[new(Start, true, true, .2, .2), new(Start.AddMilliseconds(100), true, true, .2, .2),
				new(Start.AddSeconds(9), true, true, .2, .2), new(Start.AddMilliseconds(9100), true, true, .2, .2)]));
		Assert.Equal(2, result.GazeDwellIntervals.Count);
		Assert.All(result.GazeDwellIntervals, x => Assert.Equal(100, x.DurationMs));
	}
	[Fact]
	public void Pointer_exit_breaks_path_and_does_not_report_minus_one_hundred_percent()
	{
		var result = new MetricCalculator().Calculate(new(Start, Start.AddSeconds(1), true, false,
			new(1, 1, 3000, false), [new(Start.AddMilliseconds(50), "pointer-leave")],
			[new(Start, 0, 0, NormalizedX: 0, NormalizedY: 0, ViewportWidth: 100, ViewportHeight: 100),
			 new(Start.AddMilliseconds(100), 100, 100, NormalizedX: 1, NormalizedY: 1, ViewportWidth: 100,
				 ViewportHeight: 100)], []));
		Assert.Equal(0, result.ActualMousePathLength);
		Assert.Null(result.RelativeMousePathLength);
	}
}
