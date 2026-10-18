// archived native agent, браузерний модуль працює окремо
// using System.Diagnostics;
// using System.Runtime.InteropServices;
// using CognitiveLoad.TrackingAgent.Configuration;
// using CognitiveLoad.TrackingAgent.Tracking;
// using Microsoft.Extensions.Options;
// using Microsoft.ML.OnnxRuntime;
// using Microsoft.ML.OnnxRuntime.Tensors;
// using OpenCvSharp;
//
// namespace CognitiveLoad.TrackingAgent.Gaze;
//
// public sealed class L2CsOnnxGazeEstimator  IGazeEstimator
// {
//     private const int InputWidth = 448;
//     private const int InputHeight = 448;
//     private const int FaceDetectorWidth = 320;
//     private const int FaceDetectorHeight = 320;
//     private const int AngleBins = 90;
//     private const double BinWidthDegrees = 4;
//     private const double AngleOffsetDegrees = 180;
//     private static readonly float[] Mean = [0.485f, 0.456f, 0.406f];
//     private static readonly float[] StandardDeviation = [0.229f, 0.224f, 0.225f];
//
//     private readonly TrackingAgentOptions _options;
//     private readonly FaceDetectorYN _faceDetector;
//     private readonly InferenceSession _session;
//     private readonly string _inputName;
//     private readonly string _yawOutputName;
//     private readonly string _pitchOutputName;
//
//     public L2CsOnnxGazeEstimator(
//         IOptions<TrackingAgentOptions> options,
//         ILogger<L2CsOnnxGazeEstimator> logger)
//     {
//         _options = options.Value;
//         var faceModelPath = ModelPath.Resolve(_options.FaceModelPath);
//         var gazeModelPath = ModelPath.Resolve(_options.GazeModelPath);
//
//         _faceDetector = FaceDetectorYN.Create(
//             faceModelPath,
//             string.Empty,
//             new Size(FaceDetectorWidth, FaceDetectorHeight),
//             _options.MinimumFaceConfidence,
//             0.3f,
//             5000);
//
//         var sessionOptions = new SessionOptions
//         {
//             GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
//             ExecutionMode = ExecutionMode.ORT_SEQUENTIAL
//         };
//         sessionOptions.AppendExecutionProvider_CPU();
//         _session = new InferenceSession(gazeModelPath, sessionOptions);
//         _inputName = _session.InputMetadata.Keys.Single();
//
//         var outputs = _session.OutputMetadata.Keys.ToArray();
//         if (outputs.Length != 2)
//         {
//             throw new InvalidOperationException($"Gaze model must have two outputs; found {outputs.Length}.");
//         }
//
//         _yawOutputName = outputs.FirstOrDefault(name => name.Contains("yaw", StringComparison.OrdinalIgnoreCase)) ?? outputs[0];
//         _pitchOutputName = outputs.FirstOrDefault(name => name.Contains("pitch", StringComparison.OrdinalIgnoreCase)) ?? outputs[1];
//
//         logger.LogInformation(
//             "Loaded CPU gaze model {ModelId}. Input {InputName} [1,3,448,448], outputs {YawOutput}/{PitchOutput}.",
//             ModelId,
//             _inputName,
//             _yawOutputName,
//             _pitchOutputName);
//     }
//
//     public string ModelId => _options.GazeModelId;
//
//     public RawGazeSample Estimate(CapturedFrame frame)
//     {
//         var stopwatch = Stopwatch.StartNew();
//         using var detectorInput = new Mat();
//         Cv2.Resize(frame.Image, detectorInput, new Size(FaceDetectorWidth, FaceDetectorHeight));
//         using var detections = new Mat();
//         _faceDetector.Detect(detectorInput, detections);
//
//         var face = FindPrimaryFace(
//             detections,
//             frame.Image.Size(),
//             frame.Image.Width / (double)FaceDetectorWidth,
//             frame.Image.Height / (double)FaceDetectorHeight);
//         if (face is null)
//         {
//             stopwatch.Stop();
//             return Invalid(frame, stopwatch.Elapsed.TotalMilliseconds, "face-not-detected");
//         }
//
//         using var crop = CreateNormalizedFaceCrop(frame.Image, face.BoundingBox);
//         if (crop.Empty())
//         {
//             stopwatch.Stop();
//             return Invalid(frame, stopwatch.Elapsed.TotalMilliseconds, "empty-face-crop", face);
//         }
//
//         var tensor = Preprocess(crop);
//         var input = NamedOnnxValue.CreateFromTensor(_inputName, tensor);
//         using var results = _session.Run([input], [_yawOutputName, _pitchOutputName]);
//         var byName = results.ToDictionary(result => result.Name, StringComparer.Ordinal);
//         var yaw = DecodeRadians(byName[_yawOutputName].AsEnumerable<float>());
//         var pitch = DecodeRadians(byName[_pitchOutputName].AsEnumerable<float>());
//         stopwatch.Stop();
//
//         var valid = double.IsFinite(yaw) && double.IsFinite(pitch);
//         return new RawGazeSample(
//             frame.SequenceNumber,
//             frame.CapturedAt,
//             valid,
//             valid ? yaw  null,
//             valid ? pitch  null,
//             face.Confidence,
//             face,
//             ModelId,
//             stopwatch.Elapsed.TotalMilliseconds,
//             valid ? null  "non-finite-model-output");
//     }
//
//     private FaceObservation? FindPrimaryFace(Mat detections, Size imageSize, double scaleX, double scaleY)
//     {
//         if (detections.Empty() || detections.Rows == 0)
//         {
//             return null;
//         }
//
//         FaceObservation? best = null;
//         var rows = detections.Rows;
//         for (var row = 0; row < rows; row++)
//         {
//             var confidence = detections.At<float>(row, 14);
//             if (confidence < _options.MinimumFaceConfidence || (best is not null && confidence <= best.Confidence))
//             {
//                 continue;
//             }
//
//             var x = (int)Math.Round(detections.At<float>(row, 0) * scaleX);
//             var y = (int)Math.Round(detections.At<float>(row, 1) * scaleY);
//             var width = (int)Math.Round(detections.At<float>(row, 2) * scaleX);
//             var height = (int)Math.Round(detections.At<float>(row, 3) * scaleY);
//             var rectangle = Clamp(new Rect(x, y, width, height), imageSize);
//             if (rectangle.Width > 0 && rectangle.Height > 0)
//             {
//                 best = new FaceObservation(rectangle, confidence);
//             }
//         }
//
//         return best;
//     }
//
//     private static Mat CreateNormalizedFaceCrop(Mat image, Rect detectedFace)
//     {
//         const double expansion = 1.20;
//         var side = (int)Math.Ceiling(Math.Max(detectedFace.Width, detectedFace.Height) * expansion);
//         var centerX = detectedFace.X + detectedFace.Width / 2;
//         var centerY = detectedFace.Y + detectedFace.Height / 2;
//         var square = Clamp(new Rect(centerX - side / 2, centerY - side / 2, side, side), image.Size());
//         return square.Width > 0 && square.Height > 0 ? new Mat(image, square).Clone()  new Mat();
//     }
//
//     private static DenseTensor<float> Preprocess(Mat bgrFace)
//     {
//         using var rgb = new Mat();
//         using var resized = new Mat();
//         Cv2.CvtColor(bgrFace, rgb, ColorConversionCodes.BGR2RGB);
//         Cv2.Resize(rgb, resized, new Size(InputWidth, InputHeight), 0, 0, InterpolationFlags.Linear);
//
//         var bytes = new byte[InputWidth * InputHeight * 3];
//         Marshal.Copy(resized.Data, bytes, 0, bytes.Length);
//         var values = new float[bytes.Length];
//         var planeSize = InputWidth * InputHeight;
//         for (var pixel = 0; pixel < planeSize; pixel++)
//         {
//             var source = pixel * 3;
//             values[pixel] = (bytes[source] / 255f - Mean[0]) / StandardDeviation[0];
//             values[planeSize + pixel] = (bytes[source + 1] / 255f - Mean[1]) / StandardDeviation[1];
//             values[planeSize * 2 + pixel] = (bytes[source + 2] / 255f - Mean[2]) / StandardDeviation[2];
//         }
//
//         return new DenseTensor<float>(values, [1, 3, InputHeight, InputWidth]);
//     }
//
//     private static double DecodeRadians(IEnumerable<float> logits)
//     {
//         var values = logits.ToArray();
//         if (values.Length != AngleBins)
//         {
//             throw new InvalidOperationException($"Expected {AngleBins} gaze logits, found {values.Length}.");
//         }
//
//         var max = values.Max();
//         var sum = 0d;
//         var weighted = 0d;
//         for (var index = 0; index < values.Length; index++)
//         {
//             var probability = Math.Exp(values[index] - max);
//             sum += probability;
//             weighted += probability * index;
//         }
//
//         var degrees = weighted / sum * BinWidthDegrees - AngleOffsetDegrees;
//         return degrees * Math.PI / 180d;
//     }
//
//     private RawGazeSample Invalid(
//         CapturedFrame frame,
//         double latencyMilliseconds,
//         string reason,
//         FaceObservation? face = null) =>
//         new(
//             frame.SequenceNumber,
//             frame.CapturedAt,
//             false,
//             null,
//             null,
//             face?.Confidence,
//             face,
//             ModelId,
//             latencyMilliseconds,
//             reason);
//
//     private static Rect Clamp(Rect rectangle, Size bounds)
//     {
//         var x = Math.Clamp(rectangle.X, 0, bounds.Width);
//         var y = Math.Clamp(rectangle.Y, 0, bounds.Height);
//         var right = Math.Clamp(rectangle.Right, 0, bounds.Width);
//         var bottom = Math.Clamp(rectangle.Bottom, 0, bounds.Height);
//         return new Rect(x, y, Math.Max(0, right - x), Math.Max(0, bottom - y));
//     }
//
//     public void Dispose()
//     {
//         _faceDetector.Dispose();
//         _session.Dispose();
//     }
// }
//
// internal static class ModelPath
// {
//     public static string Resolve(string configuredPath)
//     {
//         if (Path.IsPathRooted(configuredPath) && File.Exists(configuredPath))
//         {
//             return configuredPath;
//         }
//
//         var candidates = new[]
//         {
//             Path.GetFullPath(configuredPath, AppContext.BaseDirectory),
//             Path.GetFullPath(Path.Combine("src", "CognitiveLoad.TrackingAgent", configuredPath), Directory.GetCurrentDirectory())
//         };
//         return candidates.FirstOrDefault(File.Exists)
//             ?? throw new FileNotFoundException($"Model file '{configuredPath}' was not found.", configuredPath);
//     }
// }
