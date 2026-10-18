// archived native agent, браузерний модуль працює окремо
// using CognitiveLoad.TrackingAgent.Configuration;
// using CognitiveLoad.TrackingAgent.Tracking;
// using Microsoft.Extensions.Options;
// using OpenCvSharp;
//
// namespace CognitiveLoad.TrackingAgent.Capture;
//
// public sealed class OpenCvFrameSource(
//     IOptions<TrackingAgentOptions> options,
//     ILogger<OpenCvFrameSource> logger)  IFrameSource
// {
//     private readonly TrackingAgentOptions _options = options.Value;
//     private readonly Lock _gate = new();
//     private readonly SemaphoreSlim _frameAvailable = new(0, 1);
//     private VideoCapture? _capture;
//     private CapturedFrame? _latest;
//     private CancellationTokenSource? _captureCancellation;
//     private Task? _captureTask;
//     private long _sequence;
//     private long _captured;
//     private long _dropped;
//
//     public int CapturedWidth { get; private set; }
//
//     public int CapturedHeight { get; private set; }
//
//     public double CapturedFps { get; private set; }
//
//     public long CapturedFrameCount => Interlocked.Read(ref _captured);
//
//     public long DroppedFrameCount => Interlocked.Read(ref _dropped);
//
//     public Task StartAsync(CancellationToken cancellationToken)
//     {
//         ObjectDisposedException.ThrowIf(_captureCancellation is not null, this);
//
//         _capture = new VideoCapture(_options.CameraIndex, VideoCaptureAPIs.MSMF);
//         if (!_capture.IsOpened())
//         {
//             _capture.Dispose();
//             _capture = new VideoCapture(_options.CameraIndex);
//         }
//
//         if (!_capture.IsOpened())
//         {
//             throw new InvalidOperationException($"Cannot open webcam index {_options.CameraIndex}.");
//         }
//
//         _capture.Set(VideoCaptureProperties.FrameWidth, _options.RequestedWidth);
//         _capture.Set(VideoCaptureProperties.FrameHeight, _options.RequestedHeight);
//         _capture.Set(VideoCaptureProperties.Fps, _options.RequestedFps);
//         _capture.Set(VideoCaptureProperties.BufferSize, 1);
//
//         CapturedWidth = (int)_capture.Get(VideoCaptureProperties.FrameWidth);
//         CapturedHeight = (int)_capture.Get(VideoCaptureProperties.FrameHeight);
//         CapturedFps = _capture.Get(VideoCaptureProperties.Fps);
//
//         logger.LogInformation(
//             "Webcam {CameraIndex} requested {RequestedWidth}x{RequestedHeight}@{RequestedFps:F1}, captured {Width}x{Height}@{Fps:F1}.",
//             _options.CameraIndex,
//             _options.RequestedWidth,
//             _options.RequestedHeight,
//             _options.RequestedFps,
//             CapturedWidth,
//             CapturedHeight,
//             CapturedFps);
//
//         _captureCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
//         _captureTask = Task.Run(() => CaptureLoop(_captureCancellation.Token), CancellationToken.None);
//         return Task.CompletedTask;
//     }
//
//     public async ValueTask<CapturedFrame> ReadLatestAsync(CancellationToken cancellationToken)
//     {
//         while (true)
//         {
//             await _frameAvailable.WaitAsync(cancellationToken);
//             lock (_gate)
//             {
//                 if (_latest is null)
//                 {
//                     continue;
//                 }
//
//                 var frame = _latest;
//                 _latest = null;
//                 return frame;
//             }
//         }
//     }
//
//     private void CaptureLoop(CancellationToken cancellationToken)
//     {
//         while (!cancellationToken.IsCancellationRequested)
//         {
//             var image = new Mat();
//             if (_capture is null || !_capture.Read(image) || image.Empty())
//             {
//                 image.Dispose();
//                 Thread.Sleep(10);
//                 continue;
//             }
//
//             if (_options.MirrorPreview)
//             {
//                 Cv2.Flip(image, image, FlipMode.Y);
//             }
//
//             var frame = new CapturedFrame(
//                 Interlocked.Increment(ref _sequence),
//                 DateTimeOffset.UtcNow,
//                 image,
//                 Telemetry.ProducerHttpClient.MonotonicUs());
//             Interlocked.Increment(ref _captured);
//
//             lock (_gate)
//             {
//                 if (_latest is not null)
//                 {
//                     _latest.Dispose();
//                     Interlocked.Increment(ref _dropped);
//                 }
//
//                 _latest = frame;
//                 if (_frameAvailable.CurrentCount == 0)
//                 {
//                     _frameAvailable.Release();
//                 }
//             }
//         }
//     }
//
//     public async ValueTask DisposeAsync()
//     {
//         if (_captureCancellation is not null)
//         {
//             await _captureCancellation.CancelAsync();
//         }
//
//         if (_captureTask is not null)
//         {
//             await _captureTask;
//         }
//
//         lock (_gate)
//         {
//             _latest?.Dispose();
//             _latest = null;
//         }
//
//         _capture?.Release();
//         _capture?.Dispose();
//         _captureCancellation?.Dispose();
//         _frameAvailable.Dispose();
//     }
// }
