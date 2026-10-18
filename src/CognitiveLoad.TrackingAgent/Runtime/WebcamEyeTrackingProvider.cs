// archived native agent, браузерний модуль працює окремо
// using CognitiveLoad.TrackingAgent.Calibration;
// using CognitiveLoad.TrackingAgent.Tracking;
//
// namespace CognitiveLoad.TrackingAgent.Runtime;
//
// public sealed class WebcamEyeTrackingProvider(
//     IFrameSource frameSource,
//     IGazeEstimator gazeEstimator)  IEyeTrackingProvider
// {
//     private IGazeCalibrationModel? _calibration;
//
//     public IFrameSource FrameSource => frameSource;
//
//     public Task StartAsync(CancellationToken cancellationToken) =>
//         frameSource.StartAsync(cancellationToken);
//
//     public async ValueTask<ProcessedTrackingFrame> GetNextAsync(CancellationToken cancellationToken)
//     {
//         var frame = await frameSource.ReadLatestAsync(cancellationToken);
//         try
//         {
//             var raw = gazeEstimator.Estimate(frame);
//             var calibrated = Calibrate(raw);
//             return new ProcessedTrackingFrame(frame, new EyeTrackingSample(raw, calibrated));
//         }
//         catch
//         {
//             frame.Dispose();
//             throw;
//         }
//     }
//
//     public void SetCalibration(IGazeCalibrationModel? calibration) =>
//         _calibration = calibration;
//
//     private CalibratedGazeSample? Calibrate(RawGazeSample raw)
//     {
//         if (_calibration is null || !raw.IsValid || !raw.YawRadians.HasValue || !raw.PitchRadians.HasValue)
//         {
//             return null;
//         }
//
//         var predicted = _calibration.Predict(raw.YawRadians.Value, raw.PitchRadians.Value);
//         var inPlausibleRange = predicted.X is >= -0.25 and <= 1.25 && predicted.Y is >= -0.25 and <= 1.25;
//         var clamped = new ScreenPoint(Math.Clamp(predicted.X, 0, 1), Math.Clamp(predicted.Y, 0, 1));
//         var confidence = inPlausibleRange ? raw.FaceConfidence ?? 0  0;
//         return new CalibratedGazeSample(
//             clamped.X,
//             clamped.Y,
//             ZoneClassifier.Quadrant2X2(clamped),
//             ZoneClassifier.Zone3X3(clamped),
//             _calibration.ModelId,
//             inPlausibleRange,
//             confidence);
//     }
//
//     public ValueTask DisposeAsync() => ValueTask.CompletedTask;
// }
