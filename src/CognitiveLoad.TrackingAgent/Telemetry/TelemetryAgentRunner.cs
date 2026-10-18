// archived native agent, браузерний модуль працює окремо
// using System.Security.Cryptography;
// using System.Text.Json;
// using CognitiveLoad.Contracts;
// using CognitiveLoad.TrackingAgent.Calibration;
// using CognitiveLoad.TrackingAgent.Configuration;
// using CognitiveLoad.TrackingAgent.Gaze;
// using CognitiveLoad.TrackingAgent.Runtime;
// using CognitiveLoad.TrackingAgent.Tracking;
// using Microsoft.Extensions.Options;
//
// namespace CognitiveLoad.TrackingAgent.Telemetry;
//
// /// <summary>Technical bootstrap, intentionally separate from the standalone calibration spike.</summary>
// public sealed class TelemetryAgentRunner(IEyeTrackingProvider provider, CalibrationRunner calibrationRunner,
//     IOptions<TrackingAgentOptions> options, ILogger<TelemetryAgentRunner> logger)
// {
//     private readonly TrackingAgentOptions _options = options.Value;
//     private sealed class CaptureState
//     {
//         public readonly object Gate = new();
//         public volatile bool Accepting;
//         public volatile bool StopRequested;
//         public long AcceptFrom;
//         public void SetAccepting(bool value) {
//             lock (Gate) {
//                 if (value && !Accepting) AcceptFrom = ProducerHttpClient.MonotonicUs();
//                 Accepting = value;
//             }
//         }
//     }
//
//     public async Task RunAsync(CancellationToken ct)
//     {
//         CalibrationArtifact? calibration = null;
//         IGazeCalibrationModel? model = null;
//         Guid calibratedSession = Guid.Empty;
//         var cameraStarted = false;
//         while (!ct.IsCancellationRequested)
//         {
//             var connection = ProducerHttpClient.ReadHiddenConnection();
//             using var client = new ProducerHttpClient(connection, _options.TelemetryApiOrigin);
//             var initial = await client.PostAsync<StreamAcknowledgement>("heartbeat", new { }, ct);
//             if (initial.Status is "Sealed" or "Revoked") throw new InvalidOperationException("This stream is already closed.");
//             var outbox = new NumericOutbox(Path.Combine(_options.OutboxDirectory, connection.ProducerStreamId.ToString("N")));
//             var epochs = outbox.ReadArtifact<List<EpochRegistration>>("epochs.json") ?? [];
//             var epoch = new EpochRegistration(Guid.NewGuid(), "agent-process", DateTimeOffset.UtcNow, ProducerHttpClient.MonotonicUs(), null);
//             epochs.Add(epoch);
//             outbox.WriteArtifact("epochs.json", epochs);
//             foreach (var saved in epochs) await client.PostAsync<JsonElement>("epochs", saved, ct);
//             await ProbeAsync(client, epoch.Id, ct);
//
//             var savedCalibrations = outbox.ReadArtifact<List<CalibrationArtifact>>("calibrations.json") ?? [];
//             if (calibration is null && savedCalibrations.Count > 0)
//             {
//                 calibration = savedCalibrations[^1];
//                 model = RegressionCalibrationModel.Restore(calibration.ModelType, calibration.XCoefficients, calibration.YCoefficients);
//                 calibratedSession = connection.SessionId;
//             }
//
//             if (initial.Directive == "stop")
//             {
//                 logger.LogInformation("Recovering stopped Eye stream {StreamId} flushing persisted numeric outbox without reopening camera or recalibrating.", connection.ProducerStreamId);
//                 var recoveryState = new CaptureState { StopRequested = true };
//                 await TransportAsync(client, outbox, epoch.Id, recoveryState, ct);
//                 Console.WriteLine("Recovered numeric outbox flushed and stream sealed.");
//                 continue;
//             }
//
//             if (!cameraStarted) { await provider.StartAsync(ct); cameraStarted = true; }
//             if (calibration is null || calibratedSession != connection.SessionId)
//             {
//                 Console.WriteLine("Calibration starts in 5 seconds. Look at the target points on the configured monitor.");
//                 await Task.Delay(5000, ct);
//                 var result = await calibrationRunner.RunAsync(provider, new RuntimeBenchmark(),
//                     _options.CalibrationScreenWidth, _options.CalibrationScreenHeight, ct)
//                     ?? throw new InvalidOperationException("Calibration cancelled. No telemetry acquisition was started.");
//                 model = result.SelectedModel;
//                 var regression = (RegressionCalibrationModel)model;
//                 calibration = new CalibrationArtifact(Guid.NewGuid(), model.ModelId, _options.GazeModelId,
//                     Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(ModelPath.Resolve(_options.GazeModelPath), ct))),
//                     "mobilegaze-rgb448-imagenet-v1", regression.ExportXCoefficients(), regression.ExportYCoefficients(),
//                     model.ModelId == "affine-v1" ? ["1", "yaw", "pitch"]  ["1", "yaw", "pitch", "yaw*yaw", "yaw*pitch", "pitch*pitch"],
//                     _options.CalibrationScreenWidth, _options.CalibrationScreenHeight, _options.CalibrationScreenX,
//                     _options.CalibrationScreenY, _options.MirrorPreview, DateTimeOffset.UtcNow,
//                     JsonSerializer.SerializeToElement(new { result.Quality, result.ValidationPass, result.Comparison, result.Observations }));
//                 calibratedSession = connection.SessionId;
//             }
//             var calibrations = outbox.ReadArtifact<List<CalibrationArtifact>>("calibrations.json") ?? [];
//             if (calibrations.All(x => x.Id != calibration.Id)) calibrations.Add(calibration);
//             outbox.WriteArtifact("calibrations.json", calibrations);
//             foreach (var artifact in calibrations) await client.PostAsync<JsonElement>("calibration-runs", artifact, ct);
//             Console.WriteLine("Calibration registered. Return to Participant Web and start the interface. Keep this Agent running.");
//             logger.LogInformation("Eye stream {StreamId}, Session {SessionId}, calibration {CalibrationId} ready.", connection.ProducerStreamId, connection.SessionId, calibration.Id);
//
//             var state = new CaptureState();
//             using var captureCancellation = CancellationTokenSource.CreateLinkedTokenSource(ct);
//             var captureTask = CaptureAsync(outbox, epoch.Id, calibration.Id, model!, connection.SessionTaskExecutionId,
//                 state, captureCancellation.Token);
//             var spoolTask = Task.Run(async () => {
//                 while (!captureCancellation.IsCancellationRequested) {
//                     outbox.PersistPending();
//                     await Task.Delay(500, captureCancellation.Token);
//                 }
//             }, captureCancellation.Token);
//             using var transportCancellation = CancellationTokenSource.CreateLinkedTokenSource(ct);
//             var transportTask = TransportAsync(client, outbox, epoch.Id, state, transportCancellation.Token);
//             try
//             {
//                 var finished = await Task.WhenAny(captureTask, spoolTask, transportTask);
//                 await finished;
//             }
//             finally
//             {
//                 state.SetAccepting(false);
//                 transportCancellation.Cancel();
//                 captureCancellation.Cancel();
//                 try { await captureTask; } catch (OperationCanceledException) when (captureCancellation.IsCancellationRequested) { }
//                 try { await spoolTask; } catch (OperationCanceledException) when (captureCancellation.IsCancellationRequested) { }
//                 try { await transportTask; } catch (OperationCanceledException) when (transportCancellation.IsCancellationRequested) { }
//                 // Preserve the final numeric acquisition interval even when a token expires or the process is stopped normally.
//                 while (outbox.PersistPending()) { }
//             }
//             Console.WriteLine("Stream sealed. For another interface of the SAME Session, paste its new bundle below; calibration is reused. Esc exits.");
//         }
//     }
//
//     private async Task CaptureAsync(NumericOutbox outbox, Guid epochId, Guid calibrationId, IGazeCalibrationModel model,
//         Guid? sessionTaskExecutionId, CaptureState state, CancellationToken ct)
//     {
//         while (!ct.IsCancellationRequested)
//         {
//             if (!state.Accepting) { await Task.Delay(25, ct); continue; }
//             using var frame = await provider.GetNextAsync(ct);
//             if (!state.Accepting) continue;
//             var raw = frame.Sample.Raw;
//             var point = raw.IsValid && raw.YawRadians.HasValue && raw.PitchRadians.HasValue
//                 ? model.Predict(raw.YawRadians.Value, raw.PitchRadians.Value)  null;
//             if (point is not null && (!double.IsFinite(point.X) || !double.IsFinite(point.Y))) point = null;
//             var onScreen = point is { X >= 0 and <= 1, Y >= 0 and <= 1 };
//             lock (state.Gate) {
//             if (!state.Accepting || frame.Frame.MonotonicMicroseconds < state.AcceptFrom) continue;
//             if (!outbox.Add(sequence => new GazeItem(Guid.NewGuid(), sequence, epochId, raw.CapturedAt,
//                 frame.Frame.MonotonicMicroseconds, raw.FrameSequenceNumber, raw.YawRadians, raw.PitchRadians,
//                 raw.FaceConfidence, raw.IsValid, raw.InvalidReason, raw.InferenceLatencyMilliseconds,
//                 point is null ? null  calibrationId, point?.X, point?.Y, point is null ? null  onScreen,
//                 onScreen ? ZoneClassifier.Quadrant2X2(point!)  null, onScreen ? ZoneClassifier.Zone3X3(point!)  null,
//                 sessionTaskExecutionId)))
//             {
//                 state.Accepting = false;
//                 logger.LogWarning("Acquisition paused numeric queue is full. Finish/reconnect this stream; the run is marked incomplete.");
//             }
//             }
//         }
//     }
//
//     private async Task TransportAsync(ProducerHttpClient client, NumericOutbox outbox, Guid epochId, CaptureState state, CancellationToken ct)
//     {
//         var lastProbe = DateTimeOffset.MinValue;
//         var replayVerified = false;
//         while (!ct.IsCancellationRequested)
//         {
//             var status = await client.PostAsync<StreamAcknowledgement>("heartbeat", new { }, ct);
//             if (status.Status is "Revoked" or "Sealed") throw new InvalidOperationException("Stream closed before local flush. Numeric outbox preserved.");
//             state.StopRequested |= status.Directive == "stop";
//             state.SetAccepting(status.Directive == "continue" && !state.StopRequested && outbox.Dropped == 0);
//             if (DateTimeOffset.UtcNow - lastProbe > TimeSpan.FromSeconds(30))
//             { await ProbeAsync(client, epochId, ct); lastProbe = DateTimeOffset.UtcNow; }
//             if (status.Directive != "wait")
//             {
//                 var batch = outbox.Peek();
//                 if (batch.Length > 0)
//                 {
//                     var ack = await client.PostAsync<BatchAcknowledgement>("gaze-batches", new GazeBatch(batch), ct);
//                     if (!replayVerified)
//                     {
//                         var replay = await client.PostAsync<BatchAcknowledgement>("gaze-batches", new GazeBatch(batch), ct);
//                         if (replay.AcceptedCount != 0 || replay.DuplicateCount != batch.Length)
//                             throw new InvalidOperationException("Committed batch replay verification failed.");
//                         logger.LogInformation("Committed gaze batch replay verified accepted {Accepted}, duplicateCount {Duplicates}.", replay.AcceptedCount, replay.DuplicateCount);
//                         replayVerified = true;
//                     }
//                     outbox.Acknowledge(batch, ack.HighestAcceptedSequence);
//                     state.StopRequested |= ack.Directive == "stop";
//                     if (state.StopRequested) state.SetAccepting(false);
//                 }
//                 else if (state.StopRequested)
//                 {
//                     await client.PostAsync<StreamAcknowledgement>("seal", new SealRequest(outbox.HighestCommitted, outbox.IsIncomplete || outbox.Dropped > 0), ct);
//                     outbox.MarkSealed();
//                     logger.LogInformation("Eye stream sealed at sequence {Sequence}.", outbox.HighestCommitted);
//                     return;
//                 }
//             }
//             await Task.Delay(1000, ct);
//         }
//     }
//
//     private static async Task ProbeAsync(ProducerHttpClient client, Guid epochId, CancellationToken ct)
//     {
//         var id = Guid.NewGuid();
//         await client.PostAsync<ClockProbeReply>("clock-probes", new ClockProbeRequest(id, epochId, DateTimeOffset.UtcNow, ProducerHttpClient.MonotonicUs()), ct);
//         var receivedAt = DateTimeOffset.UtcNow;
//         var receivedMonotonic = ProducerHttpClient.MonotonicUs();
//         await client.PostAsync<JsonElement>($"clock-probes/{id}/ack", new ClockProbeAck(receivedAt, receivedMonotonic), ct);
//     }
// }
