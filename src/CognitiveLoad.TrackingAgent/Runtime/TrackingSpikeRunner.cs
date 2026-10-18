// archived native agent, браузерний модуль працює окремо
// using System.Diagnostics;
// using CognitiveLoad.TrackingAgent.Calibration;
// using CognitiveLoad.TrackingAgent.Configuration;
// using CognitiveLoad.TrackingAgent.Tracking;
// using Microsoft.Extensions.Options;
// using OpenCvSharp;
//
// namespace CognitiveLoad.TrackingAgent.Runtime;
//
// public sealed class TrackingSpikeRunner(
//     IEyeTrackingProvider provider,
//     CalibrationRunner calibrationRunner,
//     TrackingReportWriter reportWriter,
//     HighGuiDispatcher windows,
//     IOptions<TrackingAgentOptions> options,
//     ILogger<TrackingSpikeRunner> logger)
// {
//     private readonly TrackingAgentOptions _options = options.Value;
//
//     public async Task RunAsync(CancellationToken cancellationToken)
//     {
//         if (_options.DisplayDiagnosticOnly)
//         {
//             await windows.InvokeAsync(() => Cv2.NamedWindow(DebugPreviewRenderer.WindowName, WindowFlags.AutoSize));
//             try
//             {
//                 await ShowCalibrationCountdownAsync(cancellationToken);
//                 await calibrationRunner.RunDisplayDiagnosticAsync(cancellationToken);
//                 logger.LogInformation("Display-only diagnostic completed. No camera opened; no calibration metrics generated.");
//             }
//             finally { await windows.CloseAsync(DebugPreviewRenderer.WindowName); }
//             return;
//         }
//
//         var screen = (
//             Width _options.CalibrationScreenWidth,
//             Height _options.CalibrationScreenHeight);
//         var benchmark = new RuntimeBenchmark();
//         var stability = new StabilityRecorder();
//         CalibrationRunResult? calibration = null;
//
//         await provider.StartAsync(cancellationToken);
//         await windows.InvokeAsync(() => Cv2.NamedWindow(DebugPreviewRenderer.WindowName, WindowFlags.AutoSize));
//         logger.LogInformation(
//             "CPU webcam gaze spike started on {ScreenWidth}x{ScreenHeight} screen. Press C to calibrate and Q to finish.",
//             screen.Width,
//             screen.Height);
//
//         try
//         {
//             if (_options.AutoStartCalibration)
//             {
//                 await ShowCalibrationCountdownAsync(cancellationToken);
//                 calibration = await calibrationRunner.RunAsync(
//                     provider,
//                     benchmark,
//                     screen.Width,
//                     screen.Height,
//                     cancellationToken);
//                 if (calibration is not null)
//                 {
//                     provider.SetCalibration(calibration.SelectedModel);
//                 }
//
//                 if (_options.ExitAfterAutoCalibration)
//                 {
//                     logger.LogInformation("Automatic calibration and validation completed; saving the report and exiting.");
//                     return;
//                 }
//             }
//
//             while (!cancellationToken.IsCancellationRequested)
//             {
//                 using var processed = await provider.GetNextAsync(cancellationToken);
//                 benchmark.Observe(processed.Sample.Raw);
//                 stability.Observe(processed.Sample.Raw);
//
//                 if (_options.PreviewEnabled)
//                 {
//                     using var preview = DebugPreviewRenderer.Render(processed, benchmark, stability);
//                     await windows.ShowAsync(DebugPreviewRenderer.WindowName, preview);
//                 }
//
//                 var key = windows.ReadKey();
//                 if (key is 'q' or 'Q' or 27)
//                 {
//                     break;
//                 }
//
//                 if (key is 'c' or 'C')
//                 {
//                     calibration = await calibrationRunner.RunAsync(
//                         provider,
//                         benchmark,
//                         screen.Width,
//                         screen.Height,
//                         cancellationToken);
//                     if (calibration is not null)
//                     {
//                         provider.SetCalibration(calibration.SelectedModel);
//                     }
//                     continue;
//                 }
//
//                 var condition = ConditionForKey(key);
//                 if (condition is not null)
//                 {
//                     stability.Start(condition);
//                     logger.LogInformation("Recording stability condition {Condition} for 10 seconds.", condition);
//                 }
//             }
//         }
//         finally
//         {
//             stability.FinishActive();
//             await windows.CloseAsync(DebugPreviewRenderer.WindowName);
//             var runtime = benchmark.Complete(provider.FrameSource);
//             var report = new TrackingSpikeReport(
//                 benchmark.StartedAt,
//                 DateTimeOffset.UtcNow,
//                 _options.RequestedWidth,
//                 _options.RequestedHeight,
//                 _options.RequestedFps,
//                 provider.FrameSource.CapturedWidth,
//                 provider.FrameSource.CapturedHeight,
//                 provider.FrameSource.CapturedFps,
//                 _options.FaceModelId,
//                 _options.GazeModelId,
//                 calibration?.CalibrationRawSampleCount ?? 0,
//                 calibration?.Observations.Count ?? 0,
//                 calibration?.ValidationRawSampleCount ?? 0,
//                 calibration?.Comparison,
//                 calibration?.SelectedModel.ModelId,
//                 calibration?.Quality,
//                 calibration?.ValidationPass,
//                 runtime,
//                 calibration?.Observations ?? [],
//                 stability.Results,
//                 BuildNotes(calibration, stability));
//             var path = await reportWriter.WriteAsync(report, CancellationToken.None);
//             LogSummary(report, path);
//         }
//     }
//
//     private async Task ShowCalibrationCountdownAsync(CancellationToken cancellationToken)
//     {
//         // A camera stall must never skip a number or consume a target's display time.
//         for (var remaining = _options.StartupCountdownSeconds; remaining > 0; remaining--)
//         {
//             using var preview = new Mat(new Size(960, 540), MatType.CV_8UC3, Scalar.Black);
//             Cv2.PutText(
//                 preview,
//                 $"Calibration starts in {remaining}",
//                 new Point(80, 240),
//                 HersheyFonts.HersheySimplex,
//                 1.5,
//                 Scalar.Yellow,
//                 2,
//                 LineTypes.AntiAlias);
//             await windows.ShowAsync(DebugPreviewRenderer.WindowName, preview);
//             logger.LogInformation("Countdown {Remaining} UI pump acknowledged.", remaining);
//             await Task.Delay(1000, cancellationToken);
//             if (windows.ReadKey() is 27 or 'q' or 'Q')
//             {
//                 throw new OperationCanceledException("Countdown cancelled by user.");
//             }
//         }
//     }
//
//     private static string? ConditionForKey(int key) => key switch
//     {
//         '1' => "normal-lighting",
//         '2' => "lower-lighting",
//         '3' => "small-head-turn",
//         '4' => "forward-back-position-change",
//         '5' => "glasses-if-available",
//         '6' => "face-loss-and-return",
//         _ => null
//     };
//
//     private static IReadOnlyList<string> BuildNotes(
//         CalibrationRunResult? calibration,
//         StabilityRecorder stability)
//     {
//         var notes = new List<string>
//         {
//             "CPUExecutionProvider only; DirectML/CUDA/WinML were not enabled.",
//             "Webcam frames were processed in memory and were not persisted or sent to a server.",
//             "Yaw/pitch are raw model outputs. Normalized screen coordinates are separate calibration outputs.",
//             "No pupil diameter or relative pupil feature was produced.",
//             "Capture uses a latest-frame buffer; overwritten unread frames are counted as dropped."
//         };
//         if (calibration is null)
//         {
//             notes.Add("Calibration was not completed during this run.");
//         }
//         if (stability.Results.Count == 0)
//         {
//             notes.Add("No labeled stability condition was recorded during this run.");
//         }
//         return notes;
//     }
//
//     private void LogSummary(TrackingSpikeReport report, string path)
//     {
//         logger.LogInformation(
//             "Spike complete {Processed:F1} samples/s, inference mean/P95 {Mean:F1}/{P95:F1} ms, dropout {Dropout:F1}%, CPU {Cpu:F1}%, RAM {Ram:F1} MB. Report {Path}",
//             report.Runtime.ProcessedSamplesPerSecond,
//             report.Runtime.MeanInferenceLatencyMilliseconds,
//             report.Runtime.P95InferenceLatencyMilliseconds,
//             report.Runtime.TrackingDropoutPercent,
//             report.Runtime.ProcessCpuPercent,
//             report.Runtime.WorkingSetBytes / 1024d / 1024d,
//             path);
//     }
// }
