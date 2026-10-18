using CognitiveLoad.Application.Metrics;
namespace CognitiveLoad.ArchitectureTests.Metrics;
public class CaptureQualityTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch;
    [Fact] public void Eight_hz_with_full_coverage_is_eligible()
    {
        var samples = Enumerable.Range(0,81).Select(i=>new GazeMetricSample(Start.AddMilliseconds(i*125),true,true,.2,.2)).ToArray();
        var quality=CaptureQuality.Gaze(samples,Start,Start.AddSeconds(10));
        Assert.True(quality.Eligible); Assert.Equal(1,quality.Coverage); Assert.Equal(125,quality.P90IntervalMs);
    }
    [Fact] public void One_hz_and_offscreen_coordinates_cannot_become_eligible()
    {
        var samples=Enumerable.Range(0,81).Select(i=>new GazeMetricSample(Start.AddSeconds(i),true,true,.2,.2)).ToArray();
        Assert.False(CaptureQuality.Gaze(samples,Start,Start.AddSeconds(80)).Eligible);
        var offscreen=samples.Select((x,i)=>x with {Timestamp=Start.AddMilliseconds(i*125),X=1.2}).ToArray();
        Assert.Equal(0,CaptureQuality.Gaze(offscreen,Start,Start.AddSeconds(10)).Coverage);
    }
    [Fact] public void Short_burst_in_long_task_is_not_high_coverage()
    {
        var samples=Enumerable.Range(0,81).Select(i=>new GazeMetricSample(Start.AddMilliseconds(i*125),true,true,.2,.2)).ToArray();
        var quality=CaptureQuality.Gaze(samples,Start,Start.AddSeconds(100));
        Assert.False(quality.Eligible); Assert.Equal(.1,quality.Coverage);
    }
    [Fact] public void Screen_health_does_not_bridge_an_observation_outage()
    {
        Assert.Equal(.4,CaptureQuality.ScreenCoverage(new[]{Start,Start.AddSeconds(2),Start.AddSeconds(8),Start.AddSeconds(10)},Start,Start.AddSeconds(10)));
        Assert.Equal(0,CaptureQuality.ScreenCoverage(new[]{Start},Start,Start.AddSeconds(10)));
    }
}
