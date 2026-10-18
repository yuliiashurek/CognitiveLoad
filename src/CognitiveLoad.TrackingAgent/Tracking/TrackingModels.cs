// archived native agent, браузерний модуль працює окремо
// using OpenCvSharp;
//
// namespace CognitiveLoad.TrackingAgent.Tracking;
//
// public sealed record CapturedFrame(
//     long SequenceNumber,
//     DateTimeOffset CapturedAt,
//     Mat Image, long MonotonicMicroseconds = 0)  IDisposable
// {
//     public void Dispose() => Image.Dispose();
// }
//
// public sealed record FaceObservation(
//     Rect BoundingBox,
//     float Confidence);
//
// public sealed record RawGazeSample(
//     long FrameSequenceNumber,
//     DateTimeOffset CapturedAt,
//     bool IsValid,
//     double? YawRadians,
//     double? PitchRadians,
//     double? FaceConfidence,
//     FaceObservation? Face,
//     string ModelId,
//     double InferenceLatencyMilliseconds,
//     string? InvalidReason);
//
// public sealed record CalibratedGazeSample(
//     double NormalizedX,
//     double NormalizedY,
//     string Quadrant2X2,
//     string Zone3X3,
//     string CalibrationModelId,
//     bool IsValid,
//     double Confidence);
//
// public sealed record EyeTrackingSample(
//     RawGazeSample Raw,
//     CalibratedGazeSample? Calibrated);
//
// public sealed record ProcessedTrackingFrame(
//     CapturedFrame Frame,
//     EyeTrackingSample Sample)  IDisposable
// {
//     public void Dispose() => Frame.Dispose();
// }
//
// public sealed record ScreenPoint(double X, double Y);
//
// public sealed record CalibrationObservation(
//     ScreenPoint Target,
//     double MedianYawRadians,
//     double MedianPitchRadians,
//     int AcceptedSampleCount,
//     int RejectedSampleCount);
//
// public sealed record CalibrationPointMeasurement(
//     int PointIndex,
//     ScreenPoint Target,
//     int Attempt,
//     int TotalSampleCount,
//     int ValidSampleCount,
//     int TrackingLossCount,
//     double ValidSampleFraction,
//     double MeanConfidence,
//     double MedianConfidence,
//     double YawStandardDeviationRadians,
//     double PitchStandardDeviationRadians,
//     double CombinedMadRadians,
//     double TemporalDriftRadians,
//     bool Accepted,
//     IReadOnlyList<string> RejectionReasons);
//
// public sealed record CalibrationPointRejection(
//     int PointIndex,
//     ScreenPoint Target,
//     int Attempt,
//     string Check,
//     IReadOnlyList<string> Reasons,
//     double? LeaveOneOutResidual);
//
// public sealed record CalibrationQualitySummary(
//     int AutomaticallyRejectedPointCount,
//     int RepeatedMeasurementCount,
//     IReadOnlyList<CalibrationPointRejection> Rejections,
//     IReadOnlyList<CalibrationPointMeasurement> Measurements,
//     IReadOnlyList<int> FinalSamplesPerPoint);
//
// public sealed record ValidationSample(
//     ScreenPoint Target,
//     RawGazeSample Raw);
//
// public sealed record ErrorMetrics(
//     int SampleCount,
//     double MeanPixelError,
//     double MedianPixelError,
//     double P90PixelError,
//     double P95PixelError,
//     double MeanNormalizedError,
//     double Quadrant2X2Accuracy,
//     double Zone3X3Accuracy);
//
// public sealed record RuntimeMetrics(
//     int CapturedFrames,
//     int InferenceAttempts,
//     int ValidSamples,
//     long DroppedFrames,
//     double DurationSeconds,
//     double CaptureFps,
//     double ProcessedSamplesPerSecond,
//     double MeanInferenceLatencyMilliseconds,
//     double P95InferenceLatencyMilliseconds,
//     double ProcessCpuPercent,
//     long WorkingSetBytes,
//     double TrackingDropoutPercent);
//
// public sealed record ModelComparison(
//     string SelectedModelId,
//     ErrorMetrics Affine,
//     ErrorMetrics Polynomial,
//     string SelectionReason);
//
// public sealed record ValidationPassMetrics(
//     int TotalSampleCount,
//     int ValidSampleCount,
//     double TrackingDropoutPercent,
//     double DurationSeconds,
//     double ProcessedSamplesPerSecond,
//     double MeanInferenceLatencyMilliseconds,
//     double P95InferenceLatencyMilliseconds);
//
// public sealed record StabilityConditionResult(
//     string Condition,
//     int SampleCount,
//     double TrackingDropoutPercent,
//     double MeanFaceConfidence);
//
// public sealed record TrackingSpikeReport(
//     DateTimeOffset StartedAt,
//     DateTimeOffset FinishedAt,
//     int RequestedWidth,
//     int RequestedHeight,
//     double RequestedFps,
//     int CapturedWidth,
//     int CapturedHeight,
//     double CapturedFps,
//     string FaceModelId,
//     string GazeModelId,
//     int CalibrationRawSampleCount,
//     int CalibrationObservationCount,
//     int ValidationRawSampleCount,
//     ModelComparison? CalibrationComparison,
//     string? CalibrationModelType,
//     CalibrationQualitySummary? CalibrationQuality,
//     ValidationPassMetrics? ValidationPass,
//     RuntimeMetrics Runtime,
//     IReadOnlyList<CalibrationObservation> CalibrationObservations,
//     IReadOnlyList<StabilityConditionResult> StabilityConditions,
//     IReadOnlyList<string> Notes);
