using CognitiveLoad.Application.Metrics;
namespace CognitiveLoad.ArchitectureTests.Metrics;

public class CaptureQualityTests
{
	private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch;
	[Fact]
	public void Eight_hz_with_full_coverage_is_eligible()
	{
		var samples = Enumerable.Range(0, 81).Select(i => new GazeMetricSample(Start.AddMilliseconds(i * 125), true, true, .2, .2)).ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10));
		Assert.True(quality.Eligible);
		Assert.Equal(1, quality.Coverage);
		Assert.Equal(125, quality.P90IntervalMs);
	}
	[Fact]
	public void One_hz_supports_coarse_residence_but_offscreen_coordinates_do_not_become_eligible()
	{
		var samples = Enumerable.Range(0, 81).Select(i => new GazeMetricSample(Start.AddSeconds(i), true, true, .2, .2)).ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(80));
		Assert.True(quality.Eligible);
		Assert.Equal(1, quality.Coverage);
		Assert.Equal(80000, quality.DwellDurationMs);
		Assert.Equal(1500, quality.MaximumSupportedGapMs);
		var offscreen = samples.Select((x, i) => x with { Timestamp = Start.AddMilliseconds(i * 125), X = 1.2 }).ToArray();
		var rejected = CaptureQuality.Gaze(offscreen, Start, Start.AddSeconds(10));
		Assert.Equal(0, rejected.Coverage);
		Assert.False(rejected.Eligible);
	}
	[Fact]
	public void Recorded_burst_in_long_task_is_usable_without_claiming_high_coverage()
	{
		var samples = Enumerable.Range(0, 81).Select(i => new GazeMetricSample(Start.AddMilliseconds(i * 125), true, true, .2, .2)).ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(100));
		Assert.True(quality.Eligible);
		Assert.True(quality.LimitedCoverage);
		Assert.Equal(.1, quality.Coverage);
		Assert.Equal(10000, quality.ObservedDurationMs);
		Assert.Equal(10000, quality.DwellDurationMs);
	}
	[Fact]
	public void Half_coverage_is_eligible_but_marked_as_limited()
	{
		var samples = Enumerable.Range(0, 41)
			.Select(i => new GazeMetricSample(Start.AddMilliseconds(i * 125), true, true, .2, .2)).ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10));
		Assert.Equal(.5, quality.Coverage);
		Assert.True(quality.Eligible);
		Assert.True(quality.LimitedCoverage);
		Assert.True(CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10).AddMilliseconds(1)).Eligible);
	}
	[Fact]
	public void Standard_coverage_is_not_marked_as_limited()
	{
		var samples = Enumerable.Range(0, 57)
			.Select(i => new GazeMetricSample(Start.AddMilliseconds(i * 125), true, true, .2, .2)).ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10));
		Assert.Equal(.7, quality.Coverage);
		Assert.True(quality.Eligible);
		Assert.False(quality.LimitedCoverage);
	}
	[Fact]
	public void Partial_coverage_preserves_an_outage_without_filling_it()
	{
		var samples = Enumerable.Range(0, 25)
			.Select(i => new GazeMetricSample(Start.AddMilliseconds(i * 125), true, true, .2, .2))
			.Concat(Enumerable.Range(0, 25)
				.Select(i => new GazeMetricSample(Start.AddSeconds(7).AddMilliseconds(i * 125), true, true, .8, .2)))
			.ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10));
		Assert.Equal(.6, quality.Coverage);
		Assert.True(quality.Eligible);
		Assert.True(quality.LimitedCoverage);
	}
	[Fact]
	public void A_long_camera_outage_does_not_discard_the_recorded_fragments_or_become_dwell()
	{
		var samples = Enumerable.Range(0, 201)
			.Select(i => new GazeMetricSample(Start.AddMilliseconds(i * 125), true, true, .2, .2))
			.Concat(Enumerable.Range(0, 801)
				.Select(i => new GazeMetricSample(Start.AddSeconds(172).AddMilliseconds(i * 125), true, true, .8, .2)))
			.ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(352));
		Assert.Equal(125.0 / 352, quality.Coverage, 10);
		Assert.True(quality.Eligible);
		Assert.True(quality.LimitedCoverage);
		Assert.Equal(147000, quality.MaximumObservedGapMs);
		Assert.Equal(125000, quality.ObservedDurationMs);
		Assert.Equal(125000, quality.DwellDurationMs);
		Assert.Equal(2, quality.DwellCount);
	}
	[Fact]
	public void Thirty_usable_samples_are_required_even_when_total_sample_count_and_coverage_are_high()
	{
		var samples = Enumerable.Range(0, 51)
			.Select(i => new GazeMetricSample(Start.AddMilliseconds(i * 200), i < 29, true, .2, .2)).ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10));
		Assert.Equal(.56, quality.Coverage, 10);
		Assert.False(quality.Eligible);
		samples[29] = samples[29] with { IsValid = true };
		var enough = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10));
		Assert.Equal(.58, enough.Coverage, 10);
		Assert.True(enough.Eligible);
		Assert.True(enough.LimitedCoverage);
	}
	[Fact]
	public void Screen_health_does_not_bridge_an_observation_outage()
	{
		Assert.Equal(.4, CaptureQuality.ScreenCoverage(new[] { Start, Start.AddSeconds(2), Start.AddSeconds(8), Start.AddSeconds(10) }, Start, Start.AddSeconds(10)));
		Assert.Equal(0, CaptureQuality.ScreenCoverage(new[] { Start }, Start, Start.AddSeconds(10)));
	}
	[Fact]
	public void Duplicate_camera_instants_do_not_inflate_sample_count_or_cadence()
	{
		var samples = Enumerable.Range(0, 29)
			.SelectMany(i => Enumerable.Repeat(new GazeMetricSample(Start.AddMilliseconds(i * 125), true, true, .2, .2), 20))
			.ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10));
		Assert.Equal(29, quality.UsableSamples);
		Assert.Equal(125, quality.P90IntervalMs);
		Assert.Equal(3500, quality.ObservedDurationMs);
		Assert.False(quality.Eligible);
	}
	[Fact]
	public void Many_tightly_spaced_samples_still_require_real_observed_duration()
	{
		var samples = Enumerable.Range(0, 100)
			.Select(i => new GazeMetricSample(Start.AddMilliseconds(i), true, true, .2, .2)).ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10));
		Assert.Equal(100, quality.UsableSamples);
		Assert.Equal(99, quality.ObservedDurationMs);
		Assert.False(quality.Eligible);
	}
	[Fact]
	public void Coarse_quadrant_changes_without_observed_residence_are_not_usable_dwell()
	{
		var samples = Enumerable.Range(0, 31)
			.Select(i => new GazeMetricSample(Start.AddSeconds(i), true, true, i % 2 == 0 ? .2 : .8, .2)).ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(30));
		Assert.Equal(1, quality.Coverage);
		Assert.Equal(0, quality.DwellCount);
		Assert.False(quality.Eligible);
	}
	[Fact]
	public void Focus_loss_excludes_support_even_when_camera_keeps_sending_valid_points()
	{
		var samples = Enumerable.Range(0, 81)
			.Select(i => new GazeMetricSample(Start.AddMilliseconds(i * 125), true, true, .2, .2)).ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(10),
			[new(Start, Start.AddSeconds(9), 9000)]);
		Assert.Equal(8, quality.UsableSamples);
		Assert.Equal(875, quality.ObservedDurationMs);
		Assert.False(quality.Eligible);
	}
	[Fact]
	public void Very_sparse_samples_are_not_extended_to_fill_the_task()
	{
		var samples = Enumerable.Range(0, 31)
			.Select(i => new GazeMetricSample(Start.AddSeconds(i * 3), true, true, .2, .2)).ToArray();
		var quality = CaptureQuality.Gaze(samples, Start, Start.AddSeconds(90));
		Assert.Equal(0, quality.Coverage);
		Assert.Equal(0, quality.DwellDurationMs);
		Assert.False(quality.Eligible);
	}
}
