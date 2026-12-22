using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Metrics;

namespace CognitiveLoad.ArchitectureTests.Metrics;

public class MetricCalculatorTests
{
	private readonly MetricCalculator _calculator = new();
	private static readonly DateTimeOffset Start = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Reference_runs_do_not_require_a_previous_reference_or_gaze_but_keep_real_focus_warnings».
	/// </summary>
	[Fact]
	public void Reference_runs_do_not_require_a_previous_reference_or_gaze_but_keep_real_focus_warnings()
	{
		var start = DateTimeOffset.UtcNow;
		var result = new MetricCalculator().Calculate(new(start, start.AddSeconds(3), true, false, new(null, null, 3000,
			false), [new(start,
			"state-changed", "step:1"), new(start.AddSeconds(1),
			"meaningful-interaction"), new(start.AddSeconds(2),
			"focus-lost")], [], [], CompareWithReference: false, ExpectGaze: false));
		Assert.False(result.QualityFlags.HasFlag(MetricQualityFlag.MissingOrInvalidReferenceActionCount));
		Assert.False(result.QualityFlags.HasFlag(MetricQualityFlag.MissingOrInvalidReferenceMousePathLength));
		Assert.False(result.QualityFlags.HasFlag(MetricQualityFlag.InsufficientGazeData));
		Assert.True(result.QualityFlags.HasFlag(MetricQualityFlag.FocusLostDuringTask));
		Assert.Null(result.InteractionOverhead);
		Assert.Null(result.RelativeMousePathLength);
	}

