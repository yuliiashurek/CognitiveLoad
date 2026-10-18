// archived native agent, браузерний модуль працює окремо
// using CognitiveLoad.TrackingAgent;
// using CognitiveLoad.TrackingAgent.Calibration;
// using CognitiveLoad.TrackingAgent.Capture;
// using CognitiveLoad.TrackingAgent.Configuration;
// using CognitiveLoad.TrackingAgent.Gaze;
// using CognitiveLoad.TrackingAgent.Runtime;
// using CognitiveLoad.TrackingAgent.Tracking;
//
// var builder = Host.CreateApplicationBuilder(args);
//
// builder.Logging.ClearProviders();
// builder.Logging.AddSimpleConsole(options => options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ");
// builder.Logging.AddDebug();
//
// builder.Services
//     .AddOptions<TrackingAgentOptions>()
//     .Bind(builder.Configuration.GetSection(TrackingAgentOptions.SectionName))
//     .Validate(
//         options => !string.IsNullOrWhiteSpace(options.AgentId)
//             && Uri.TryCreate(options.ApiBaseUrl, UriKind.Absolute, out _)
//             && options.RequestedWidth > 0
//             && options.RequestedHeight > 0
//             && options.RequestedFps > 0
//             && options.StartupCountdownSeconds >= 0
//             && options.CalibrationScreenWidth > 0
//             && options.CalibrationScreenHeight > 0
//             && options.MinimumFaceConfidence is > 0 and <= 1
//             && options.MinimumSamplesPerPoint > 0
//             && options.MinimumValidSampleFraction is > 0 and <= 1
//             && options.MinimumMeanConfidence is > 0 and <= 1
//             && options.MaximumMeasurementAttemptsPerPoint > 0
//             && options.MaximumCrossPointRepeats > 0
//             && options.CrossPointMinimumResidual > 0
//             && options.CrossPointRobustZScoreThreshold > 0
//             && options.CrossPointMinimumOutlierRatio > 1,
//         "TrackingAgent configuration is invalid.")
//     .ValidateOnStart();
//
// builder.Services.AddSingleton<IFrameSource, OpenCvFrameSource>();
// builder.Services.AddSingleton<IGazeEstimator, L2CsOnnxGazeEstimator>();
// builder.Services.AddSingleton<IEyeTrackingProvider, WebcamEyeTrackingProvider>();
// builder.Services.AddSingleton<CalibrationQualityEvaluator>();
// builder.Services.AddSingleton<HighGuiDispatcher>();
// builder.Services.AddSingleton<CalibrationRunner>();
// builder.Services.AddSingleton<TrackingReportWriter>();
// builder.Services.AddSingleton<TrackingSpikeRunner>();
// builder.Services.AddSingleton<CognitiveLoad.TrackingAgent.Telemetry.TelemetryAgentRunner>();
// builder.Services.AddHostedService<Worker>();
//
// var host = builder.Build();
// host.Run();
