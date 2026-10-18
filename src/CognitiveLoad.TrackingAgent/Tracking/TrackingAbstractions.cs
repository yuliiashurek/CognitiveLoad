// archived native agent, браузерний модуль працює окремо
// using OpenCvSharp;
//
// namespace CognitiveLoad.TrackingAgent.Tracking;
//
// public interface IFrameSource  IAsyncDisposable
// {
//     int CapturedWidth { get; }
//
//     int CapturedHeight { get; }
//
//     double CapturedFps { get; }
//
//     long CapturedFrameCount { get; }
//
//     long DroppedFrameCount { get; }
//
//     Task StartAsync(CancellationToken cancellationToken);
//
//     ValueTask<CapturedFrame> ReadLatestAsync(CancellationToken cancellationToken);
// }
//
// public interface IGazeEstimator  IDisposable
// {
//     string ModelId { get; }
//
//     RawGazeSample Estimate(CapturedFrame frame);
// }
//
// public interface IGazeCalibrationModel
// {
//     string ModelId { get; }
//
//     ScreenPoint Predict(double yawRadians, double pitchRadians);
// }
//
// public interface IEyeTrackingProvider  IAsyncDisposable
// {
//     IFrameSource FrameSource { get; }
//
//     Task StartAsync(CancellationToken cancellationToken);
//
//     ValueTask<ProcessedTrackingFrame> GetNextAsync(CancellationToken cancellationToken);
//
//     void SetCalibration(IGazeCalibrationModel? calibration);
// }
