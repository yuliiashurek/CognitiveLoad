// archived native agent, браузерний модуль працює окремо
// using CognitiveLoad.TrackingAgent.Configuration;
// using CognitiveLoad.TrackingAgent.Tracking;
// using Microsoft.Extensions.Options;
//
// namespace CognitiveLoad.TrackingAgent.Calibration;
//
// public sealed record CrossPointAnomaly(
//     int PointIndex,
//     double Residual,
//     double RobustZScore,
//     double OutlierRatio);
//
// public sealed class CalibrationQualityEvaluator(IOptions<TrackingAgentOptions> options)
// {
//     private readonly TrackingAgentOptions _options = options.Value;
//
//     public CalibrationPointMeasurement EvaluateMeasurement(
//         int pointIndex,
//         ScreenPoint target,
//         int attempt,
//         IReadOnlyList<RawGazeSample> samples)
//     {
//         var valid = samples
//             .Where(sample => sample.IsValid && sample.YawRadians.HasValue && sample.PitchRadians.HasValue)
//             .ToArray();
//         var confidences = valid.Select(sample => sample.FaceConfidence ?? 0).Order().ToArray();
//         var yaw = valid.Select(sample => sample.YawRadians!.Value).ToArray();
//         var pitch = valid.Select(sample => sample.PitchRadians!.Value).ToArray();
//         var meanConfidence = confidences.Length == 0 ? 0  confidences.Average();
//         var medianConfidence = Median(confidences);
//         var yawStandardDeviation = StandardDeviation(yaw);
//         var pitchStandardDeviation = StandardDeviation(pitch);
//         var medianYaw = Median(yaw.Order().ToArray());
//         var medianPitch = Median(pitch.Order().ToArray());
//         var combinedDistances = valid
//             .Select(sample => Distance(
//                 sample.YawRadians!.Value,
//                 sample.PitchRadians!.Value,
//                 medianYaw,
//                 medianPitch))
//             .Order()
//             .ToArray();
//         var combinedMad = Median(combinedDistances);
//         var temporalDrift = TemporalDrift(valid);
//         var validFraction = samples.Count == 0 ? 0  valid.Length / (double)samples.Count;
//         var reasons = new List<string>();
//
//         if (valid.Length < _options.MinimumSamplesPerPoint)
//         {
//             reasons.Add($"valid samples {valid.Length} < {_options.MinimumSamplesPerPoint}");
//         }
//         if (validFraction < _options.MinimumValidSampleFraction)
//         {
//             reasons.Add($"valid fraction {validFraction:F2} < {_options.MinimumValidSampleFraction:F2}");
//         }
//         if (meanConfidence < _options.MinimumMeanConfidence)
//         {
//             reasons.Add($"mean confidence {meanConfidence:F2} < {_options.MinimumMeanConfidence:F2}");
//         }
//         if (yawStandardDeviation > _options.MaximumYawStandardDeviationRadians)
//         {
//             reasons.Add($"yaw standard deviation {yawStandardDeviation:F3} > {_options.MaximumYawStandardDeviationRadians:F3} rad");
//         }
//         if (pitchStandardDeviation > _options.MaximumPitchStandardDeviationRadians)
//         {
//             reasons.Add($"pitch standard deviation {pitchStandardDeviation:F3} > {_options.MaximumPitchStandardDeviationRadians:F3} rad");
//         }
//         if (combinedMad > _options.MaximumCombinedMadRadians)
//         {
//             reasons.Add($"combined MAD {combinedMad:F3} > {_options.MaximumCombinedMadRadians:F3} rad");
//         }
//         if (temporalDrift > _options.MaximumTemporalDriftRadians)
//         {
//             reasons.Add($"temporal drift {temporalDrift:F3} > {_options.MaximumTemporalDriftRadians:F3} rad");
//         }
//
//         return new CalibrationPointMeasurement(
//             pointIndex,
//             target,
//             attempt,
//             samples.Count,
//             valid.Length,
//             samples.Count - valid.Length,
//             validFraction,
//             meanConfidence,
//             medianConfidence,
//             yawStandardDeviation,
//             pitchStandardDeviation,
//             combinedMad,
//             temporalDrift,
//             reasons.Count == 0,
//             reasons);
//     }
//
//     public CrossPointAnomaly? FindCrossPointAnomaly(IReadOnlyList<CalibrationObservation> observations)
//     {
//         if (observations.Count < 5)
//         {
//             return null;
//         }
//
//         var residuals = observations
//             .Select((observation, index) =>
//             {
//                 var training = observations.Where((_, candidate) => candidate != index).ToArray();
//                 var model = RegressionCalibrationModel.FitAffine(training);
//                 var predicted = model.Predict(observation.MedianYawRadians, observation.MedianPitchRadians);
//                 return Distance(predicted.X, predicted.Y, observation.Target.X, observation.Target.Y);
//             })
//             .ToArray();
//         var ordered = residuals.Order().ToArray();
//         var median = Median(ordered);
//         var absoluteDeviations = residuals.Select(value => Math.Abs(value - median)).Order().ToArray();
//         var mad = Median(absoluteDeviations);
//         var maximum = residuals.Max();
//         var index = Array.IndexOf(residuals, maximum);
//         var second = ordered.Length > 1 ? ordered[^2]  0;
//         var robustZScore = mad <= 1e-9
//             ? maximum > median ? double.PositiveInfinity  0
//              0.6745 * (maximum - median) / mad;
//         var ratio = second <= 1e-9 ? double.PositiveInfinity  maximum / second;
//
//         return maximum >= _options.CrossPointMinimumResidual
//             && robustZScore >= _options.CrossPointRobustZScoreThreshold
//             && ratio >= _options.CrossPointMinimumOutlierRatio
//                 ? new CrossPointAnomaly(index, maximum, robustZScore, ratio)
//                  null;
//     }
//
//     public static CalibrationObservation Aggregate(
//         ScreenPoint target,
//         IReadOnlyList<RawGazeSample> samples)
//     {
//         var valid = samples
//             .Where(sample => sample.IsValid && sample.YawRadians.HasValue && sample.PitchRadians.HasValue)
//             .ToArray();
//         var medianYaw = Median(valid.Select(sample => sample.YawRadians!.Value).Order().ToArray());
//         var medianPitch = Median(valid.Select(sample => sample.PitchRadians!.Value).Order().ToArray());
//         var distances = valid
//             .Select(sample => Distance(
//                 sample.YawRadians!.Value,
//                 sample.PitchRadians!.Value,
//                 medianYaw,
//                 medianPitch))
//             .ToArray();
//         var threshold = Math.Max(Median(distances.Order().ToArray()) * 2.5, 0.005);
//         var stable = valid.Where((_, index) => distances[index] <= threshold).ToArray();
//         return new CalibrationObservation(
//             target,
//             Median(stable.Select(sample => sample.YawRadians!.Value).Order().ToArray()),
//             Median(stable.Select(sample => sample.PitchRadians!.Value).Order().ToArray()),
//             stable.Length,
//             samples.Count - stable.Length);
//     }
//
//     private static double TemporalDrift(IReadOnlyList<RawGazeSample> valid)
//     {
//         if (valid.Count < 4)
//         {
//             return double.PositiveInfinity;
//         }
//
//         var sectionSize = Math.Max(2, valid.Count / 3);
//         var first = valid.Take(sectionSize).ToArray();
//         var last = valid.TakeLast(sectionSize).ToArray();
//         return Distance(
//             Median(first.Select(sample => sample.YawRadians!.Value).Order().ToArray()),
//             Median(first.Select(sample => sample.PitchRadians!.Value).Order().ToArray()),
//             Median(last.Select(sample => sample.YawRadians!.Value).Order().ToArray()),
//             Median(last.Select(sample => sample.PitchRadians!.Value).Order().ToArray()));
//     }
//
//     private static double StandardDeviation(IReadOnlyCollection<double> values)
//     {
//         if (values.Count < 2)
//         {
//             return values.Count == 0 ? double.PositiveInfinity  0;
//         }
//
//         var mean = values.Average();
//         return Math.Sqrt(values.Sum(value => Math.Pow(value - mean, 2)) / (values.Count - 1));
//     }
//
//     private static double Median(IReadOnlyList<double> orderedValues)
//     {
//         if (orderedValues.Count == 0)
//         {
//             return 0;
//         }
//
//         var middle = orderedValues.Count / 2;
//         return orderedValues.Count % 2 == 0
//             ? (orderedValues[middle - 1] + orderedValues[middle]) / 2
//              orderedValues[middle];
//     }
//
//     private static double Distance(double x1, double y1, double x2, double y2) =>
//         Math.Sqrt(Math.Pow(x1 - x2, 2) + Math.Pow(y1 - y2, 2));
// }
