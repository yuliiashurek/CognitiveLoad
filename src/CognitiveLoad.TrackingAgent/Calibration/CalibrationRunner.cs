// archived native agent, браузерний модуль працює окремо
// using System.Diagnostics;
// using CognitiveLoad.TrackingAgent.Configuration;
// using CognitiveLoad.TrackingAgent.Runtime;
// using CognitiveLoad.TrackingAgent.Tracking;
// using Microsoft.Extensions.Options;
// using OpenCvSharp;
//
// namespace CognitiveLoad.TrackingAgent.Calibration;
//
// public sealed record CalibrationRunResult(
//     IGazeCalibrationModel SelectedModel,
//     ModelComparison Comparison,
//     IReadOnlyList<CalibrationObservation> Observations,
//     int CalibrationRawSampleCount,
//     int ValidationRawSampleCount,
//     CalibrationQualitySummary Quality,
//     ValidationPassMetrics ValidationPass);
//
// public sealed class CalibrationRunner(
//     IOptions<TrackingAgentOptions> options,
//     CalibrationQualityEvaluator qualityEvaluator,
//     HighGuiDispatcher windows,
//     ILogger<CalibrationRunner> logger)
// {
//     private const string WindowName = "Cognitive Load - Calibration";
//     private readonly TrackingAgentOptions _options = options.Value;
//
//     private static readonly ScreenPoint[] CalibrationPoints =
//     [
//         new(0.10, 0.10), new(0.50, 0.10), new(0.90, 0.10),
//         new(0.10, 0.50), new(0.50, 0.50), new(0.90, 0.50),
//         new(0.10, 0.90), new(0.50, 0.90), new(0.90, 0.90)
//     ];
//
//     private static readonly ScreenPoint[] ValidationPoints =
//     [
//         new(0.25, 0.25), new(0.75, 0.25),
//         new(0.35, 0.40), new(0.65, 0.60),
//         new(0.25, 0.75), new(0.75, 0.75)
//     ];
//
//     public async Task RunDisplayDiagnosticAsync(CancellationToken cancellationToken)
//     {
//         await windows.InvokeAsync(() =>
//         {
//             Cv2.NamedWindow(WindowName, WindowFlags.Normal);
//             Cv2.MoveWindow(WindowName, _options.CalibrationScreenX, _options.CalibrationScreenY);
//             Cv2.SetWindowProperty(WindowName, WindowPropertyFlags.Fullscreen, 1);
//             Cv2.SetWindowProperty(WindowName, WindowPropertyFlags.Topmost, 1);
//         });
//         try
//         {
//             for (var index = 0; index < CalibrationPoints.Length; index++)
//             {
//                 using var canvas = CreateTargetCanvas(CalibrationPoints[index], $"DISPLAY CHECK {index + 1}/9", 1,
//                     _options.CalibrationScreenWidth, _options.CalibrationScreenHeight);
//                 await windows.ShowAsync(WindowName, canvas);
//                 logger.LogInformation("Display check {PointIndex}/9 UI pump acknowledged.", index + 1);
//                 await Task.Delay(2000, cancellationToken);
//                 if (windows.ReadKey() is 27 or 'q' or 'Q') { return; }
//             }
//         }
//         finally { await windows.CloseAsync(WindowName); }
//     }
//
//     public async Task<CalibrationRunResult?> RunAsync(
//         IEyeTrackingProvider provider,
//         RuntimeBenchmark benchmark,
//         int screenWidth,
//         int screenHeight,
//         CancellationToken cancellationToken)
//     {
//         await windows.InvokeAsync(() =>
//         {
//             Cv2.NamedWindow(WindowName, WindowFlags.Normal);
//             Cv2.MoveWindow(WindowName, _options.CalibrationScreenX, _options.CalibrationScreenY);
//             Cv2.SetWindowProperty(WindowName, WindowPropertyFlags.Fullscreen, 1);
//             Cv2.SetWindowProperty(WindowName, WindowPropertyFlags.Topmost, 1);
//         });
//
//         try
//         {
//             var measurements = new List<CalibrationPointMeasurement>();
//             var rejections = new List<CalibrationPointRejection>();
//             var attempts = new int[CalibrationPoints.Length];
//             var observations = new CalibrationObservation[CalibrationPoints.Length];
//             var calibrationRawCount = 0;
//
//             for (var index = 0; index < CalibrationPoints.Length; index++)
//             {
//                 var measured = await MeasureCalibrationPointAsync(
//                     provider, benchmark, index, attempts, measurements, rejections,
//                     screenWidth, screenHeight, false, cancellationToken);
//                 if (measured is null)
//                 {
//                     return null;
//                 }
//
//                 observations[index] = measured.Value.Observation;
//                 calibrationRawCount += measured.Value.RawSampleCount;
//             }
//
//             for (var repeat = 0; repeat < _options.MaximumCrossPointRepeats; repeat++)
//             {
//                 var anomaly = qualityEvaluator.FindCrossPointAnomaly(observations);
//                 if (anomaly is null)
//                 {
//                     break;
//                 }
//
//                 var pointIndex = anomaly.PointIndex;
//                 var crossPointReason = $"leave-one-out residual {anomaly.Residual:F3}, robust z {anomaly.RobustZScore:F2}, outlier ratio {anomaly.OutlierRatio:F2}";
//                 rejections.Add(new CalibrationPointRejection(
//                     pointIndex + 1, CalibrationPoints[pointIndex], attempts[pointIndex],
//                     "cross-point-structure", [crossPointReason], anomaly.Residual));
//                 logger.LogWarning(
//                     "Calibration point {PointIndex} is spatially inconsistent ({Reason}); repeating only this point.",
//                     pointIndex + 1, crossPointReason);
//
//                 var measured = await MeasureCalibrationPointAsync(
//                     provider, benchmark, pointIndex, attempts, measurements, rejections,
//                     screenWidth, screenHeight, true, cancellationToken);
//                 if (measured is null)
//                 {
//                     return null;
//                 }
//
//                 observations[pointIndex] = measured.Value.Observation;
//                 calibrationRawCount += measured.Value.RawSampleCount;
//             }
//
//             var remainingAnomaly = qualityEvaluator.FindCrossPointAnomaly(observations);
//             if (remainingAnomaly is not null)
//             {
//                 throw new InvalidOperationException(
//                     $"Calibration point {remainingAnomaly.PointIndex + 1} remained spatially inconsistent after {_options.MaximumCrossPointRepeats} repeats.");
//             }
//
//             var affine = RegressionCalibrationModel.FitAffine(observations);
//             var polynomial = RegressionCalibrationModel.FitPolynomial2(observations);
//             var validation = new List<ValidationSample>();
//             var validationRaw = new List<RawGazeSample>();
//             var validationDurationSeconds = 0d;
//             for (var index = 0; index < ValidationPoints.Length; index++)
//             {
//                 var acquired = await AcquirePointAsync(
//                     provider, benchmark, ValidationPoints[index],
//                     $"Validation {index + 1}/{ValidationPoints.Length}", 1,
//                     screenWidth, screenHeight, cancellationToken);
//                 if (acquired is null)
//                 {
//                     return null;
//                 }
//
//                 validationDurationSeconds += acquired.Value.CollectionDurationSeconds;
//                 validationRaw.AddRange(acquired.Value.Samples);
//                 validation.AddRange(acquired.Value.Samples.Select(sample => new ValidationSample(ValidationPoints[index], sample)));
//             }
//
//             var affineMetrics = CalibrationMetrics.Calculate(affine, validation, screenWidth, screenHeight);
//             var polynomialMetrics = CalibrationMetrics.Calculate(polynomial, validation, screenWidth, screenHeight);
//             var improvement = (affineMetrics.MeanPixelError - polynomialMetrics.MeanPixelError) / affineMetrics.MeanPixelError;
//             var usePolynomial = double.IsFinite(improvement)
//                 && improvement >= _options.PolynomialMinimumMeanImprovement
//                 && polynomialMetrics.P95PixelError <= affineMetrics.P95PixelError;
//             var selected = usePolynomial ? polynomial  affine;
//             var reason = usePolynomial
//                 ? $"Polynomial reduced validation mean error by {improvement:P1} without increasing P95."
//                  $"Affine retained polynomial mean improvement {improvement:P1} did not meet the configured validation rule.";
//             var validValidation = validationRaw.Count(sample => sample.IsValid && sample.YawRadians.HasValue && sample.PitchRadians.HasValue);
//             var orderedLatencies = validationRaw.Select(sample => sample.InferenceLatencyMilliseconds).Order().ToArray();
//             var validationPass = new ValidationPassMetrics(
//                 validationRaw.Count,
//                 validValidation,
//                 validationRaw.Count == 0 ? 100  (validationRaw.Count - validValidation) * 100d / validationRaw.Count,
//                 validationDurationSeconds,
//                 validationDurationSeconds <= 0 ? 0  validationRaw.Count / validationDurationSeconds,
//                 orderedLatencies.Length == 0 ? 0  orderedLatencies.Average(),
//                 orderedLatencies.Length == 0 ? 0  CalibrationMetrics.Percentile(orderedLatencies, 0.95));
//             var quality = new CalibrationQualitySummary(
//                 rejections.Select(rejection => rejection.PointIndex).Distinct().Count(),
//                 Math.Max(0, measurements.Count - CalibrationPoints.Length),
//                 rejections,
//                 measurements,
//                 observations.Select(observation => observation.AcceptedSampleCount).ToArray());
//
//             logger.LogInformation(
//                 "Calibration selected {Model}. Affine mean/P95 {AffineMean:F1}/{AffineP95:F1}px; polynomial {PolynomialMean:F1}/{PolynomialP95:F1}px. Rejected points {Rejected}; repeats {Repeats}.",
//                 selected.ModelId, affineMetrics.MeanPixelError, affineMetrics.P95PixelError,
//                 polynomialMetrics.MeanPixelError, polynomialMetrics.P95PixelError,
//                 quality.AutomaticallyRejectedPointCount, quality.RepeatedMeasurementCount);
//
//             return new CalibrationRunResult(
//                 selected,
//                 new ModelComparison(selected.ModelId, affineMetrics, polynomialMetrics, reason),
//                 observations,
//                 calibrationRawCount,
//                 validationRaw.Count,
//                 quality,
//                 validationPass);
//         }
//         finally
//         {
//             await windows.CloseAsync(WindowName);
//         }
//     }
//
//     private async Task<MeasuredCalibrationPoint?> MeasureCalibrationPointAsync(
//         IEyeTrackingProvider provider,
//         RuntimeBenchmark benchmark,
//         int pointIndex,
//         int[] attempts,
//         ICollection<CalibrationPointMeasurement> measurements,
//         ICollection<CalibrationPointRejection> rejections,
//         int screenWidth,
//         int screenHeight,
//         bool crossPointRepeat,
//         CancellationToken cancellationToken)
//     {
//         var rawSampleCount = 0;
//         for (var localAttempt = 0; localAttempt < _options.MaximumMeasurementAttemptsPerPoint; localAttempt++)
//         {
//             attempts[pointIndex]++;
//             var stage = crossPointRepeat || attempts[pointIndex] > 1
//                 ? $"Repeat calibration point {pointIndex + 1}/{CalibrationPoints.Length}"
//                  $"Calibration {pointIndex + 1}/{CalibrationPoints.Length}";
//             var acquired = await AcquirePointAsync(
//                 provider, benchmark, CalibrationPoints[pointIndex], stage, attempts[pointIndex],
//                 screenWidth, screenHeight, cancellationToken);
//             if (acquired is null)
//             {
//                 return null;
//             }
//
//             rawSampleCount += acquired.Value.Samples.Count;
//             var quality = qualityEvaluator.EvaluateMeasurement(
//                 pointIndex + 1, CalibrationPoints[pointIndex], attempts[pointIndex], acquired.Value.Samples);
//             measurements.Add(quality);
//             if (quality.Accepted)
//             {
//                 return new MeasuredCalibrationPoint(
//                     CalibrationQualityEvaluator.Aggregate(CalibrationPoints[pointIndex], acquired.Value.Samples),
//                     rawSampleCount);
//             }
//
//             rejections.Add(new CalibrationPointRejection(
//                 pointIndex + 1, CalibrationPoints[pointIndex], attempts[pointIndex],
//                 "within-point-quality", quality.RejectionReasons, null));
//             logger.LogWarning(
//                 "Calibration point {PointIndex} rejected on attempt {Attempt} {Reasons}. Repeating only this point.",
//                 pointIndex + 1, attempts[pointIndex], string.Join("; ", quality.RejectionReasons));
//         }
//
//         throw new InvalidOperationException(
//             $"Calibration point {pointIndex + 1} failed quality control after {_options.MaximumMeasurementAttemptsPerPoint} consecutive measurements.");
//     }
//
//     private async Task<AcquisitionResult?> AcquirePointAsync(
//         IEyeTrackingProvider provider,
//         RuntimeBenchmark benchmark,
//         ScreenPoint point,
//         string stage,
//         int attempt,
//         int screenWidth,
//         int screenHeight,
//         CancellationToken cancellationToken)
//     {
//         using var targetCanvas = CreateTargetCanvas(point, stage, attempt, screenWidth, screenHeight);
//         await windows.ShowAsync(WindowName, targetCanvas);
//         logger.LogInformation("Target submitted and UI pump acknowledged {Stage}, measurement {Attempt}.", stage, attempt);
//         await Task.Delay(400, cancellationToken);
//         if (windows.ReadKey() is 27 or 'q' or 'Q')
//         {
//             return null;
//         }
//
//         var stabilizationStarted = Stopwatch.GetTimestamp();
//         var stabilization = TimeSpan.FromMilliseconds(_options.StabilizationMilliseconds);
//         while (Stopwatch.GetElapsedTime(stabilizationStarted) < stabilization)
//         {
//             var processed = await GetNextResponsiveAsync(provider, cancellationToken);
//             if (processed is null)
//             {
//                 return null;
//             }
//
//             using (processed)
//             {
//                 benchmark.Observe(processed.Sample.Raw);
//             }
//         }
//
//         var samples = new List<RawGazeSample>();
//         var collectionStarted = Stopwatch.GetTimestamp();
//         var collectionDuration = TimeSpan.FromMilliseconds(_options.CollectionMilliseconds);
//         while (Stopwatch.GetElapsedTime(collectionStarted) < collectionDuration)
//         {
//             var processed = await GetNextResponsiveAsync(provider, cancellationToken);
//             if (processed is null)
//             {
//                 return null;
//             }
//
//             using (processed)
//             {
//                 benchmark.Observe(processed.Sample.Raw);
//                 samples.Add(processed.Sample.Raw);
//             }
//         }
//
//         return new AcquisitionResult(samples, Stopwatch.GetElapsedTime(collectionStarted).TotalSeconds);
//     }
//
//     private async Task<ProcessedTrackingFrame?> GetNextResponsiveAsync(
//         IEyeTrackingProvider provider,
//         CancellationToken cancellationToken)
//     {
//         var processingTask = Task.Run(async () => await provider.GetNextAsync(cancellationToken), cancellationToken);
//         var cancelRequested = false;
//         while (!processingTask.IsCompleted)
//         {
//             var key = windows.ReadKey();
//             cancelRequested |= key is 27 or 'q' or 'Q';
//             // Finish/dispose the in-flight frame before leaving, even on cancellation.
//             await Task.Delay(15);
//         }
//
//         var processed = await processingTask;
//         if (!cancelRequested)
//         {
//             var key = windows.ReadKey();
//             cancelRequested = key is 27 or 'q' or 'Q';
//         }
//         if (!cancelRequested)
//         {
//             return processed;
//         }
//
//         processed.Dispose();
//         return null;
//     }
//
//     private static Mat CreateTargetCanvas(ScreenPoint point, string stage, int attempt, int width, int height)
//     {
//         var background = attempt > 1 ? new Scalar(20, 20, 55)  Scalar.Black;
//         var canvas = new Mat(new Size(width, height), MatType.CV_8UC3, background);
//         var center = new Point((int)(point.X * width), (int)(point.Y * height));
//         Cv2.Circle(canvas, center, 30, Scalar.White, -1, LineTypes.AntiAlias);
//         Cv2.Circle(canvas, center, 10, Scalar.Red, -1, LineTypes.AntiAlias);
//         var firstLineY = point.Y < 0.5 ? height - 75  55;
//         var secondLineY = point.Y < 0.5 ? height - 35  95;
//         Cv2.PutText(canvas, $"{stage}  |  Keep looking at the target", new Point(40, firstLineY), HersheyFonts.HersheySimplex, 1, Scalar.White, 2);
//         Cv2.PutText(canvas, $"Measurement {attempt}  |  Esc to cancel", new Point(40, secondLineY), HersheyFonts.HersheySimplex, 0.7, Scalar.Gray, 1);
//         return canvas;
//     }
//
//     private readonly record struct AcquisitionResult(IReadOnlyList<RawGazeSample> Samples, double CollectionDurationSeconds);
//
//     private readonly record struct MeasuredCalibrationPoint(CalibrationObservation Observation, int RawSampleCount);
// }
