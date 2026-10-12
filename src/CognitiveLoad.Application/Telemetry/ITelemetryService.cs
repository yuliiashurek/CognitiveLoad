using CognitiveLoad.Application.Models;
namespace CognitiveLoad.Application.Telemetry;

public sealed class TelemetryRequestException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
public interface ISessionAccess
{
    (string RawToken, DateTimeOffset ExpiresAt) Issue(Guid sessionId);
    Task<object?> ExecuteAuthorizedAsync(Guid sessionId, string rawToken, Func<Task<object?>> action, CancellationToken ct);
}
public interface ITelemetryService
{
    Task<IReadOnlyList<TelemetryStreamView>> ListAsync(Guid sessionId, CancellationToken ct);
    Task<LatestGazeView?> LatestGazeAsync(Guid sessionId, Guid executionId, CancellationToken ct);
    Task<ProducerConnection> RegisterAsync(Guid sessionId, Guid executionId, StreamRegistration body, CancellationToken ct);
    Task<ProducerConnection> RotateAsync(Guid sessionId, Guid streamId, CancellationToken ct);
    Task RequestStopAsync(Guid sessionId, Guid executionId, CancellationToken ct);
    Task<StreamAcknowledgement> HeartbeatAsync(Guid streamId, string token, CancellationToken ct);
    Task RegisterEpochAsync(Guid streamId, string token, EpochRegistration body, CancellationToken ct);
    Task<ClockProbeReply> ProbeAsync(Guid streamId, string token, ClockProbeRequest body, CancellationToken ct);
    Task AckProbeAsync(Guid streamId, Guid probeId, string token, ClockProbeAck body, CancellationToken ct);
    Task RegisterCalibrationAsync(Guid streamId, string token, CalibrationArtifact body, CancellationToken ct);
    Task<BatchAcknowledgement> BrowserAsync(Guid streamId, string token, BrowserBatch body, CancellationToken ct);
    Task<DomFeatureBatchAcknowledgement> DomFeaturesAsync(Guid streamId, string token, DomFeatureSnapshotBatch body, CancellationToken ct);
    Task<BatchAcknowledgement> GazeAsync(Guid streamId, string token, GazeBatch body, CancellationToken ct);
    Task<StreamAcknowledgement> SealAsync(Guid streamId, string token, SealRequest body, CancellationToken ct);
}