	/// <summary>
	/// Перевіряє сценарій «Exact_methodology_formulas_are_used».
	/// </summary>
	[Fact]
	public void Exact_methodology_formulas_are_used()
	{
		var timeline = new List<MetricTimelineEvent>
		{
			new(Start, "state-changed", "A"),
			new(Start.AddSeconds(1), "meaningful-interaction"),
			new(Start.AddSeconds(2), "error", "A", ErrorSeverity.Minor),
			new(Start.AddSeconds(3), "meaningful-interaction"),
			new(Start.AddSeconds(4), "error", "B", ErrorSeverity.Major),
			new(Start.AddSeconds(5), "state-changed", "B"),
			new(Start.AddSeconds(6), "state-changed", "C"),
			new(Start.AddSeconds(7), "state-changed", "B"),
			new(Start.AddSeconds(8), "state-changed", "A")
		};
		timeline.AddRange(Enumerable.Range(0, 8).Select(SelectValue));
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(45), true, false, new(6, .8, 3000, false),
			timeline, [Mouse(Start,
			0, 0, 0, 0), Mouse(Start.AddSeconds(1),
			3, 4, .3, .4), Mouse(Start.AddSeconds(2),
			6, 8, .6, .8)], []));
		Assert.Equal(45_000, result.TaskCompletionTimeMs);
		Assert.Equal(0.3, result.WeightedErrorRate!.Value, 10);
		Assert.Equal(0.4, result.RevisitRate!.Value, 10);
		Assert.Equal(2d / 3d, result.InteractionOverhead!.Value, 10);
		Assert.Equal(10, result.ActualMousePathLength, 10);
		Assert.Equal(0.25, result.RelativeMousePathLength!.Value, 10);
		Assert.Equal(1, result.ActualMousePathLengthNormalized!.Value, 10);
	}

	/// <summary>
	/// Перевіряє сценарій «Task_completion_rate_is_an_aggregate_metric».
	/// </summary>
	[Fact]
	public void Task_completion_rate_is_an_aggregate_metric()
	{
		Assert.Equal(0.8,
			_calculator.TaskCompletionRate([true, true, true, true, true, true, true, true, false, false ]));
	}

	/// <summary>
	/// Перевіряє сценарій «Inactivity_uses_only_the_part_of_each_gap_strictly_above_threshold».
	/// </summary>
	[Fact]
	public void Inactivity_uses_only_the_part_of_each_gap_strictly_above_threshold()
	{
		var exactly = CalculateWithActions(40, 3);
		Assert.DoesNotContain(exactly.InactivityIntervals,
			DoesNotContainInactivity_uses_only_the_part_of_each_gap_strictly_above_threshold);
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(40), true, false, new(1, 1, 3000, false),
			[new(Start.AddSeconds(5),
			"meaningful-interaction"), new(Start.AddSeconds(8.5),
			"meaningful-interaction")], [], []));
		Assert.Contains(result.InactivityIntervals,
			ContainsInactivity_uses_only_the_part_of_each_gap_strictly_above_threshold);
	}

	/// <summary>
	/// Перевіряє сценарій «Inactivity_gap_boundary_cases_count_only_threshold_excess».
	/// </summary>
	[Theory]
	[InlineData(1500, 0)]
	[InlineData(2000, 0)]
	[InlineData(2200, 200)]
	[InlineData(5000, 3000)]
	public void Inactivity_gap_boundary_cases_count_only_threshold_excess(int gapMs, int expectedMs)
	{
		var result = _calculator.Calculate(new(Start, Start.AddMilliseconds(gapMs), true, false, new(1, 1, 2000, false),
			[], [], []));
		Assert.Equal(expectedMs, result.InactivityIntervals.Where(GetIncludedInMetric).Sum(GetDurationMs));
		Assert.Equal(gapMs == 0 ? null : (double)expectedMs / gapMs, result.InactivityRatio);
	}

	/// <summary>
	/// Перевіряє сценарій «Gaze_dwell_mean_uses_stabilized_continuous_quadrant_intervals».
	/// </summary>
	[Fact]
	public void Gaze_dwell_mean_uses_stabilized_continuous_quadrant_intervals()
	{
		var gaze = new List<GazeMetricSample>();
		AddDwell(gaze, Start, 1, .2, .2);
		AddDwell(gaze, Start.AddSeconds(1), 2, .8, .2);
		AddDwell(gaze, Start.AddSeconds(3), 3, .2, .8);
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(6), true, false, new(1, 1, 3000, false,
			GazeMinimumStableDurationMs: 0), [], [], gaze));
		Assert.Equal(2000, result.QuadrantGazeDwellMeanMs!.Value, 6);
	}

	/// <summary>
	/// Перевіряє сценарій «Division_by_zero_returns_null_and_quality_flags».
	/// </summary>
	[Fact]
	public void Division_by_zero_returns_null_and_quality_flags()
	{
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(1), false, false, new(0, null, 3000, false), [],
			[], []));
		Assert.Null(result.WeightedErrorRate);
		Assert.Null(result.RevisitRate);
		Assert.Null(result.InteractionOverhead);
		Assert.Null(result.RelativeMousePathLength);
		Assert.Null(result.QuadrantGazeDwellMeanMs);
		Assert.True(result.QualityFlags.HasFlag(MetricQualityFlag.ZeroMeaningfulActions));
		Assert.True(result.QualityFlags.HasFlag(MetricQualityFlag.MissingOrInvalidReferenceActionCount));
		Assert.True(result.QualityFlags.HasFlag(MetricQualityFlag.MissingOrInvalidReferenceMousePathLength));
		Assert.True(result.QualityFlags.HasFlag(MetricQualityFlag.InsufficientGazeData));
	}

	/// <summary>
	/// Перевіряє сценарій «Focus_is_reported_but_not_subtracted_from_elapsed_time».
	/// </summary>
	[Fact]
	public void Focus_is_reported_but_not_subtracted_from_elapsed_time()
	{
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(60), true, false, new(1, 1, 3000, false),
			[new(Start.AddSeconds(20),
			"focus-lost"), new(Start.AddSeconds(30),
			"focus-restored")], [], []));
		Assert.Equal(60_000, result.TaskCompletionTimeMs);
		Assert.Equal(10_000, Assert.Single(result.FocusIntervals).DurationMs);
		Assert.True(result.QualityFlags.HasFlag(MetricQualityFlag.FocusLostDuringTask));
	}

	/// <summary>
	/// Перевіряє сценарій «Actions_below_reference_remain_negative_and_are_flagged».
	/// </summary>
	[Fact]
	public void Actions_below_reference_remain_negative_and_are_flagged()
	{
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(6, 1, 3000, false),
			[new(Start,
			"meaningful-interaction")], [], []));
		Assert.Equal(-5d / 6d, result.InteractionOverhead);
		Assert.True(result.QualityFlags.HasFlag(MetricQualityFlag.ActualActionsBelowReference));
	}

	/// <summary>
	/// Перевіряє сценарій «Interaction_overhead_is_point_five_for_nine_actions_against_six_reference_actions».
	/// </summary>
	[Fact]
	public void Interaction_overhead_is_point_five_for_nine_actions_against_six_reference_actions()
	{
		var timelineSource = Enumerable.Range(0, 9);
		System.ArgumentNullException.ThrowIfNull(timelineSource, "source");
		var timelineItems = new List<MetricTimelineEvent>();
		foreach (var item in timelineSource)
		{
			var result1 = Start.AddMilliseconds(item);
			var selectedItem = new MetricTimelineEvent(result1, "meaningful-interaction");
			timelineItems.Add(selectedItem);
		}

		var timeline = timelineItems.ToArray();
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(6, 1, 3000, false),
			timeline, [], []));
		Assert.Equal(0.5, result.InteractionOverhead!.Value, 10);
	}

	/// <summary>
	/// Перевіряє сценарій «Inactivity_ratio_sums_threshold_excess_across_multiple_gaps».
	/// </summary>
	[Fact]
	public void Inactivity_ratio_sums_threshold_excess_across_multiple_gaps()
	{
		var actionSeconds = new[]
		{
			2.2d,
			7.2d
		};
		var timelineSource2 = actionSeconds;
		System.ArgumentNullException.ThrowIfNull(timelineSource2, "source");
		var timelineItems2 = new List<MetricTimelineEvent>();
		foreach (var item2 in timelineSource2)
		{
			var result2 = Start.AddSeconds(item2);
			var selectedItem2 = new MetricTimelineEvent(result2, "meaningful-interaction");
			timelineItems2.Add(selectedItem2);
		}

		var timeline = timelineItems2.ToArray();
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(10), true, false, new(1, 1, 2000, false),
			timeline, [], []));
		Assert.Equal(4000, result.InactivityIntervals.Where(GetIncludedInMetric).Sum(GetDurationMs), 6);
		Assert.Equal(0.4, result.InactivityRatio!.Value, 10);
	}

	/// <summary>
	/// Перевіряє сценарій «Technical_delay_is_preserved_but_never_included_in_idle_time».
	/// </summary>
	[Fact]
	public void Technical_delay_is_preserved_but_never_included_in_idle_time()
	{
		var timeline = new[]
		{
			new MetricTimelineEvent(Start.AddSeconds(2), "technical-delay-start"),
			new MetricTimelineEvent(Start.AddSeconds(6), "technical-delay-end"),
			new MetricTimelineEvent(Start.AddSeconds(10), "meaningful-interaction")
		};
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(10), true, false, new(1, 1, 3000, false),
			timeline, [], []));
		var technical = Assert.Single(result.InactivityIntervals,
			SingleTechnical_delay_is_preserved_but_never_included_in_idle_time);
		Assert.Equal(3000, technical.DurationMs);
		Assert.False(technical.IncludedInMetric);
		Assert.Equal(4000, result.InactivityIntervals.Where(GetIncludedInMetric).Sum(GetDurationMs));
	}

	/// <summary>
	/// Перевіряє сценарій «Focus_loss_keeps_existing_inclusion_rule_after_threshold_is_removed».
	/// </summary>
	[Theory]
	[InlineData(false, 3000)]
	[InlineData(true, 7000)]
	public void Focus_loss_keeps_existing_inclusion_rule_after_threshold_is_removed(bool includeOutOfApp,
		int expectedIncludedMs)
	{
		var timeline = new[]
		{
			new MetricTimelineEvent(Start.AddSeconds(4), "focus-lost"),
			new MetricTimelineEvent(Start.AddSeconds(8), "focus-restored")
		};
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(10), true, false, new(1, 1, 3000,
			includeOutOfApp), timeline, [], []));
		Assert.Equal(expectedIncludedMs, result.InactivityIntervals.Where(GetIncludedInMetric).Sum(GetDurationMs));
	}

	/// <summary>
	/// Перевіряє сценарій «Focus_loss_without_restore_closes_at_task_end_and_interrupts_gaze_dwell».
	/// </summary>
	[Fact]
	public void Focus_loss_without_restore_closes_at_task_end_and_interrupts_gaze_dwell()
	{
		var gaze = new List<GazeMetricSample>();
		AddDwell(gaze, Start, 1, .2, .2);
		gaze.Add(new(Start.AddSeconds(3), true, true, .2, .2));
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(4), true, false, new(1, 1, 3000, false,
			GazeMinimumStableDurationMs: 0), [new(Start.AddSeconds(2),
			"focus-lost")], [], gaze));
		Assert.Equal(2000, Assert.Single(result.FocusIntervals).DurationMs);
		Assert.Equal(1000, Assert.Single(result.GazeDwellIntervals).DurationMs);
	}

	/// <summary>
	/// Перевіряє сценарій «Invalid_duration_returns_null_and_flag_while_extreme_valid_durations_are_not_clamped».
	/// </summary>
	[Fact]
	public void Invalid_duration_returns_null_and_flag_while_extreme_valid_durations_are_not_clamped()
	{
		var invalid = _calculator.Calculate(new(Start, Start.AddTicks(-1), false, false, new(1, 1, 3000, false), [], [],
			[]));
		var longTask = _calculator.Calculate(new(Start, Start.AddDays(30), true, false, new(1, 1, 3000, false), [], [],
			[]));
		Assert.Null(invalid.TaskCompletionTimeMs);
		Assert.True(invalid.QualityFlags.HasFlag(MetricQualityFlag.InvalidDuration));
		Assert.Equal(TimeSpan.FromDays(30).TotalMilliseconds, longTask.TaskCompletionTimeMs);
	}

	/// <summary>
	/// Перевіряє сценарій «Zero_or_invalid_task_duration_never_produces_an_inactivity_ratio».
	/// </summary>
	[Fact]
	public void Zero_or_invalid_task_duration_never_produces_an_inactivity_ratio()
	{
		var zero = _calculator.Calculate(new(Start, Start, true, false, new(1, 1, 2000, false), [], [], []));
		var invalid = _calculator.Calculate(new(Start, Start.AddTicks(-1), true, false, new(1, 1, 2000, false), [], [],
			[]));
		Assert.Null(zero.InactivityRatio);
		Assert.Empty(zero.InactivityIntervals);
		Assert.Null(invalid.InactivityRatio);
		Assert.True(invalid.QualityFlags.HasFlag(MetricQualityFlag.InvalidDuration));
	}

	/// <summary>
	/// Перевіряє сценарій «Invalid_and_outside_gaze_samples_do_not_create_dwell_intervals».
	/// </summary>
	[Fact]
	public void Invalid_and_outside_gaze_samples_do_not_create_dwell_intervals()
	{
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, 1, 3000, false), [],
			[], [new(Start,
			false, false, null, null), new(Start.AddMilliseconds(100),
			true, false, null, null)]));
		Assert.Empty(result.GazeDwellIntervals);
		Assert.Equal(1, result.InvalidGazeSamples);
		Assert.Equal(1, result.OutsideMeasuredAreaGazeSamples);
	}

	/// <summary>
	/// Перевіряє сценарій «Technical_failure_is_flagged_separately_from_task_success».
	/// </summary>
	[Fact]
	public void Technical_failure_is_flagged_separately_from_task_success()
	{
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(1), false, true, new(1, 1, 3000, false), [], [],
			[]));
		Assert.False(result.TaskSuccess);
		Assert.True(result.QualityFlags.HasFlag(MetricQualityFlag.TechnicalFailure));
	}

	/// <summary>
	/// Перевіряє сценарій «Scroll_without_a_pointer_sample_cannot_change_mouse_path».
	/// </summary>
	[Fact]
	public void Scroll_without_a_pointer_sample_cannot_change_mouse_path()
	{
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, 10, 3000, false),
			[new(Start.AddMilliseconds(500),
			"scroll")], [Mouse(Start,
			12, 34, .12, .34), Mouse(Start.AddSeconds(1),
			12, 34, .12, .34)], []));
		Assert.Equal(0, result.ActualMousePathLength);
		Assert.Equal(-1, result.RelativeMousePathLength);
	}

	/// <summary>
	/// Перевіряє сценарій «Missing_pointer_samples_do_not_report_a_false_negative_relative_path».
	/// </summary>
	[Fact]
	public void Missing_pointer_samples_do_not_report_a_false_negative_relative_path()
	{
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, 10, 3000, false), [], [],
			[]));
		Assert.Null(result.RelativeMousePathLength);
		Assert.True(result.QualityFlags.HasFlag(MetricQualityFlag.InsufficientMouseData));
	}

	/// <summary>
	/// Перевіряє сценарій «No_inactivity_is_reported_when_every_gap_is_at_or_below_threshold».
	/// </summary>
	[Fact]
	public void No_inactivity_is_reported_when_every_gap_is_at_or_below_threshold()
	{
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(6), true, false, new(1, 1, 3000, false),
			[new(Start.AddSeconds(3),
			"meaningful-interaction")], [], []));
		Assert.Empty(result.InactivityIntervals);
		Assert.Equal(0, result.InactivityRatio);
	}

	/// <summary>
	/// Перевіряє сценарій «Each_measured_quadrant_produces_its_named_dwell».
	/// </summary>
	[Theory]
	[InlineData(0.2, 0.2, "Q1")]
	[InlineData(0.8, 0.2, "Q2")]
	[InlineData(0.2, 0.8, "Q3")]
	[InlineData(0.8, 0.8, "Q4")]
	public void Each_measured_quadrant_produces_its_named_dwell(double x, double y, string quadrant)
	{
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, 1, 3000, false,
			GazeMinimumStableDurationMs: 0), [], [], [new(Start,
			true, true, x, y), new(Start.AddMilliseconds(100),
			true, true, x, y)]));
		Assert.Equal(quadrant, Assert.Single(result.GazeDwellIntervals).Quadrant);
	}

	/// <summary>
	/// Перевіряє сценарій «Border_noise_does_not_create_rapid_false_quadrant_changes».
	/// </summary>
	[Fact]
	public void Border_noise_does_not_create_rapid_false_quadrant_changes()
	{
		var gaze = new[]
		{
			new GazeMetricSample(Start, true, true, .48, .2),
			new GazeMetricSample(Start.AddMilliseconds(100), true, true, .52, .2),
			new GazeMetricSample(Start.AddMilliseconds(200), true, true, .49, .2),
			new GazeMetricSample(Start.AddMilliseconds(300), true, true, .51, .2),
			new GazeMetricSample(Start.AddMilliseconds(400), true, true, .48, .2)
		};
		var result = _calculator.Calculate(new(Start, Start.AddMilliseconds(400), true, false, new(1, 1, 3000, false,
			GazeBoundaryHysteresis: .03, GazeMinimumStableDurationMs: 150), [], [], gaze));
		var dwell = Assert.Single(result.GazeDwellIntervals);
		Assert.Equal("Q1", dwell.Quadrant);
		Assert.Equal(400, dwell.DurationMs);
	}

	/// <summary>
	/// Перевіряє сценарій «Multiple_revisits_and_one_state_use_exact_visit_formula».
	/// </summary>
	[Fact]
	public void Multiple_revisits_and_one_state_use_exact_visit_formula()
	{
		var one = CalculateStates("A");
		var repeated = CalculateStates("A", "B", "A", "B", "A");
		Assert.Equal(0, one.RevisitRate);
		Assert.Equal(3d / 5d, repeated.RevisitRate);
	}

	/// <summary>
	/// Перевіряє сценарій «Pointer_path_breaks_at_viewport_change».
	/// </summary>
	[Fact]
	public void Pointer_path_breaks_at_viewport_change()
	{
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(2), true, false, new(1, .5, 3000, false),
			[new(Start.AddMilliseconds(500),
			"scroll"), new(Start.AddMilliseconds(750),
			"viewport-change")], [Mouse(Start,
			0, 0, 0, 0), Mouse(Start.AddSeconds(1),
			3, 4, .3, .4)], []));
		Assert.Equal(0, result.ActualMousePathLength);
		Assert.True(result.QualityFlags.HasFlag(MetricQualityFlag.DiscontinuousMouseData));
		Assert.Null(result.RelativeMousePathLength);
	}

	/// <summary>
	/// Перевіряє сценарій «Very_short_and_very_long_valid_tasks_keep_actual_elapsed_time».
	/// </summary>
	[Theory]
	[InlineData(1)]
	[InlineData(86_400_000)]
	public void Very_short_and_very_long_valid_tasks_keep_actual_elapsed_time(double durationMs)
	{
		var result = _calculator.Calculate(new(Start, Start.AddMilliseconds(durationMs), true, false, new(1, 1, 3000,
			false), [], [], []));
		Assert.Equal(durationMs, result.TaskCompletionTimeMs);
	}

	/// <summary>
	/// Перевіряє сценарій «Error_severity_uses_the_protocol_weight».
	/// </summary>
	[Theory]
	[InlineData(null, 0)]
	[InlineData(ErrorSeverity.Minor, 1)]
	[InlineData(ErrorSeverity.Major, 2)]
	[InlineData(ErrorSeverity.Critical, 3)]
	public void Error_severity_uses_the_protocol_weight(ErrorSeverity? severity, int expectedWeight)
	{
		var timeline = new List<MetricTimelineEvent>
		{
			new(Start, "meaningful-interaction")
		};
		if (severity.HasValue)
		{
			timeline.Add(new(Start.AddMilliseconds(1), "error", ErrorSeverity: severity));
		}

		var result = _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, 1, 3000, false),
			timeline, [], []));
		Assert.Equal(expectedWeight, result.WeightedErrorSum);
		Assert.Equal(expectedWeight, result.WeightedErrorRate);
	}

	/// <summary>
	/// Перевіряє сценарій «Completion_rate_supports_all_none_partial_and_empty_sets».
	/// </summary>
	[Fact]
	public void Completion_rate_supports_all_none_partial_and_empty_sets()
	{
		Assert.Equal(1, _calculator.TaskCompletionRate([true, true ]));
		Assert.Equal(0, _calculator.TaskCompletionRate([false, false ]));
		Assert.Equal(0.5, _calculator.TaskCompletionRate([true, false ]));
		Assert.Null(_calculator.TaskCompletionRate([]));
	}

	/// <summary>
	/// Перевіряє сценарій «One_revisit_uses_total_and_unique_visits».
	/// </summary>
	[Fact]
	public void One_revisit_uses_total_and_unique_visits()
	{
		var result = CalculateStates("A", "B", "C", "B");
		Assert.Equal(0.25, result.RevisitRate);
	}

	/// <summary>
	/// Перевіряє сценарій «Interaction_overhead_preserves_equal_greater_and_lower_results».
	/// </summary>
	[Theory]
	[InlineData(6, 0)]
	[InlineData(9, 0.5)]
	[InlineData(3, -0.5)]
	public void Interaction_overhead_preserves_equal_greater_and_lower_results(int actual, double expected)
	{
		var timelineSource3 = Enumerable.Range(0, actual);
		System.ArgumentNullException.ThrowIfNull(timelineSource3, "source");
		var timelineItems3 = new List<MetricTimelineEvent>();
		foreach (var item3 in timelineSource3)
		{
			var result3 = Start.AddMilliseconds(item3);
			var selectedItem3 = new MetricTimelineEvent(result3, "meaningful-interaction");
			timelineItems3.Add(selectedItem3);
		}

		var timeline = timelineItems3.ToArray();
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(6, 1, 3000, false),
			timeline, [], []));
		Assert.Equal(expected, result.InteractionOverhead);
	}

	/// <summary>
	/// Перевіряє сценарій «Multiple_inactivity_excess_intervals_are_preserved_individually».
	/// </summary>
	[Fact]
	public void Multiple_inactivity_excess_intervals_are_preserved_individually()
	{
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(12), true, false, new(1, 1, 3000, false),
			[new(Start.AddSeconds(4),
			"meaningful-interaction"), new(Start.AddSeconds(8),
			"meaningful-interaction")], [], []));
		Assert.Equal(3, result.InactivityIntervals.Count);
		Assert.All(result.InactivityIntervals, AllMultiple_inactivity_excess_intervals_are_preserved_individually);
	}

	/// <summary>
	/// Перевіряє сценарій «Duplicate_mouse_timestamps_use_sequence_number_for_ordering».
	/// </summary>
	[Fact]
	public void Duplicate_mouse_timestamps_use_sequence_number_for_ordering()
	{
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, .8, 3000, false), [],
			[Mouse(Start,
			6, 8, .6, .8, 3), Mouse(Start,
			0, 0, 0, 0, 1), Mouse(Start,
			3, 4, .3, .4, 2)], []));
		Assert.Equal(10, result.ActualMousePathLength);
		Assert.Equal(0.25, result.RelativeMousePathLength!.Value, 10);
	}

	/// <summary>
	/// Перевіряє сценарій «Invalid_mouse_coordinates_are_skipped_and_flagged».
	/// </summary>
	[Fact]
	public void Invalid_mouse_coordinates_are_skipped_and_flagged()
	{
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, 1, 3000, false), [],
			[new(Start,
			0, 0), new(Start.AddMilliseconds(1),
			double.NaN, 2)], []));
		Assert.Equal(0, result.ActualMousePathLength);
		Assert.True(result.QualityFlags.HasFlag(MetricQualityFlag.InvalidMouseCoordinates));
	}

	/// <summary>
	/// Перевіряє сценарій «Equivalent_trajectories_on_different_viewports_have_equal_normalized_length».
	/// </summary>
	[Fact]
	public void Equivalent_trajectories_on_different_viewports_have_equal_normalized_length()
	{
		var referenceLength = 2 * Math.Sqrt(.4 * .4 + .4 * .4);
		var first = _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, referenceLength, 3000,
			false), [], [Mouse(Start,
			100, 100, .1, .1, viewportWidth: 1000, viewportHeight: 1000), Mouse(Start.AddMilliseconds(1),
			500, 500, .5, .5, viewportWidth: 1000, viewportHeight: 1000), Mouse(Start.AddMilliseconds(2),
			900, 900, .9, .9, viewportWidth: 1000, viewportHeight: 1000)], []));
		var second = _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, referenceLength, 3000,
			false), [], [Mouse(Start,
			200, 200, .1, .1, viewportWidth: 2000, viewportHeight: 2000), Mouse(Start.AddMilliseconds(1),
			1000, 1000, .5, .5, viewportWidth: 2000, viewportHeight: 2000), Mouse(Start.AddMilliseconds(2),
			1800, 1800, .9, .9, viewportWidth: 2000, viewportHeight: 2000)], []));
		Assert.Equal(first.ActualMousePathLengthNormalized, second.ActualMousePathLengthNormalized);
		Assert.Equal(0, first.RelativeMousePathLength!.Value, 10);
		Assert.Equal(0, second.RelativeMousePathLength!.Value, 10);
	}

	/// <summary>
	/// Перевіряє сценарій «Same_raw_path_on_different_viewports_is_not_the_same_normalized_path».
	/// </summary>
	[Fact]
	public void Same_raw_path_on_different_viewports_is_not_the_same_normalized_path()
	{
		var small = _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, 1, 3000, false), [],
			[Mouse(Start,
			0, 0, 0, 0, viewportWidth: 1000, viewportHeight: 1000), Mouse(Start.AddMilliseconds(1),
			500, 0, .5, 0, viewportWidth: 1000, viewportHeight: 1000)], []));
		var large = _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, 1, 3000, false), [],
			[Mouse(Start,
			0, 0, 0, 0, viewportWidth: 2000, viewportHeight: 2000), Mouse(Start.AddMilliseconds(1),
			500, 0, .25, 0, viewportWidth: 2000, viewportHeight: 2000)], []));
		Assert.Equal(small.ActualMousePathLength, large.ActualMousePathLength);
		Assert.NotEqual(small.ActualMousePathLengthNormalized, large.ActualMousePathLengthNormalized);
	}

	/// <summary>
	/// Перевіряє сценарій «Missing_viewport_metadata_and_legacy_reference_never_produce_relative_mouse_metric».
	/// </summary>
	[Fact]
	public void Missing_viewport_metadata_and_legacy_reference_never_produce_relative_mouse_metric()
	{
		var missing = _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, 1, 3000, false), [],
			[new(Start,
			0, 0), new(Start.AddMilliseconds(1),
			1, 1)], []));
		var legacy = _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, 100, 3000, false,
			ReferenceMouseCoordinateSystem: MouseCoordinateSystem.LegacyPixels), [], [Mouse(Start,
			0, 0, 0, 0), Mouse(Start.AddMilliseconds(1),
			5, 0, .5, 0)], []));
		Assert.Null(missing.RelativeMousePathLength);
		Assert.True(missing.QualityFlags.HasFlag(MetricQualityFlag.MissingMouseViewportMetadata));
		Assert.Null(legacy.RelativeMousePathLength);
		Assert.True(legacy.QualityFlags.HasFlag(MetricQualityFlag.MissingOrInvalidReferenceMousePathLength));
	}

	/// <summary>
	/// Перевіряє сценарій «Failed_final_result_adds_one_critical_weight_but_recoverable_errors_do_not_change_success».
	/// </summary>
	[Fact]
	public void Failed_final_result_adds_one_critical_weight_but_recoverable_errors_do_not_change_success()
	{
		var recovered = _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, 1, 3000, false),
			[new(Start,
			"meaningful-interaction"), new(Start.AddMilliseconds(1),
			"error", ErrorSeverity: ErrorSeverity.Major)], [], []));
		var failed = _calculator.Calculate(new(Start, Start.AddSeconds(1), false, false, new(1, 1, 3000, false),
			[new(Start,
			"meaningful-interaction")], [], [], IncorrectResult: true));
		Assert.True(recovered.TaskSuccess);
		Assert.Equal(2, recovered.WeightedErrorSum);
		Assert.Equal(0, recovered.DerivedCriticalErrorCount);
		Assert.False(failed.TaskSuccess);
		Assert.Equal(3, failed.WeightedErrorSum);
		Assert.Equal(1, failed.DerivedCriticalErrorCount);
	}

	/// <summary>
	/// Перевіряє сценарій «Missing_required_final_state_is_an_unsuccessful_outcome_with_one_critical_error».
	/// </summary>
	[Fact]
	public void Missing_required_final_state_is_an_unsuccessful_outcome_with_one_critical_error()
	{
		Assert.False(CognitiveLoad.Application.HostedInterfaces.SurveyReferenceProtocol.MatchesExpected(CognitiveLoad.Application.HostedInterfaces.SurveyReferenceProtocol.ExpectedFinalState,
			"{\"title\":\"Оцінка сервісу\"}"));
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(1), false, false, new(1, 1, 3000, false),
			[new(Start,
			"meaningful-interaction")], [], [], IncorrectResult: true));
		Assert.False(result.TaskSuccess);
		Assert.Equal(1, result.DerivedCriticalErrorCount);
		Assert.Equal(3, result.WeightedErrorSum);
	}

	/// <summary>
	/// Перевіряє сценарій «Stable_q1_to_q2_transition_creates_two_dwell_intervals».
	/// </summary>
	[Fact]
	public void Stable_q1_to_q2_transition_creates_two_dwell_intervals()
	{
		var gaze = new List<GazeMetricSample>();
		AddDwell(gaze, Start, 1, .2, .2);
		AddDwell(gaze, Start.AddMilliseconds(1100), 1, .8, .2);
		var result = _calculator.Calculate(new(Start, Start.AddSeconds(3), true, false, new(1, 1, 3000, false,
			GazeMinimumStableDurationMs: 0), [], [], gaze));
		Assert.Equal(new[] { "Q1", "Q2" }, result.GazeDwellIntervals.Select(GetQuadrant));
	}

	#endregion


	#region Приватні методи

	private MetricCalculation CalculateWithActions(double seconds, double secondAction)
	{
		return _calculator.Calculate(new(Start, Start.AddSeconds(seconds), true, false, new(1, 1, 3000, false),
			[new(Start,
			"meaningful-interaction"), new(Start.AddSeconds(secondAction),
			"meaningful-interaction")], [], []));
	}

	private MetricCalculation CalculateStates(params string[] states)
	{
		return _calculator.Calculate(new(Start, Start.AddSeconds(1), true, false, new(1, 1, 3000, false),
			states.Select(SelectCalculateStates).ToArray(), [], []));
	}

	private static void AddDwell(List<GazeMetricSample> values, DateTimeOffset start, int seconds, double x, double y)
	{
		for (var i = 0; i <= seconds * 10; i++)
		{
			values.Add(new(start.AddMilliseconds(i * 100), true, true, x, y));
		}
	}

	private static MouseMetricSample Mouse(DateTimeOffset timestamp, double x, double y, double normalizedX,
		double normalizedY, long sequence = 0, double viewportWidth = 10, double viewportHeight = 10)
	{
		return new(timestamp, x, y, sequence, normalizedX, normalizedY, viewportWidth, viewportHeight, 1);
	}

	private MetricTimelineEvent SelectValue(int i)
	{
		var result4 = Start.AddSeconds(9 + i);
		return new MetricTimelineEvent(result4, "meaningful-interaction");
	}

	private bool DoesNotContainInactivity_uses_only_the_part_of_each_gap_strictly_above_threshold(CalculatedInterval x)
	{
		return x.FinishedAt == Start.AddSeconds(3);
	}

	private bool ContainsInactivity_uses_only_the_part_of_each_gap_strictly_above_threshold(CalculatedInterval x)
	{
		return x.StartedAt == Start.AddSeconds(8) && x.FinishedAt == Start.AddSeconds(8.5) && x.DurationMs == 500;
	}

	private bool GetIncludedInMetric(CalculatedInterval x)
	{
		return x.IncludedInMetric;
	}

	private double GetDurationMs(CalculatedInterval x)
	{
		return x.DurationMs;
	}

	private bool SingleTechnical_delay_is_preserved_but_never_included_in_idle_time(CalculatedInterval x)
	{
		return x.InactivityType == InactivityIntervalType.TechnicalDelay;
	}

	private void AllMultiple_inactivity_excess_intervals_are_preserved_individually(CalculatedInterval interval)
	{
		Assert.Equal(1000, interval.DurationMs);
	}

	private string? GetQuadrant(CalculatedInterval x)
	{
		return x.Quadrant;
	}

	private MetricTimelineEvent SelectCalculateStates(string state, int index)
	{
		var result5 = Start.AddMilliseconds(index);
		return new MetricTimelineEvent(result5, "state-changed", state);
	}

	#endregion
}
