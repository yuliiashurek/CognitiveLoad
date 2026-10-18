// archived native agent, браузерний модуль працює окремо
// using CognitiveLoad.TrackingAgent.Calibration;
// using CognitiveLoad.TrackingAgent.Tracking;
//
// namespace CognitiveLoad.TrackingAgent.Tests.Calibration;
//
// public sealed class CalibrationMetricsTests
// {
//     [Theory]
//     [InlineData(0.1, 0.1, "0:0", "0:0")]
//     [InlineData(0.6, 0.2, "1:0", "1:0")]
//     [InlineData(0.9, 0.9, "1:1", "2:2")]
//     public void ZoneClassifierUsesNormalizedCoordinates(
//         double x,
//         double y,
//         string expectedQuadrant,
//         string expectedZone)
//     {
//         var point = new ScreenPoint(x, y);
//
//         Assert.Equal(expectedQuadrant, ZoneClassifier.Quadrant2X2(point));
//         Assert.Equal(expectedZone, ZoneClassifier.Zone3X3(point));
//     }
//
//     [Fact]
//     public void MetricsUseValidationTargetsAndReportClassificationAccuracy()
//     {
//         var model = new IdentityCalibrationModel();
//         var samples = new[]
//         {
//             Validation(new ScreenPoint(0.2, 0.2), 0.2, 0.2),
//             Validation(new ScreenPoint(0.8, 0.8), 0.8, 0.8)
//         };
//
//         var metrics = CalibrationMetrics.Calculate(model, samples, 1920, 1080);
//
//         Assert.Equal(0, metrics.MeanPixelError, 6);
//         Assert.Equal(1, metrics.Quadrant2X2Accuracy);
//         Assert.Equal(1, metrics.Zone3X3Accuracy);
//     }
//
//     private static ValidationSample Validation(ScreenPoint target, double yaw, double pitch) =>
//         new(
//             target,
//             new RawGazeSample(1, DateTimeOffset.UtcNow, true, yaw, pitch, 0.9, null, "test", 1, null));
//
//     private sealed class IdentityCalibrationModel : IGazeCalibrationModel
//     {
//         public string ModelId => "identity";
//
//         public ScreenPoint Predict(double yawRadians, double pitchRadians) => new(yawRadians, pitchRadians);
//     }
// }
