using CognitiveLoad.Application.Models;

namespace CognitiveLoad.Application.Telemetry;

public class TelemetryRequestException(int statusCode, string message) : Exception(message)
{
	public int StatusCode { get; } = statusCode;
}

public interface ISessionAccess
{
	/// <summary>
	/// Обробляє операцію «Issue» для проходження.
	/// </summary>
	(string RawToken, DateTimeOffset ExpiresAt) Issue(Guid sessionId);
	/// <summary>
	/// Виконує операцію після перевірки прав доступу.
	/// </summary>
	Task<object?> ExecuteAuthorizedAsync(Guid sessionId, string rawToken, Func<Task<object?>> action,
		CancellationToken ct);
}

public interface ITelemetryService
{
	/// <summary>
	/// Повертає дані потоку телеметрії.
	/// </summary>
	Task<IReadOnlyList<TelemetryStreamView>> ListAsync(Guid sessionId, CancellationToken ct);
	/// <summary>
	/// Повертає останнє придатне вимірювання погляду.
	/// </summary>
	Task<LatestGazeView?> LatestGazeAsync(Guid sessionId, Guid executionId, CancellationToken ct);
	/// <summary>
	/// Реєструє новий запис і перевіряє передані дані.
	/// </summary>
	Task<ProducerConnection> RegisterAsync(Guid sessionId, Guid executionId, StreamRegistration body,
		CancellationToken ct);
	/// <summary>
	/// Замінює токен доступу до потоку телеметрії.
	/// </summary>
	Task<ProducerConnection> RotateAsync(Guid sessionId, Guid streamId, CancellationToken ct);
	/// <summary>
	/// Запитує завершення запису потоку телеметрії.
	/// </summary>
	Task RequestStopAsync(Guid sessionId, Guid executionId, CancellationToken ct);
	/// <summary>
	/// Фіксує повідомлення про активність потоку.
	/// </summary>
	Task<StreamAcknowledgement> HeartbeatAsync(Guid streamId, string token, CancellationToken ct);
	/// <summary>
	/// Реєструє часову прив'язку клієнтських вимірювань.
	/// </summary>
	Task RegisterEpochAsync(Guid streamId, string token, EpochRegistration body, CancellationToken ct);
	/// <summary>
	/// Виконує перевірку синхронізації часу.
	/// </summary>
	Task<ClockProbeReply> ProbeAsync(Guid streamId, string token, ClockProbeRequest body, CancellationToken ct);
	/// <summary>
	/// Підтверджує вимірювання для синхронізації часу.
	/// </summary>
	Task AckProbeAsync(Guid streamId, Guid probeId, string token, ClockProbeAck body, CancellationToken ct);
	/// <summary>
	/// Зберігає результат калібрування погляду.
	/// </summary>
	Task RegisterCalibrationAsync(Guid streamId, string token, CalibrationArtifact body, CancellationToken ct);
	/// <summary>
	/// Приймає пакет браузерних подій.
	/// </summary>
	Task<BatchAcknowledgement> BrowserAsync(Guid streamId, string token, BrowserBatch body, CancellationToken ct);
	/// <summary>
	/// Приймає знімки характеристик структури сторінки.
	/// </summary>
	Task<DomFeatureBatchAcknowledgement> DomFeaturesAsync(Guid streamId, string token, DomFeatureSnapshotBatch body,
		CancellationToken ct);
	/// <summary>
	/// Обробляє вимірювання погляду.
	/// </summary>
	Task<BatchAcknowledgement> GazeAsync(Guid streamId, string token, GazeBatch body, CancellationToken ct);
	/// <summary>
	/// Закриває потік і фіксує повноту отриманих даних.
	/// </summary>
	Task<StreamAcknowledgement> SealAsync(Guid streamId, string token, SealRequest body, CancellationToken ct);
}
