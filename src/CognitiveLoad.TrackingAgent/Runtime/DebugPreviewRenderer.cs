// archived native agent, браузерний модуль працює окремо
// using CognitiveLoad.TrackingAgent.Tracking;
// using OpenCvSharp;
//
// namespace CognitiveLoad.TrackingAgent.Runtime;
//
// internal static class DebugPreviewRenderer
// {
//     public const string WindowName = "Cognitive Load - Webcam Gaze Spike";
//
//     public static Mat Render(
//         ProcessedTrackingFrame processed,
//         RuntimeBenchmark benchmark,
//         StabilityRecorder stability,
//         string? banner = null)
//     {
//         var preview = processed.Frame.Image.Clone();
//         var sample = processed.Sample;
//         if (sample.Raw.Face is { } face)
//         {
//             Cv2.Rectangle(preview, face.BoundingBox, sample.Raw.IsValid ? Scalar.LimeGreen  Scalar.OrangeRed, 2);
//             if (sample.Raw.YawRadians.HasValue && sample.Raw.PitchRadians.HasValue)
//             {
//                 DrawGazeVector(preview, face.BoundingBox, sample.Raw.YawRadians.Value, sample.Raw.PitchRadians.Value);
//             }
//         }
//
//         DrawStatus(preview, sample, stability);
//         DrawScreenMap(preview, sample.Calibrated);
//         if (!string.IsNullOrWhiteSpace(banner))
//         {
//             Cv2.Rectangle(preview, new Rect(0, 0, preview.Width, 85), Scalar.Black, -1);
//             Cv2.PutText(preview, banner, new Point(30, 55), HersheyFonts.HersheySimplex, 1.1, Scalar.Yellow, 3, LineTypes.AntiAlias);
//         }
//         return preview;
//     }
//
//     private static void DrawGazeVector(Mat image, Rect face, double yaw, double pitch)
//     {
//         var origin = new Point(face.X + face.Width / 2, face.Y + face.Height / 2);
//         const double length = 100;
//         var endpoint = new Point(
//             origin.X - (int)(length * Math.Sin(yaw) * Math.Cos(pitch)),
//             origin.Y - (int)(length * Math.Sin(pitch)));
//         Cv2.ArrowedLine(image, origin, endpoint, Scalar.Yellow, 3, LineTypes.AntiAlias, 0, 0.2);
//     }
//
//     private static void DrawStatus(Mat image, EyeTrackingSample sample, StabilityRecorder stability)
//     {
//         var lines = new List<string>
//         {
//             $"Tracking {(sample.Raw.IsValid ? "valid"  sample.Raw.InvalidReason)}  confidence {sample.Raw.FaceConfidence ?? 0:F2}",
//             $"Inference {sample.Raw.InferenceLatencyMilliseconds:F1} ms",
//             sample.Raw.IsValid
//                 ? $"Raw yaw/pitch {sample.Raw.YawRadians * 180 / Math.PI:F1} / {sample.Raw.PitchRadians * 180 / Math.PI:F1} deg"
//                  "Raw yaw/pitch unavailable",
//             sample.Calibrated is null
//                 ? "Screen point not calibrated"
//                  $"Screen {sample.Calibrated.NormalizedX:F3}, {sample.Calibrated.NormalizedY:F3}  zone {sample.Calibrated.Zone3X3}",
//             "C calibrate | Q quit | 1 normal | 2 low light | 3 head turn | 4 distance | 5 glasses | 6 face loss",
//             stability.ActiveCondition is null ? "Stability condition none"  $"Recording 10 s {stability.ActiveCondition}"
//         };
//
//         for (var index = 0; index < lines.Count; index++)
//         {
//             Cv2.PutText(image, lines[index], new Point(15, 30 + index * 25), HersheyFonts.HersheySimplex, 0.58, Scalar.White, 2);
//             Cv2.PutText(image, lines[index], new Point(15, 30 + index * 25), HersheyFonts.HersheySimplex, 0.58, Scalar.Black, 1);
//         }
//     }
//
//     private static void DrawScreenMap(Mat image, CalibratedGazeSample? calibrated)
//     {
//         var mapWidth = Math.Min(260, image.Width / 3);
//         var mapHeight = Math.Min(150, image.Height / 3);
//         var map = new Rect(image.Width - mapWidth - 15, image.Height - mapHeight - 15, mapWidth, mapHeight);
//         Cv2.Rectangle(image, map, Scalar.White, 2);
//         if (calibrated is null)
//         {
//             return;
//         }
//
//         var point = new Point(
//             map.X + (int)(calibrated.NormalizedX * map.Width),
//             map.Y + (int)(calibrated.NormalizedY * map.Height));
//         Cv2.Circle(image, point, 7, calibrated.IsValid ? Scalar.LimeGreen  Scalar.Red, -1, LineTypes.AntiAlias);
//     }
// }
