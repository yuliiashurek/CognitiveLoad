// archived native agent, браузерний модуль працює окремо
// namespace CognitiveLoad.TrackingAgent.Configuration;
//
// public sealed class TrackingAgentOptions
// {
//     public const string SectionName = "TrackingAgent";
//
//     public string AgentId { get; init; } = Environment.MachineName;
//     public bool TelemetryEnabled { get; init; }
//     public string TelemetryApiOrigin { get; init; } = "https://localhost:7016";
//     public string OutboxDirectory { get; init; } = "artifacts/telemetry-outbox";
//
//     public string ApiBaseUrl { get; init; } = "https://localhost:7016";
//
//     public int CameraIndex { get; init; }
//
//     public int RequestedWidth { get; init; } = 1280;
//
//     public int RequestedHeight { get; init; } = 720;
//
//     public int RequestedFps { get; init; } = 30;
//
//     public bool MirrorPreview { get; init; } = true;
//
//     public bool PreviewEnabled { get; init; } = true;
//
//     public bool DisplayDiagnosticOnly { get; init; }
//
//     public bool AutoStartCalibration { get; init; } = true;
//
//     public bool ExitAfterAutoCalibration { get; init; } = true;
//
//     public int StartupCountdownSeconds { get; init; } = 15;
//
//     public int CalibrationScreenWidth { get; init; } = 1536;
//
//     public int CalibrationScreenHeight { get; init; } = 864;
//
//     public int CalibrationScreenX { get; init; }
//
//     public int CalibrationScreenY { get; init; }
//
//     public string FaceModelPath { get; init; } = "models/face_detection_yunet_2023mar.onnx";
//
//     public string GazeModelPath { get; init; } = "models/mobileone_s0_gaze.onnx";
//
//     public string FaceModelId { get; init; } = "opencv-yunet-2023mar";
//
//     public string GazeModelId { get; init; } = "mobilegaze-mobileone-s0-gaze360-weights-release";
//
//     public float MinimumFaceConfidence { get; init; } = 0.6f;
//
//     public int StabilizationMilliseconds { get; init; } = 800;
//
//     public int CollectionMilliseconds { get; init; } = 2500;
//
//     public int MinimumSamplesPerPoint { get; init; } = 5;
//
//     public double MinimumValidSampleFraction { get; init; } = 0.70;
//
//     public double MinimumMeanConfidence { get; init; } = 0.65;
//
//     public double MaximumYawStandardDeviationRadians { get; init; } = 0.35;
//
//     public double MaximumPitchStandardDeviationRadians { get; init; } = 0.30;
//
//     public double MaximumCombinedMadRadians { get; init; } = 0.30;
//
//     public double MaximumTemporalDriftRadians { get; init; } = 0.20;
//
//     public int MaximumMeasurementAttemptsPerPoint { get; init; } = 5;
//
//     public int MaximumCrossPointRepeats { get; init; } = 3;
//
//     public double CrossPointMinimumResidual { get; init; } = 0.25;
//
//     public double CrossPointRobustZScoreThreshold { get; init; } = 3.5;
//
//     public double CrossPointMinimumOutlierRatio { get; init; } = 1.35;
//
//     public double PolynomialMinimumMeanImprovement { get; init; } = 0.05;
//
//     public string ReportDirectory { get; init; } = "artifacts/tracking-agent";
// }
