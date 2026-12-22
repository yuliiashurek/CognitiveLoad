using CognitiveLoad.Application.Metrics;

namespace CognitiveLoad.ArchitectureTests.Metrics;

public class CaptureQualityTests
{
	private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch;

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Eight_hz_with_full_coverage_is_eligible».
	/// </summary>
	[Fact]
	public void Eight_hz_with_full_coverage_is_eligible()
	{
		var samplesSource = Enumerable.Range(0, 81);
		System.ArgumentNullException.ThrowIfNull(samplesSource, "source");
		var samplesItems = new List<GazeMetricSample>();
		foreach (var item in samplesSource)
		{
			var result = Start.AddMilliseconds(item * 125);
			var selectedItem = new GazeMetricSample(result, true, true, .2, .2);
			samplesItems.Add(selectedItem);
		}

		var samples = samplesItems.ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10));
		Assert.True(quality.Eligible);
		Assert.Equal(1, quality.Coverage);
		Assert.Equal(125, quality.P90IntervalMs);
	}

	/// <summary>
	/// Перевіряє сценарій «One_hz_supports_coarse_residence_but_offscreen_coordinates_do_not_become_eligible».
	/// </summary>
	[Fact]
	public void One_hz_supports_coarse_residence_but_offscreen_coordinates_do_not_become_eligible()
	{
		var samplesSource2 = Enumerable.Range(0, 81);
		System.ArgumentNullException.ThrowIfNull(samplesSource2, "source");
		var samplesItems2 = new List<GazeMetricSample>();
		foreach (var item2 in samplesSource2)
		{
			var result1 = Start.AddSeconds(item2);
			var selectedItem2 = new GazeMetricSample(result1, true, true, .2, .2);
			samplesItems2.Add(selectedItem2);
		}

		var samples = samplesItems2.ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(80));
		Assert.True(quality.Eligible);
		Assert.Equal(1, quality.Coverage);
		Assert.Equal(80000, quality.DwellDurationMs);
		Assert.Equal(1500, quality.MaximumSupportedGapMs);
		var offscreen = samples.Select(SelectValue).ToArray();
		var rejected = CaptureQuality.Gaze(offscreen, Start, Start.AddSeconds(10));
		Assert.Equal(0, rejected.Coverage);
		Assert.False(rejected.Eligible);
	}

	/// <summary>
	/// Перевіряє сценарій «Recorded_burst_in_long_task_is_usable_without_claiming_high_coverage».
	/// </summary>
	[Fact]
	public void Recorded_burst_in_long_task_is_usable_without_claiming_high_coverage()
	{
		var samplesSource3 = Enumerable.Range(0, 81);
		System.ArgumentNullException.ThrowIfNull(samplesSource3, "source");
		var samplesItems3 = new List<GazeMetricSample>();
		foreach (var item3 in samplesSource3)
		{
			var result2 = Start.AddMilliseconds(item3 * 125);
			var selectedItem3 = new GazeMetricSample(result2, true, true, .2, .2);
			samplesItems3.Add(selectedItem3);
		}

		var samples = samplesItems3.ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(100));
		Assert.True(quality.Eligible);
		Assert.True(quality.LimitedCoverage);
		Assert.Equal(.1, quality.Coverage);
		Assert.Equal(10000, quality.ObservedDurationMs);
		Assert.Equal(10000, quality.DwellDurationMs);
	}

	/// <summary>
	/// Перевіряє сценарій «Half_coverage_is_eligible_but_marked_as_limited».
	/// </summary>
	[Fact]
	public void Half_coverage_is_eligible_but_marked_as_limited()
	{
		var samplesSource4 = Enumerable.Range(0, 41);
		System.ArgumentNullException.ThrowIfNull(samplesSource4, "source");
		var samplesItems4 = new List<GazeMetricSample>();
		foreach (var item4 in samplesSource4)
		{
			var result3 = Start.AddMilliseconds(item4 * 125);
			var selectedItem4 = new GazeMetricSample(result3, true, true, .2, .2);
			samplesItems4.Add(selectedItem4);
		}

		var samples = samplesItems4.ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10));
		Assert.Equal(.5, quality.Coverage);
		Assert.True(quality.Eligible);
		Assert.True(quality.LimitedCoverage);
		Assert.True(CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10).AddMilliseconds(1)).Eligible);
	}

	/// <summary>
	/// Перевіряє сценарій «Standard_coverage_is_not_marked_as_limited».
	/// </summary>
	[Fact]
	public void Standard_coverage_is_not_marked_as_limited()
	{
		var samplesSource5 = Enumerable.Range(0, 57);
		System.ArgumentNullException.ThrowIfNull(samplesSource5, "source");
		var samplesItems5 = new List<GazeMetricSample>();
		foreach (var item5 in samplesSource5)
		{
			var result4 = Start.AddMilliseconds(item5 * 125);
			var selectedItem5 = new GazeMetricSample(result4, true, true, .2, .2);
			samplesItems5.Add(selectedItem5);
		}

		var samples = samplesItems5.ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10));
		Assert.Equal(.7, quality.Coverage);
		Assert.True(quality.Eligible);
		Assert.False(quality.LimitedCoverage);
	}

	/// <summary>
	/// Перевіряє сценарій «Partial_coverage_preserves_an_outage_without_filling_it».
	/// </summary>
	[Fact]
	public void Partial_coverage_preserves_an_outage_without_filling_it()
	{
		var samples = Enumerable.Range(0, 25).Select(SelectValue2).Concat(Enumerable.Range(0, 25)
			.Select(SelectValue3)).ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10));
		Assert.Equal(.6, quality.Coverage);
		Assert.True(quality.Eligible);
		Assert.True(quality.LimitedCoverage);
	}

	/// <summary>
	/// Перевіряє сценарій «A_long_camera_outage_does_not_discard_the_recorded_fragments_or_become_dwell».
	/// </summary>
	[Fact]
	public void A_long_camera_outage_does_not_discard_the_recorded_fragments_or_become_dwell()
	{
		var samples = Enumerable.Range(0, 201).Select(SelectValue4).Concat(Enumerable.Range(0, 801)
			.Select(SelectValue5)).ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(352));
		Assert.Equal(125.0 / 352, quality.Coverage, 10);
		Assert.True(quality.Eligible);
		Assert.True(quality.LimitedCoverage);
		Assert.Equal(147000, quality.MaximumObservedGapMs);
		Assert.Equal(125000, quality.ObservedDurationMs);
		Assert.Equal(125000, quality.DwellDurationMs);
		Assert.Equal(2, quality.DwellCount);
	}

	/// <summary>
	/// Перевіряє сценарій «Thirty_usable_samples_are_required_even_when_total_sample_count_and_coverage_are_high».
	/// </summary>
	[Fact]
	public void Thirty_usable_samples_are_required_even_when_total_sample_count_and_coverage_are_high()
	{
		var samplesSource6 = Enumerable.Range(0, 51);
		System.ArgumentNullException.ThrowIfNull(samplesSource6, "source");
		var samplesItems6 = new List<GazeMetricSample>();
		foreach (var item6 in samplesSource6)
		{
			var result5 = Start.AddMilliseconds(item6 * 200);
			var selectedItem6 = new GazeMetricSample(result5, item6 < 29, true, .2, .2);
			samplesItems6.Add(selectedItem6);
		}

		var samples = samplesItems6.ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10));
		Assert.Equal(.56, quality.Coverage, 10);
		Assert.False(quality.Eligible);
		samples[29] = samples[29] with
		{
			IsValid = true
		};
		var enough = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10));
		Assert.Equal(.58, enough.Coverage, 10);
		Assert.True(enough.Eligible);
		Assert.True(enough.LimitedCoverage);
	}

	/// <summary>
	/// Перевіряє сценарій «Screen_health_does_not_bridge_an_observation_outage».
	/// </summary>
	[Fact]
	public void Screen_health_does_not_bridge_an_observation_outage()
	{
		Assert.Equal(.4, CaptureQuality.ScreenCoverage(new[] { Start, Start.AddSeconds(2), Start.AddSeconds(8),
			Start.AddSeconds(10) },
			Start, Start.AddSeconds(10)));
		Assert.Equal(0, CaptureQuality.ScreenCoverage(new[] { Start }, Start, Start.AddSeconds(10)));
	}

	/// <summary>
	/// Перевіряє сценарій «Duplicate_camera_instants_do_not_inflate_sample_count_or_cadence».
	/// </summary>
	[Fact]
	public void Duplicate_camera_instants_do_not_inflate_sample_count_or_cadence()
	{
		var samples = Enumerable.Range(0, 29).SelectMany(SelectValue6).ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10));
		Assert.Equal(29, quality.UsableSamples);
		Assert.Equal(125, quality.P90IntervalMs);
		Assert.Equal(3500, quality.ObservedDurationMs);
		Assert.False(quality.Eligible);
	}

	/// <summary>
	/// Перевіряє сценарій «Many_tightly_spaced_samples_still_require_real_observed_duration».
	/// </summary>
	[Fact]
	public void Many_tightly_spaced_samples_still_require_real_observed_duration()
	{
		var samplesSource7 = Enumerable.Range(0, 100);
		System.ArgumentNullException.ThrowIfNull(samplesSource7, "source");
		var samplesItems7 = new List<GazeMetricSample>();
		foreach (var item7 in samplesSource7)
		{
			var result6 = Start.AddMilliseconds(item7);
			var selectedItem7 = new GazeMetricSample(result6, true, true, .2, .2);
			samplesItems7.Add(selectedItem7);
		}

		var samples = samplesItems7.ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10));
		Assert.Equal(100, quality.UsableSamples);
		Assert.Equal(99, quality.ObservedDurationMs);
		Assert.False(quality.Eligible);
	}

	/// <summary>
	/// Перевіряє сценарій «Coarse_quadrant_changes_without_observed_residence_are_not_usable_dwell».
	/// </summary>
	[Fact]
	public void Coarse_quadrant_changes_without_observed_residence_are_not_usable_dwell()
	{
		var samplesSource8 = Enumerable.Range(0, 31);
		System.ArgumentNullException.ThrowIfNull(samplesSource8, "source");
		var samplesItems8 = new List<GazeMetricSample>();
		foreach (var item8 in samplesSource8)
		{
			var result7 = Start.AddSeconds(item8);
			var selectedItem8 = new GazeMetricSample(result7, true, true, item8 % 2 == 0 ? .2 : .8, .2);
			samplesItems8.Add(selectedItem8);
		}

		var samples = samplesItems8.ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(30));
		Assert.Equal(1, quality.Coverage);
		Assert.Equal(0, quality.DwellCount);
		Assert.False(quality.Eligible);
	}

	/// <summary>
	/// Перевіряє сценарій «Focus_loss_excludes_support_even_when_camera_keeps_sending_valid_points».
	/// </summary>
	[Fact]
	public void Focus_loss_excludes_support_even_when_camera_keeps_sending_valid_points()
	{
		var samplesSource9 = Enumerable.Range(0, 81);
		System.ArgumentNullException.ThrowIfNull(samplesSource9, "source");
		var samplesItems9 = new List<GazeMetricSample>();
		foreach (var item9 in samplesSource9)
		{
			var result8 = Start.AddMilliseconds(item9 * 125);
			var selectedItem9 = new GazeMetricSample(result8, true, true, .2, .2);
			samplesItems9.Add(selectedItem9);
		}

		var samples = samplesItems9.ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10), [new(Start, Start.AddSeconds(9),
			9000)]);
		Assert.Equal(8, quality.UsableSamples);
		Assert.Equal(875, quality.ObservedDurationMs);
		Assert.False(quality.Eligible);
	}

	/// <summary>
	/// Перевіряє сценарій «Very_sparse_samples_are_not_extended_to_fill_the_task».
	/// </summary>
	[Fact]
	public void Very_sparse_samples_are_not_extended_to_fill_the_task()
	{
		var samplesSource10 = Enumerable.Range(0, 31);
		System.ArgumentNullException.ThrowIfNull(samplesSource10, "source");
		var samplesItems10 = new List<GazeMetricSample>();
		foreach (var item10 in samplesSource10)
		{
			var result9 = Start.AddSeconds(item10 * 3);
			var selectedItem10 = new GazeMetricSample(result9, true, true, .2, .2);
			samplesItems10.Add(selectedItem10);
		}

		var samples = samplesItems10.ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(90));
		Assert.Equal(0, quality.Coverage);
		Assert.Equal(0, quality.DwellDurationMs);
		Assert.False(quality.Eligible);
	}

	#endregion


	#region Приватні методи

	private GazeMetricSample SelectValue(GazeMetricSample x, int i)
	{
		return x with
		{
			Timestamp = Start.AddMilliseconds(i * 125),
			X = 1.2
		};
	}

	private GazeMetricSample SelectValue2(int i)
	{
		var result10 = Start.AddMilliseconds(i * 125);
		return new GazeMetricSample(result10, true, true, .2, .2);
	}

	private GazeMetricSample SelectValue3(int i)
	{
		var result11 = Start.AddSeconds(7).AddMilliseconds(i * 125);
		return new GazeMetricSample(result11, true, true, .8, .2);
	}

	private GazeMetricSample SelectValue4(int i)
	{
		var result12 = Start.AddMilliseconds(i * 125);
		return new GazeMetricSample(result12, true, true, .2, .2);
	}

	private GazeMetricSample SelectValue5(int i)
	{
		var result13 = Start.AddSeconds(172).AddMilliseconds(i * 125);
		return new GazeMetricSample(result13, true, true, .8, .2);
	}

	private IEnumerable<GazeMetricSample> SelectValue6(int i)
	{
		return Enumerable.Repeat(new GazeMetricSample(Start.AddMilliseconds(i * 125), true, true, .2, .2), 20);
	}

	#endregion
}
