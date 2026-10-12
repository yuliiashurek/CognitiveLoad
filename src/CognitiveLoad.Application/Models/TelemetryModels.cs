using System.Text.Json;

namespace CognitiveLoad.Application.Models;

public sealed record TelemetryStreamView(
    Guid ProducerStreamId,
    Guid SessionInterfaceExecutionId,
    string ProducerType,
    string Status,
    long HighestAcceptedSequence,
    bool IsIncomplete,
    long HighestAcceptedDomSnapshotSequence,
    bool DomSnapshotsIncomplete);
public sealed record LatestGazeView(Guid GazeSampleId, Guid? SessionTaskExecutionId,
    double ScreenXNormalized, double ScreenYNormalized, DateTimeOffset ClientWallClockAt);

public sealed record StreamRegistration(Guid ProducerStreamId, string ProducerType, string ProducerVersion);
public sealed record ProducerConnection(Guid SessionId, Guid SessionInterfaceExecutionId, Guid ProducerStreamId,
    string ProducerType, string RawToken, DateTimeOffset ExpiresAt);
public sealed record EpochRegistration(Guid Id, string Kind, DateTimeOffset ClientWallClockAt,
    long ClientMonotonicMicroseconds, double? TimeOriginUnixMs);
public sealed record ClockProbeRequest(Guid Id, Guid ClockEpochId, DateTimeOffset ClientSentAt, long ClientSentMonotonicUs);
public sealed record ClockProbeReply(Guid Id, DateTimeOffset ServerReceivedAt, DateTimeOffset ServerSentAt);
public sealed record ClockProbeAck(DateTimeOffset ClientReceivedAt, long ClientReceivedMonotonicUs);
public sealed record BrowserItem(Guid Id, long SequenceNumber, Guid ClockEpochId, Guid DocumentInstanceId,
    DateTimeOffset ClientWallClockAt, long ClientMonotonicMicroseconds, string EventType, int SchemaVersion, JsonElement Payload,
    Guid? SessionTaskExecutionId = null);
public sealed record GazeItem(Guid Id, long SequenceNumber, Guid ClockEpochId, DateTimeOffset ClientWallClockAt,
    long ClientMonotonicMicroseconds, long FrameSequenceNumber, double? GazeYawRadians, double? GazePitchRadians,
    double? FaceConfidence, bool RawIsValid, string? InvalidReason, double InferenceLatencyMs,
    Guid? CalibrationRunId, double? ScreenXNormalized, double? ScreenYNormalized, bool? CalibratedIsValid,
    string? Zone2x2, string? Zone3x3,
    Guid? SessionTaskExecutionId = null,
    double? MeasuredXNormalized = null,
    double? MeasuredYNormalized = null,
    bool? IsInsideMeasuredArea = null,
    int? ViewportWidth = null,
    int? ViewportHeight = null,
    double? ScrollX = null,
    double? ScrollY = null);
public sealed record BrowserBatch(IReadOnlyList<BrowserItem> Items);
public sealed record DomFeatureSnapshotItem(
    Guid Id,
    long SequenceNumber,
    Guid ClockEpochId,
    Guid DocumentInstanceId,
    DateTimeOffset ClientWallClockAt,
    long ClientMonotonicMicroseconds,
    string Origin,
    string PageKey,
    string Trigger,
    int SchemaVersion,
    string ExtractorVersion,
    string Fingerprint,
    double DevicePixelRatio,
    double ExtractionDurationMs,
    JsonElement Coverage,
    JsonElement Features);
public sealed record DomFeatureSnapshotBatch(IReadOnlyList<DomFeatureSnapshotItem> Items);
public sealed record GazeBatch(IReadOnlyList<GazeItem> Items);
public sealed record BatchAcknowledgement(int AcceptedCount, int DuplicateCount, long HighestAcceptedSequence, string Directive);
public sealed record DomFeatureBatchAcknowledgement(int AcceptedCount, int DuplicateCount, long HighestAcceptedSnapshotSequence, string Directive);
public sealed record StreamAcknowledgement(string Status, string Directive, long HighestAcceptedSequence, long HighestAcceptedDomSnapshotSequence);
public sealed record SealRequest(
    long FinalSequenceNumber,
    bool IsIncomplete = false,
    long? FinalDomSnapshotSequenceNumber = null,
    bool DomSnapshotsIncomplete = false);
public sealed record CalibrationArtifact(Guid Id, string ModelType, string GazeModelId, string GazeModelSha256,
    string PreprocessingVersion, double[] XCoefficients, double[] YCoefficients, string[] FeatureOrder,
    int ScreenWidth, int ScreenHeight, int ScreenX, int ScreenY, bool Mirrored, DateTimeOffset ClientCreatedAt,
    JsonElement QualityMetadata);
