// archived native agent, браузерний модуль працює окремо
// using CognitiveLoad.TrackingAgent.Tracking;
//
// namespace CognitiveLoad.TrackingAgent.Calibration;
//
// public static class CalibrationMetrics
// {
//     public static ErrorMetrics Calculate(
//         IGazeCalibrationModel model,
//         IReadOnlyCollection<ValidationSample> samples,
//         int screenWidth,
//         int screenHeight)
//     {
//         var valid = samples
//             .Where(sample => sample.Raw.IsValid && sample.Raw.YawRadians.HasValue && sample.Raw.PitchRadians.HasValue)
//             .Select(sample =>
//             {
//                 var predicted = model.Predict(sample.Raw.YawRadians!.Value, sample.Raw.PitchRadians!.Value);
//                 var normalizedError = Distance(predicted, sample.Target);
//                 var pixelError = Math.Sqrt(
//                     Math.Pow((predicted.X - sample.Target.X) * screenWidth, 2) +
//                     Math.Pow((predicted.Y - sample.Target.Y) * screenHeight, 2));
//                 return new
//                 {
//                     PixelError = pixelError,
//                     NormalizedError = normalizedError,
//                     QuadrantCorrect = ZoneClassifier.Quadrant2X2(predicted) == ZoneClassifier.Quadrant2X2(sample.Target),
//                     ZoneCorrect = ZoneClassifier.Zone3X3(predicted) == ZoneClassifier.Zone3X3(sample.Target)
//                 };
//             })
//             .ToArray();
//
//         if (valid.Length == 0)
//         {
//             return new ErrorMetrics(0, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, 0, 0);
//         }
//
//         var pixels = valid.Select(value => value.PixelError).Order().ToArray();
//         return new ErrorMetrics(
//             valid.Length,
//             pixels.Average(),
//             Percentile(pixels, 0.5),
//             Percentile(pixels, 0.9),
//             Percentile(pixels, 0.95),
//             valid.Average(value => value.NormalizedError),
//             valid.Count(value => value.QuadrantCorrect) / (double)valid.Length,
//             valid.Count(value => value.ZoneCorrect) / (double)valid.Length);
//     }
//
//     internal static double Percentile(IReadOnlyList<double> orderedValues, double percentile)
//     {
//         if (orderedValues.Count == 0)
//         {
//             return double.NaN;
//         }
//
//         var position = (orderedValues.Count - 1) * percentile;
//         var lower = (int)Math.Floor(position);
//         var upper = (int)Math.Ceiling(position);
//         if (lower == upper)
//         {
//             return orderedValues[lower];
//         }
//
//         var weight = position - lower;
//         return orderedValues[lower] * (1 - weight) + orderedValues[upper] * weight;
//     }
//
//     private static double Distance(ScreenPoint left, ScreenPoint right) =>
//         Math.Sqrt(Math.Pow(left.X - right.X, 2) + Math.Pow(left.Y - right.Y, 2));
// }
//
// public static class ZoneClassifier
// {
//     public static string Quadrant2X2(ScreenPoint point) =>
//         $"{Bin(point.X, 2)}:{Bin(point.Y, 2)}";
//
//     public static string Zone3X3(ScreenPoint point) =>
//         $"{Bin(point.X, 3)}:{Bin(point.Y, 3)}";
//
//     private static int Bin(double coordinate, int count) =>
//         Math.Clamp((int)Math.Floor(Math.Clamp(coordinate, 0, 0.999999) * count), 0, count - 1);
// }
