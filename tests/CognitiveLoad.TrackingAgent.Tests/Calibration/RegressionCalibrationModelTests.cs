// archived native agent, браузерний модуль працює окремо
// using CognitiveLoad.TrackingAgent.Calibration;
// using CognitiveLoad.TrackingAgent.Tracking;
//
// namespace CognitiveLoad.TrackingAgent.Tests.Calibration;
//
// public sealed class RegressionCalibrationModelTests
// {
//     [Fact]
//     public void AffineModelRecoversKnownMapping()
//     {
//         var observations = new[]
//         {
//             Observation(-0.2, -0.1), Observation(0, -0.1), Observation(0.2, -0.1),
//             Observation(-0.2, 0), Observation(0, 0), Observation(0.2, 0),
//             Observation(-0.2, 0.1), Observation(0, 0.1), Observation(0.2, 0.1)
//         };
//
//         var model = RegressionCalibrationModel.FitAffine(observations);
//         var predicted = model.Predict(0.1, -0.05);
//
//         Assert.Equal(0.68, predicted.X, 5);
//         Assert.Equal(0.31, predicted.Y, 5);
//     }
//
//     [Fact]
//     public void PolynomialModelRepresentsQuadraticMapping()
//     {
//         var observations = new List<CalibrationObservation>();
//         foreach (var yaw in new[] { -0.3, 0d, 0.3 })
//         {
//             foreach (var pitch in new[] { -0.2, 0d, 0.2 })
//             {
//                 var target = new ScreenPoint(
//                     0.5 + yaw + 0.8 * yaw * yaw + 0.2 * yaw * pitch,
//                     0.5 + pitch - 0.6 * pitch * pitch);
//                 observations.Add(new CalibrationObservation(target, yaw, pitch, 20, 0));
//             }
//         }
//
//         var model = RegressionCalibrationModel.FitPolynomial2(observations);
//         var predicted = model.Predict(0.15, -0.1);
//
//         Assert.Equal(0.665, predicted.X, 5);
//         Assert.Equal(0.394, predicted.Y, 5);
//     }
//
//     private static CalibrationObservation Observation(double yaw, double pitch) =>
//         new(
//             new ScreenPoint(0.5 + 2 * yaw + 0.4 * pitch, 0.5 - 0.3 * yaw + 3.2 * pitch),
//             yaw,
//             pitch,
//             20,
//             0);
// }
