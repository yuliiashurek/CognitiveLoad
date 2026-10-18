// archived native agent, браузерний модуль працює окремо
// using CognitiveLoad.TrackingAgent.Calibration;
// using CognitiveLoad.TrackingAgent.Configuration;
// using CognitiveLoad.TrackingAgent.Tracking;
// using Microsoft.Extensions.Options;
//
// namespace CognitiveLoad.TrackingAgent.Tests.Calibration;
//
// public sealed class CalibrationQualityEvaluatorTests
// {
//     private readonly CalibrationQualityEvaluator _evaluator = new(Options.Create(new TrackingAgentOptions
//     {
//         MinimumSamplesPerPoint = 15,
//         MinimumValidSampleFraction = 0.70,
//         MinimumMeanConfidence = 0.65,
//         MaximumYawStandardDeviationRadians = 0.12,
//         MaximumPitchStandardDeviationRadians = 0.12,
//         MaximumCombinedMadRadians = 0.06,
//         MaximumTemporalDriftRadians = 0.08,
//         CrossPointMinimumResidual = 0.25,
//         CrossPointRobustZScoreThreshold = 3.5,
//         CrossPointMinimumOutlierRatio = 1.35
//     }));
//
//     [Fact]
//     public void Stable_measurement_is_accepted_with_complete_statistics()
//     {
//         var samples = Enumerable.Range(0, 24)
//             .Select(index => Sample(
//                 true,
//                 0.10 + Math.Sin(index) * 0.005,
//                 -0.08 + Math.Cos(index) * 0.004,
//                 0.94))
//             .ToArray();
//
//         var result = _evaluator.EvaluateMeasurement(1, new ScreenPoint(0.1, 0.1), 1, samples);
//
//         Assert.True(result.Accepted);
//         Assert.Equal(24, result.TotalSampleCount);
//         Assert.Equal(24, result.ValidSampleCount);
//         Assert.Equal(0, result.TrackingLossCount);
//         Assert.Empty(result.RejectionReasons);
//         Assert.InRange(result.MedianConfidence, 0.93, 0.95);
//     }
//
//     [Fact]
//     public void Low_valid_fraction_and_unstable_signal_are_rejected_with_reasons()
//     {
//         var samples = Enumerable.Range(0, 24)
//             .Select(index => index < 10
//                 ? Sample(true, index % 2 == 0 ? -0.3 : 0.3, index % 2 == 0 ? -0.2 : 0.2, 0.55)
//                 : Sample(false, null, null, null))
//             .ToArray();
//
//         var result = _evaluator.EvaluateMeasurement(4, new ScreenPoint(0.1, 0.5), 1, samples);
//
//         Assert.False(result.Accepted);
//         Assert.Contains(result.RejectionReasons, reason => reason.StartsWith("valid samples"));
//         Assert.Contains(result.RejectionReasons, reason => reason.StartsWith("valid fraction"));
//         Assert.Contains(result.RejectionReasons, reason => reason.StartsWith("mean confidence"));
//         Assert.Contains(result.RejectionReasons, reason => reason.Contains("standard deviation"));
//     }
//
//     [Fact]
//     public void Leave_one_out_analysis_finds_stable_but_spatially_wrong_point()
//     {
//         var observations = new List<CalibrationObservation>();
//         foreach (var y in new[] { 0.1, 0.5, 0.9 })
//         {
//             foreach (var x in new[] { 0.1, 0.5, 0.9 })
//             {
//                 observations.Add(Observation(x, y, (0.5 - x) * 0.5, (0.5 - y) * 0.4));
//             }
//         }
//
//         observations[6] = Observation(0.1, 0.9, -0.20, 0.0);
//
//         var anomaly = _evaluator.FindCrossPointAnomaly(observations);
//
//         Assert.NotNull(anomaly);
//         Assert.Equal(6, anomaly.PointIndex);
//         Assert.True(anomaly.Residual >= 0.25);
//     }
//
//     private static CalibrationObservation Observation(double x, double y, double yaw, double pitch) =>
//         new(new ScreenPoint(x, y), yaw, pitch, 20, 0);
//
//     [Fact]
//     public void Dispersion_uses_sorted_median_not_middle_acquired_sample()
//     {
//         var samples = Enumerable.Range(0, 24).Select(_ => Sample(true, 0.1, 0.2, 0.9)).ToArray();
//         samples[11] = Sample(true, 0.6, 0.2, 0.9);
//         samples[12] = Sample(true, 0.6, 0.2, 0.9);
//         var result = _evaluator.EvaluateMeasurement(1, new ScreenPoint(0.1, 0.1), 1, samples);
//         Assert.Equal(0, result.CombinedMadRadians, 6);
//     }
//
//     private static RawGazeSample Sample(bool valid, double? yaw, double? pitch, double? confidence) =>
//         new(1, DateTimeOffset.UtcNow, valid, yaw, pitch, confidence, null, "test", 1, valid ? null : "face-not-found");
// }
