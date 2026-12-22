using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Application.Telemetry;
using CognitiveLoad.Application.Models;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace CognitiveLoad.Infrastructure.Telemetry;

internal class TelemetryService(CognitiveLoadDbContext db, IAccessTokenService tokens, TimeProvider clock,
	IConfiguration configuration) : ITelemetryService
{
	private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
	private DateTimeOffset Now => clock.GetUtcNow();


	#region Публічні методи

	/// <summary>
	/// Повертає дані потоку телеметрії.
	/// </summary>
	public async Task<IReadOnlyList<TelemetryStreamView>> ListAsync(Guid sessionId, CancellationToken ct)
	{
		return (await db.Set<TelemetryStream>().AsNoTracking().Where(x => x.SessionId == sessionId).ToListAsync(ct))
			.Select(SelectList).ToArray();
	}

	/// <summary>
	/// Повертає останнє придатне вимірювання погляду.
	/// </summary>
	public async Task<LatestGazeView?> LatestGazeAsync(Guid sessionId, Guid executionId, CancellationToken ct)
	{
		Require(await db.SessionInterfaceExecutions.AsNoTracking().AnyAsync(x => x.Id == executionId
			&& x.SessionId == sessionId,
			ct), "Execution not found.", 404);
		return await db.Set<GazeSample>().AsNoTracking().Where(x => x.SessionId == sessionId
			&& x.CalibratedIsValid == true && x.ScreenXNormalized != null && x.ScreenYNormalized != null
			&& db.Set<TelemetryStream>().Any(stream => stream.Id == x.TelemetryStreamId
			&& stream.SessionInterfaceExecutionId == executionId)).OrderByDescending(x => x.ClientWallClockAt)
			.ThenByDescending(x => x.SequenceNumber).Select(x => new LatestGazeView(x.Id,
			x.SessionTaskExecutionId, x.ScreenXNormalized!.Value, x.ScreenYNormalized!.Value, x.ClientWallClockAt))
				.FirstOrDefaultAsync(ct);
	}

	/// <summary>
	/// Реєструє новий запис і перевіряє передані дані.
	/// </summary>
	public async Task<ProducerConnection> RegisterAsync(Guid sessionId, Guid executionId, StreamRegistration body,
		CancellationToken ct)
	{
		Require(body.ProducerStreamId != Guid.Empty && body.ProducerVersion?.Length is> 0 and <= 80,
			"Invalid stream registration.");
		Require(Enum.TryParse<ProducerType>(body.ProducerType, true, out var type) && Enum.IsDefined(type),
			"Unknown producer type.");
		var execution = await db.SessionInterfaceExecutions.SingleOrDefaultAsync(x => x.Id == executionId
			&& x.SessionId == sessionId,
			ct);
		Require(execution is not null, "Execution not found.", 404);
		var session = await db.Sessions.SingleAsync(x => x.Id == sessionId, ct);
		Require(session.Status == SessionStatus.InProgress
			&& execution!.Status is InterfaceExecutionStatus.Pending or InterfaceExecutionStatus.InProgress,
			"Execution unavailable.", 410);
		var stream = await db.Set<TelemetryStream>().SingleOrDefaultAsync(x => x.Id == body.ProducerStreamId, ct);
		if (stream is not null)
		{
			Require(stream.SessionId == sessionId && stream.SessionInterfaceExecutionId == executionId
				&& stream.ProducerType == type,
				"Stream identifier conflict.", 409);
		}
		else
		{
			Require(!await db.Set<TelemetryStream>().AnyAsync(x => x.SessionInterfaceExecutionId == executionId
				&& x.ProducerType == type && (x.Status == TelemetryStreamStatus.Prepared
				|| x.Status == TelemetryStreamStatus.Active || x.Status == TelemetryStreamStatus.Stopping),
				ct), "An open stream already exists.", 409);
			stream = new TelemetryStream(body.ProducerStreamId, sessionId, executionId, type, body.ProducerVersion!,
				Now);
			db.Add(stream);
		}

		Require(stream.Status is TelemetryStreamStatus.Prepared or TelemetryStreamStatus.Active, "Stream is closing.",
			410);
		return await IssueProducerAsync(stream, ct);
	}

	/// <summary>
	/// Замінює токен доступу до потоку телеметрії.
	/// </summary>
	public async Task<ProducerConnection> RotateAsync(Guid sessionId, Guid streamId, CancellationToken ct)
	{
		var stream = await db.Set<TelemetryStream>().SingleOrDefaultAsync(x => x.Id == streamId
			&& x.SessionId == sessionId,
			ct);
		Require(stream is not null
			&& stream.Status is TelemetryStreamStatus.Prepared or TelemetryStreamStatus.Active or TelemetryStreamStatus.Stopping,
			"Stream unavailable.", 410);
		Require(await db.Sessions.AnyAsync(x => x.Id == sessionId && x.Status == SessionStatus.InProgress, ct),
			"Session closed.", 410);
		return await IssueProducerAsync(stream!, ct);
	}

	/// <summary>
	/// Запитує завершення запису потоку телеметрії.
	/// </summary>
	public async Task RequestStopAsync(Guid sessionId, Guid executionId, CancellationToken ct)
	{
		Require(await db.SessionInterfaceExecutions.AnyAsync(x => x.Id == executionId && x.SessionId == sessionId
			&& x.Status == InterfaceExecutionStatus.InProgress,
			ct), "Execution must be active.", 409);
		foreach (var stream in await db.Set<TelemetryStream>()
			.Where(x => x.SessionInterfaceExecutionId == executionId).ToListAsync(ct))
		{
			stream.RequestStop(Now);
		}

		await db.SaveChangesAsync(ct);
	}

	/// <summary>
	/// Фіксує повідомлення про активність потоку.
	/// </summary>
	public Task<StreamAcknowledgement> HeartbeatAsync(Guid id, string token, CancellationToken ct)
	{
		return WithProducerAsync(id, token, HandleHeartbeat, ct, true);
	}

	/// <summary>
	/// Закриває потік і фіксує повноту отриманих даних.
	/// </summary>
	public Task<StreamAcknowledgement> SealAsync(Guid id, string token, SealRequest body, CancellationToken ct)
	{
		return WithProducerAsync(id, token, s =>
		{
			s.Seal(body.FinalSequenceNumber, body.IsIncomplete, Now, body.FinalDomSnapshotSequenceNumber,
				body.DomSnapshotsIncomplete);
			return Task.FromResult(State(s));
		}, ct, true);
	}

	/// <summary>
	/// Реєструє часову прив'язку клієнтських вимірювань.
	/// </summary>
	public async Task RegisterEpochAsync(Guid id, string token, EpochRegistration body, CancellationToken ct)
	{
		await WithProducerAsync(id, token, async s =>
		{
			body = body with
			{
				ClientWallClockAt = MicrosecondPrecision(body.ClientWallClockAt)
			};
			Require(body.Id != Guid.Empty && body.ClientMonotonicMicroseconds >= 0
				&& body.Kind is "document" or "agent-process" or "service-worker",
				"Invalid clock epoch.");
			Require(body.TimeOriginUnixMs is null || double.IsFinite(body.TimeOriginUnixMs.Value),
				"Invalid time origin.");
			var previous = await db.Set<TelemetryClockEpoch>().FindAsync([body.Id], ct);
			if (previous is not null)
			{
				Require(previous.TelemetryStreamId == id && previous.Kind == body.Kind
					&& previous.ClientWallClockAt == body.ClientWallClockAt
					&& previous.ClientMonotonicMicroseconds == body.ClientMonotonicMicroseconds
					&& previous.TimeOriginUnixMs == body.TimeOriginUnixMs,
					"Clock epoch conflict.", 409);
			}
			else
			{
				db.Add(new TelemetryClockEpoch { Id = body.Id, TelemetryStreamId = id, Kind = body.Kind,
					ClientWallClockAt = body.ClientWallClockAt,
					ClientMonotonicMicroseconds = body.ClientMonotonicMicroseconds,
					TimeOriginUnixMs = body.TimeOriginUnixMs, ServerReceivedAt = Now });
			}

			return true;
		}, ct);
	}

	/// <summary>
	/// Виконує перевірку синхронізації часу.
	/// </summary>
	public Task<ClockProbeReply> ProbeAsync(Guid id, string token, ClockProbeRequest body, CancellationToken ct)
	{
		return WithProducerAsync(id, token, async s =>
		{
			body = body with
			{
				ClientSentAt = MicrosecondPrecision(body.ClientSentAt)
			};
			Require(body.Id != Guid.Empty && body.ClientSentMonotonicUs >= 0, "Invalid clock probe.");
			await EnsureEpochAsync(id, body.ClockEpochId, ct);
			var row = await db.Set<ClockProbeObservation>().FindAsync([body.Id], ct);
			if (row is null)
			{
				row = new ClockProbeObservation
				{
					Id = body.Id,
					TelemetryStreamId = id,
					ClockEpochId = body.ClockEpochId,
					ClientSentAt = body.ClientSentAt,
					ClientSentMonotonicUs = body.ClientSentMonotonicUs,
					ServerReceivedAt = Now,
					ServerSentAt = Now
				};
				db.Add(row);
			}
			else
			{
				Require(row.TelemetryStreamId == id && row.ClockEpochId == body.ClockEpochId
					&& row.ClientSentAt == body.ClientSentAt && row.ClientSentMonotonicUs == body.ClientSentMonotonicUs,
					"Probe conflict.", 409);
			}

			return new ClockProbeReply(row.Id, row.ServerReceivedAt, row.ServerSentAt);
		}, ct);
	}

	/// <summary>
	/// Підтверджує вимірювання для синхронізації часу.
	/// </summary>
	public async Task AckProbeAsync(Guid id, Guid probeId, string token, ClockProbeAck body, CancellationToken ct)
	{
		await WithProducerAsync(id, token, async s =>
		{
			var row = await db.Set<ClockProbeObservation>().SingleOrDefaultAsync(x => x.Id == probeId
				&& x.TelemetryStreamId == id,
				ct);
			Require(row is not null, "Probe not found.", 404);
			row!.Acknowledge(MicrosecondPrecision(body.ClientReceivedAt), body.ClientReceivedMonotonicUs);
			return true;
		}, ct);
	}

	/// <summary>
	/// Зберігає результат калібрування погляду.
	/// </summary>
	public async Task RegisterCalibrationAsync(Guid id, string token, CalibrationArtifact body, CancellationToken ct)
	{
		await WithProducerAsync(id, token, async s =>
		{
			Require(s.ProducerType == ProducerType.EyeTracking, "EyeTracking credential required.", 403);
			Require(body.Id != Guid.Empty && body.ModelType is "affine-v1" or "polynomial2-v1",
				"Unsupported calibration artifact.");
			var expected = body.ModelType == "affine-v1" ? new[]
			{
				"1",
				"yaw",
				"pitch"
			}

			: ["1", "yaw", "pitch", "yaw*yaw", "yaw*pitch", "pitch*pitch"];
			Require(body.FeatureOrder is not null && body.FeatureOrder.SequenceEqual(expected)
				&& body.XCoefficients?.Length == expected.Length && body.YCoefficients?.Length == expected.Length,
				"Invalid calibration coefficients/features.");
			Require(body.XCoefficients!.All(double.IsFinite) && body.YCoefficients!.All(double.IsFinite)
				&& body.ScreenWidth > 0 && body.ScreenHeight > 0 && body.GazeModelId?.Length is> 0 and <= 150
				&& body.PreprocessingVersion?.Length is> 0 and <= 150,
				"Invalid calibration metadata.");
			Require(System.Text.RegularExpressions.Regex.IsMatch(body.GazeModelSha256 ?? "", "^[a-f0-9]{64}$"),
				"Model SHA-256 is required.");
			Require(body.QualityMetadata.ValueKind == JsonValueKind.Object, "Calibration QC metadata required.");
			var hash = Hash(body);
			var previous = await db.Set<CalibrationRun>().FindAsync([body.Id], ct);
			if (previous is not null)
			{
				Require(previous.SessionId == s.SessionId && previous.ContentHash == hash,
					"Immutable calibration conflict.", 409);
			}
			else
			{
				db.Add(new CalibrationRun { Id = body.Id, SessionId = s.SessionId, ModelType = body.ModelType,
					GazeModelId = body.GazeModelId!, GazeModelSha256 = body.GazeModelSha256!,
					ArtifactJson = JsonSerializer.Serialize(body,
					JsonOptions), ContentHash = hash, ClientCreatedAt = body.ClientCreatedAt.ToUniversalTime(),
						ServerReceivedAt = Now });
			}

			return true;
		}, ct);
	}

	/// <summary>
	/// Приймає пакет браузерних подій.
	/// </summary>
	public Task<BatchAcknowledgement> BrowserAsync(Guid id, string token, BrowserBatch body, CancellationToken ct)
	{
		return WithProducerAsync(id, token, async s =>
		{
			Require(s.ProducerType == ProducerType.Browser, "Browser credential required.", 403);
			Require(body.Items is not null && body.Items.All(x => x is not null), "Items must not contain null.");
			EnsureBatch(s, body.Items?.Select(x => x.SequenceNumber).ToArray());
			var duplicates = 0;
			var accepted = 0;
			var allowedOrigin = await AllowedBrowserOriginAsync(s, ct);
			await EnsureTaskScopesAsync(s, body.Items!.Select(x => x.SessionTaskExecutionId), ct);
			foreach (var item in body.Items!)
			{
				EnsureEnvelope(item.Id, item.SequenceNumber, item.ClientMonotonicMicroseconds);
				Require(item.SchemaVersion == 1 && item.DocumentInstanceId == item.ClockEpochId,
					"Invalid document clock/schema.");
				ValidateBrowserPayload(item);
				Require(item.Payload.GetProperty("origin").GetString() == allowedOrigin,
					"Origin is outside this execution.", 403);
				await EnsureEpochAsync(id, item.ClockEpochId, ct);
				var hash = Hash(item);
				var matches = await db.Set<BrowserTelemetryEvent>().Where(x => x.Id == item.Id
					|| (x.TelemetryStreamId == id && x.SequenceNumber == item.SequenceNumber)).Take(2).ToListAsync(ct);
				Require(matches.Count <= 1, "Event identity conflict.", 409);
				var old = matches.SingleOrDefault();
				if (old is not null)
				{
					Require(old.Id == item.Id && old.TelemetryStreamId == id
						&& old.SequenceNumber == item.SequenceNumber && old.ContentHash == hash,
						"Event identity/content conflict.", 409);
					duplicates++;
					continue;
				}

				Require(item.SequenceNumber > s.HighestAcceptedSequence,
					"Unseen sequence is older than stream watermark.", 409);
				db.Add(new BrowserTelemetryEvent { Id = item.Id, TelemetryStreamId = id,
					SequenceNumber = item.SequenceNumber, SessionTaskExecutionId = item.SessionTaskExecutionId,
					ClockEpochId = item.ClockEpochId, DocumentInstanceId = item.DocumentInstanceId,
					ClientWallClockAt = item.ClientWallClockAt.ToUniversalTime(),
					ClientMonotonicMicroseconds = item.ClientMonotonicMicroseconds, ServerReceivedAt = Now,
					EventType = item.EventType, SchemaVersion = item.SchemaVersion,
					Payload = item.Payload.GetRawText(), ContentHash = hash });
				s.Accept(item.SequenceNumber);
				accepted++;
			}

			var result4 = s.HighestAcceptedSequence;
			var result5 = State(s).Directive;
			return new BatchAcknowledgement(accepted, duplicates, result4, result5);
		}, ct);
	}

	/// <summary>
	/// Приймає знімки характеристик структури сторінки.
	/// </summary>
	public Task<DomFeatureBatchAcknowledgement> DomFeaturesAsync(Guid id, string token, DomFeatureSnapshotBatch body,
		CancellationToken ct)
	{
		return WithProducerAsync(id, token, async stream =>
		{
			Require(stream.ProducerType == ProducerType.Browser, "Browser credential required.", 403);
			Require(body.Items is not null && body.Items.All(x => x is not null), "Items must not contain null.");
			EnsureBatch(stream, body.Items?.Select(x => x.SequenceNumber).ToArray());
			var items = body.Items!;
			var allowedOrigin = await AllowedBrowserOriginAsync(stream, ct);
			foreach (var item in items)
			{
				EnsureEnvelope(item.Id, item.SequenceNumber, item.ClientMonotonicMicroseconds);
				Require(item.DocumentInstanceId == item.ClockEpochId,
					"DOM snapshot must use its document clock epoch.");
				ValidateDomFeatureSnapshot(item);
				Require(item.Origin == allowedOrigin, "Origin is outside this execution.", 403);
				var expectedFingerprint = Hash(new { item.PageKey, item.DevicePixelRatio, item.Coverage,
					item.Features });
				Require(item.Fingerprint == expectedFingerprint,
					"DOM snapshot fingerprint does not match its feature vector.", 409);
			}

			var epochIds = items.Select(x => x.ClockEpochId).Distinct().ToArray();
			var registeredEpochs = await db.Set<TelemetryClockEpoch>().Where(x => x.TelemetryStreamId == id
				&& epochIds.Contains(x.Id)).Select(x => x.Id).ToListAsync(ct);
			Require(registeredEpochs.Count == epochIds.Length, "Register the stream clock epoch first.", 409);
			var itemIds = items.Select(x => x.Id).ToArray();
			var sequences = items.Select(x => x.SequenceNumber).ToArray();
			var existing = await db.Set<DomFeatureSnapshot>().Where(x => itemIds.Contains(x.Id)
				|| (x.TelemetryStreamId == id && sequences.Contains(x.SequenceNumber))).ToListAsync(ct);
			var duplicates = 0;
			var accepted = 0;
			foreach (var item in items)
			{
				var matches = existing.Where(x => x.Id == item.Id || (x.TelemetryStreamId == id
					&& x.SequenceNumber == item.SequenceNumber)).ToArray();
				Require(matches.Length <= 1, "DOM snapshot identity conflict.", 409);
				var hash = Hash(item);
				if (matches.SingleOrDefault()is { } previous)
				{
					Require(previous.Id == item.Id && previous.TelemetryStreamId == id
						&& previous.SequenceNumber == item.SequenceNumber && previous.ContentHash == hash,
						"DOM snapshot identity/content conflict.", 409);
					duplicates++;
					continue;
				}

				Require(item.SequenceNumber > stream.HighestAcceptedDomSnapshotSequence,
					"Unseen DOM snapshot sequence is older than stream watermark.", 409);
				db.Add(new DomFeatureSnapshot { Id = item.Id, TelemetryStreamId = id,
					SequenceNumber = item.SequenceNumber, ClockEpochId = item.ClockEpochId,
					DocumentInstanceId = item.DocumentInstanceId,
					ClientWallClockAt = item.ClientWallClockAt.ToUniversalTime(),
					ClientMonotonicMicroseconds = item.ClientMonotonicMicroseconds, ServerReceivedAt = Now,
					Origin = item.Origin, PageKey = item.PageKey, Trigger = item.Trigger,
					SchemaVersion = item.SchemaVersion, ExtractorVersion = item.ExtractorVersion,
					Fingerprint = item.Fingerprint, DevicePixelRatio = item.DevicePixelRatio,
					ExtractionDurationMs = item.ExtractionDurationMs, Coverage = item.Coverage.GetRawText(),
					Features = item.Features.GetRawText(), ContentHash = hash });
				stream.AcceptDomSnapshot(item.SequenceNumber);
				accepted++;
			}

			var result6 = stream.HighestAcceptedDomSnapshotSequence;
			var result7 = State(stream).Directive;
			return new DomFeatureBatchAcknowledgement(accepted, duplicates, result6, result7);
		}, ct);
	}

	/// <summary>
	/// Обробляє вимірювання погляду.
	/// </summary>
	public Task<BatchAcknowledgement> GazeAsync(Guid id, string token, GazeBatch body, CancellationToken ct)
	{
		return WithProducerAsync(id, token, async s =>
		{
			Require(s.ProducerType == ProducerType.EyeTracking, "EyeTracking credential required.", 403);
			Require(body.Items is not null && body.Items.All(x => x is not null), "Items must not contain null.");
			EnsureBatch(s, body.Items?.Select(x => x.SequenceNumber).ToArray());
			var duplicates = 0;
			var accepted = 0;
			await EnsureTaskScopesAsync(s, body.Items!.Select(x => x.SessionTaskExecutionId), ct);
			foreach (var item in body.Items!)
			{
				EnsureEnvelope(item.Id, item.SequenceNumber, item.ClientMonotonicMicroseconds);
				Require(item.FrameSequenceNumber > 0 && double.IsFinite(item.InferenceLatencyMs)
					&& item.InferenceLatencyMs >= 0,
					"Invalid frame metadata.");
				Require(new[] { item.GazeYawRadians, item.GazePitchRadians, item.FaceConfidence,
					item.ScreenXNormalized, item.ScreenYNormalized, item.MeasuredXNormalized,
					item.MeasuredYNormalized, item.ScrollX, item.ScrollY }.All(x => x is null
					|| double.IsFinite(x.Value)),
					"Nonfinite gaze value.");
				Require(item.FaceConfidence is null or >= 0 and <= 1 && item.InvalidReason?.Length is null or <= 120,
					"Invalid confidence/reason.");
				Require(!item.RawIsValid || (item.GazeYawRadians.HasValue && item.GazePitchRadians.HasValue),
					"Valid gaze requires yaw/pitch.");
				if (item.CalibrationRunId is not null)
				{
					Require(item.RawIsValid && item.ScreenXNormalized.HasValue && item.ScreenYNormalized.HasValue
						&& item.CalibratedIsValid.HasValue,
						"Calibrated gaze requires valid raw values.");
					Require(await db.Set<CalibrationRun>().AnyAsync(x => x.Id == item.CalibrationRunId
						&& x.SessionId == s.SessionId,
						ct), "Calibration must belong to the same Session.", 403);
					Require(item.Zone2x2 is null or "0:0" or "0:1" or "1:0" or "1:1", "Invalid 2x2 zone.");
					Require(item.Zone3x3 is null || System.Text.RegularExpressions.Regex.IsMatch(item.Zone3x3,
						"^[0-2]:[0-2]$"), "Invalid 3x3 zone.");
				}
				else
				{
					Require(item.ScreenXNormalized is null && item.ScreenYNormalized is null
						&& item.CalibratedIsValid is null && item.Zone2x2 is null && item.Zone3x3 is null,
						"Coordinates require a calibration reference.");
				}

				Require(item.IsInsideMeasuredArea is null ? item.MeasuredXNormalized is null
					&& item.MeasuredYNormalized is null : item.IsInsideMeasuredArea.Value ? item.MeasuredXNormalized is >= 0 and <= 1
					&& item.MeasuredYNormalized is >= 0 and <= 1 : item.MeasuredXNormalized is null
					&& item.MeasuredYNormalized is null,
					"Invalid measured interface coordinates.");
				Require((item.ViewportWidth is null && item.ViewportHeight is null) || (item.ViewportWidth > 0
					&& item.ViewportHeight > 0),
					"Invalid gaze viewport.");
				await EnsureEpochAsync(id, item.ClockEpochId, ct);
				var hash = Hash(item);
				var matches = await db.Set<GazeSample>().Where(x => x.Id == item.Id || (x.TelemetryStreamId == id
					&& x.SequenceNumber == item.SequenceNumber)).Take(2).ToListAsync(ct);
				Require(matches.Count <= 1, "Gaze identity conflict.", 409);
				var old = matches.SingleOrDefault();
				if (old is not null)
				{
					Require(old.Id == item.Id && old.TelemetryStreamId == id
						&& old.SequenceNumber == item.SequenceNumber && old.ContentHash == hash,
						"Gaze identity/content conflict.", 409);
					duplicates++;
					continue;
				}

				Require(item.SequenceNumber > s.HighestAcceptedSequence,
					"Unseen sequence is older than stream watermark.", 409);
				db.Add(new GazeSample { Id = item.Id, SessionId = s.SessionId, TelemetryStreamId = id,
					SequenceNumber = item.SequenceNumber, SessionTaskExecutionId = item.SessionTaskExecutionId,
					ClockEpochId = item.ClockEpochId, ClientWallClockAt = item.ClientWallClockAt.ToUniversalTime(),
					ClientMonotonicMicroseconds = item.ClientMonotonicMicroseconds, ServerReceivedAt = Now,
					FrameSequenceNumber = item.FrameSequenceNumber, GazeYawRadians = item.GazeYawRadians,
					GazePitchRadians = item.GazePitchRadians, FaceConfidence = item.FaceConfidence,
					RawIsValid = item.RawIsValid, InvalidReason = item.InvalidReason,
					InferenceLatencyMs = item.InferenceLatencyMs, CalibrationRunId = item.CalibrationRunId,
					ScreenXNormalized = item.ScreenXNormalized, ScreenYNormalized = item.ScreenYNormalized,
					CalibratedIsValid = item.CalibratedIsValid, Zone2x2 = item.Zone2x2, Zone3x3 = item.Zone3x3,
					MeasuredXNormalized = item.MeasuredXNormalized, MeasuredYNormalized = item.MeasuredYNormalized,
					IsInsideMeasuredArea = item.IsInsideMeasuredArea, ViewportWidth = item.ViewportWidth,
					ViewportHeight = item.ViewportHeight, ScrollX = item.ScrollX, ScrollY = item.ScrollY,
					ContentHash = hash });
				s.Accept(item.SequenceNumber);
				accepted++;
			}

			var result8 = s.HighestAcceptedSequence;
			var result9 = State(s).Directive;
			return new BatchAcknowledgement(accepted, duplicates, result8, result9);
		}, ct);
	}

	#endregion


	#region Приватні методи

	private static DateTimeOffset MicrosecondPrecision(DateTimeOffset value)
	{
		return new(value.UtcTicks / 10 * 10, TimeSpan.Zero);
	}

	private static void Require(bool condition, string message, int status = 400)
	{
		if (!condition)
		{
			throw new TelemetryRequestException(status, message);
		}
	}

	private async Task<ProducerConnection> IssueProducerAsync(TelemetryStream stream, CancellationToken ct)
	{
		foreach (var previous in await db.Set<TelemetryProducerCredential>()
			.Where(x => x.TelemetryStreamId == stream.Id && x.RevokedAt == null).ToListAsync(ct))
		{
			previous.Revoke(Now);
		}

		var raw = tokens.Generate();
		var expires = Now.AddMinutes(30);
		db.Add(new TelemetryProducerCredential { TelemetryStreamId = stream.Id, TokenHash = tokens.Hash(raw),
			CreatedAt = Now, ExpiresAt = expires });
		await db.SaveChangesAsync(ct);
		var result1 = stream.SessionId;
		var result2 = stream.SessionInterfaceExecutionId;
		var result3 = stream.Id;
		var convertedString = stream.ProducerType.ToString();
		return new ProducerConnection(result1, result2, result3, convertedString, raw, expires);
	}

	// Усі операції приймання та збереження отримують блокування в тому самому порядку, що й зміни життєвого циклу.
	private async Task<T> WithProducerAsync<T>(Guid id, string raw, Func<TelemetryStream, Task<T>> operation,
		CancellationToken ct, bool allowClosed = false)
	{
		Require(!string.IsNullOrWhiteSpace(raw) && raw.Length <= 128, "Producer credential required.", 401);
		var hash = tokens.Hash(raw);
		var grant = await db.Set<TelemetryProducerCredential>().AsNoTracking()
			.SingleOrDefaultAsync(x => x.TokenHash == hash,
			ct);
		Require(grant is not null && grant.RevokedAt == null && grant.ExpiresAt > Now
			&& grant.Scope == "telemetry:write",
			"Invalid or expired producer credential.", 401);
		Require(grant!.TelemetryStreamId == id, "Wrong producer stream.", 403);
		var identity = await db.Set<TelemetryStream>().AsNoTracking().SingleAsync(x => x.Id == id, ct);
		await using var transaction = await db.Database.BeginTransactionAsync(ct);
		var sessionId = identity.SessionId;
		var executionId = identity.SessionInterfaceExecutionId;
		var session = await db.Sessions.FromSqlInterpolated($"SELECT * FROM sessions WHERE id = {sessionId} FOR UPDATE")
			.SingleAsync(ct);
		var execution = await db.SessionInterfaceExecutions.FromSqlInterpolated($"SELECT * FROM session_interface_executions WHERE id = {executionId} FOR UPDATE")
			.SingleAsync(ct);
		var stream = await db.Set<TelemetryStream>()
			.FromSqlInterpolated($"SELECT * FROM telemetry_streams WHERE id = {id} FOR UPDATE").SingleAsync(ct);
		// Після очікування блокувань перевіряємо доступ повторно: паралельна заміна токена могла його скасувати.
		Require(await db.Set<TelemetryProducerCredential>().AnyAsync(x => x.Id == grant.Id && x.RevokedAt == null
			&& x.ExpiresAt > Now,
			ct), "Credential revoked.", 401);
		if (!allowClosed)
		{
			Require(session.Status == SessionStatus.InProgress
				&& execution.Status is InterfaceExecutionStatus.Pending or InterfaceExecutionStatus.InProgress
				&& stream.Status is not (TelemetryStreamStatus.Sealed or TelemetryStreamStatus.Revoked),
				"Telemetry is closed.", 410);
		}

		if (session.Status == SessionStatus.InProgress && execution.Status == InterfaceExecutionStatus.InProgress)
		{
			stream.Activate(Now);
		}

		var result = await operation(stream);
		await db.SaveChangesAsync(ct);
		await transaction.CommitAsync(ct);
		return result;
	}

	private static StreamAcknowledgement State(TelemetryStream stream)
	{
		return new(stream.Status.ToString(),
			stream.Status == TelemetryStreamStatus.Active ? "continue" : stream.Status == TelemetryStreamStatus.Prepared ? "wait" : "stop",
			stream.HighestAcceptedSequence, stream.HighestAcceptedDomSnapshotSequence);
	}

	private static void EnsureEnvelope(Guid id, long sequence, long monotonic)
	{
		Require(id != Guid.Empty && sequence > 0 && monotonic >= 0, "Invalid item envelope.");
	}

	private static void EnsureBatch(TelemetryStream stream, long[]? sequences)
	{
		Require(stream.Status is TelemetryStreamStatus.Active or TelemetryStreamStatus.Stopping,
			"Execution has not started or stream is closed.", 409);
		Require(sequences?.Length is> 0 and <= 500, "Batch must contain 1..500 items.");
		Require(sequences!.Zip(sequences!.Skip(1)).All(AllEnsureBatch), "Batch sequence must strictly increase.");
	}

	private async Task EnsureEpochAsync(Guid streamId, Guid epochId, CancellationToken ct)
	{
		Require(await db.Set<TelemetryClockEpoch>().AnyAsync(x => x.Id == epochId && x.TelemetryStreamId == streamId,
			ct), "Register the stream clock epoch first.", 409);
	}

	private async Task EnsureTaskScopesAsync(TelemetryStream stream, IEnumerable<Guid?> taskIds, CancellationToken ct)
	{
		var ids = taskIds.Where(GetHasValue).Select(GetValue).Distinct().ToArray();
		if (ids.Length == 0)
		{
			return;
		}

		var valid = await db.SessionTaskExecutions.CountAsync(x => ids.Contains(x.Id)
			&& x.SessionInterfaceExecutionId == stream.SessionInterfaceExecutionId,
			ct);
		Require(valid == ids.Length, "Task execution is outside this telemetry stream.", 403);
	}

	private async Task<string> AllowedBrowserOriginAsync(TelemetryStream stream, CancellationToken ct)
	{
		var definitionId = await db.SessionInterfaceExecutions.Where(x => x.Id == stream.SessionInterfaceExecutionId)
			.Select(x => x.ExperimentInterfaceId).SingleAsync(ct);
		var definition = await db.ExperimentInterfaces.Where(x => x.Id == definitionId)
			.Select(x => new { x.DeliveryMode, x.StartUrl }).SingleAsync(ct);
		return definition.DeliveryMode switch
		{
			InterfaceDeliveryMode.External => OriginOf(definition.StartUrl, "External interface StartUrl",
				requireOriginOnly: false),
			InterfaceDeliveryMode.Hosted => OriginOf(configuration["HostedInterfaces:Origin"],
				"HostedInterfaces:Origin", requireOriginOnly: true),
			_ => throw new TelemetryRequestException(409, "Unsupported interface delivery mode.")};
	}

	private static void ValidateDomFeatureSnapshot(DomFeatureSnapshotItem item)
	{
		Require(item.SchemaVersion == 1 && item.ExtractorVersion == "rendered-dom-features/1.0.0-spike",
			"Unsupported DOM feature schema/extractor version.");
		Require(item.Trigger is "execution-start" or "document-ready" or "dom-mutation" or "spa-navigation" or "viewport-change",
			"Unknown DOM feature snapshot trigger.");
		Require(item.ExtractorVersion.Length <= 100
			&& System.Text.RegularExpressions.Regex.IsMatch(item.Fingerprint ?? "",
			"^[a-f0-9]{64}$") && double.IsFinite(item.DevicePixelRatio) && item.DevicePixelRatio > 0
				&& double.IsFinite(item.ExtractionDurationMs) && item.ExtractionDurationMs >= 0,
				"Invalid DOM feature metadata.");
		Require(Uri.TryCreate(item.Origin, UriKind.Absolute, out var origin) && origin.Scheme == Uri.UriSchemeHttps
			&& origin.GetLeftPart(UriPartial.Authority) == item.Origin,
			"Only target origin, not a full URL, is permitted.");
		Require(System.Text.RegularExpressions.Regex.IsMatch(item.PageKey ?? "", "^p1_[A-Za-z0-9_-]{22}$"),
			"Privacy-safe pageKey required.");
		Require(item.Coverage.ValueKind == JsonValueKind.Object && item.Features.ValueKind == JsonValueKind.Object
			&& Encoding.UTF8.GetByteCount(item.Coverage.GetRawText()) <= 1024
			&& Encoding.UTF8.GetByteCount(item.Features.GetRawText()) <= 8192,
			"Invalid or oversized DOM feature payload.");
		var coverageProperties = item.Coverage.EnumerateObject().ToArray();
		Require(coverageProperties.Select(GetName).Distinct(StringComparer.Ordinal)
			.Count() == coverageProperties.Length,
			"Duplicate DOM coverage fields are not permitted.");
		var coverage = coverageProperties.ToDictionary(GetName, GetValue2);
		Require(coverage.Count == 5 && coverage.TryGetValue("frameScope", out var frame)
			&& frame.ValueKind == JsonValueKind.String && frame.GetString() == "main-frame-only"
			&& coverage.TryGetValue("domScope",
			out var scope) && scope.ValueKind == JsonValueKind.String && scope.GetString() == "light-dom-only"
				&& coverage.TryGetValue("iframeContentsTraversed",
			out var iframe) && iframe.ValueKind == JsonValueKind.False && coverage.TryGetValue("shadowDomTraversed",
			out var shadow) && shadow.ValueKind == JsonValueKind.False && coverage.TryGetValue("shadowHostDetection",
			out var detection) && detection.ValueKind == JsonValueKind.String
				&& detection.GetString() == "open-only", "Invalid DOM feature coverage metadata.");
		var integerFeatures = new HashSet<string>
		{
			"totalDomNodes",
			"visibleDomNodes",
			"maxDomDepth",
			"buttonsCount",
			"linksCount",
			"inputsCount",
			"selectsCount",
			"textareasCount",
			"formsCount",
			"imagesCount",
			"interactiveElementsCount",
			"headingsCount",
			"listsCount",
			"tablesCount",
			"dialogsCount",
			"navigationLandmarksCount",
			"semanticLandmarksCount",
			"visibleTextBlocksCount",
			"viewportWidth",
			"viewportHeight",
			"documentWidth",
			"documentHeight",
			"iframeElementsCount",
			"shadowHostCount"
		};
		var numericFeatures = new HashSet<string>(integerFeatures)
		{
			"meanDomDepth",
			"scrollablePageRatio",
			"interactiveElementsPerViewport",
			"interactiveDensity"
		};
		var featureProperties = item.Features.EnumerateObject().ToArray();
		Require(featureProperties.Select(GetName).Distinct(StringComparer.Ordinal).Count() == featureProperties.Length,
			"Duplicate DOM feature fields are not permitted.");
		var features = featureProperties.ToDictionary(GetName, GetValue2);
		Require(features.Count == numericFeatures.Count && features.Keys.All(numericFeatures.Contains),
			"DOM feature vector must contain only the approved v1 fields.");
		foreach (var(name, value)in features)
		{
			Require(value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)
				&& double.IsFinite(number) && number >= 0 && (!integerFeatures.Contains(name)
				|| value.TryGetInt64(out _)),
				"Invalid DOM feature value.");
		}

		var total = features["totalDomNodes"].GetInt64();
		var visible = features["visibleDomNodes"].GetInt64();
		var interactive = features["interactiveElementsCount"].GetInt64();
		Require(visible <= total && interactive <= visible && features["interactiveDensity"].GetDouble() <= 1,
			"Inconsistent DOM feature vector.");
	}

	private static void ValidateBrowserPayload(BrowserItem item)
	{
		Require(item.EventType is "document-start" or "document-ready" or "document-stop" or "page-navigation" or "viewport-change" or "click" or "scroll" or "pointer" or "result-confirmed" or "input-activity" or "pointer-leave" or "meaningful-interaction" or "task-started" or "state-changed" or "focus-lost" or "focus-restored" or "visibility-changed" or "error" or "task-completed" or "task-failed" or "technical-delay-start" or "technical-delay-end" or "technical-failure",
			"Unknown browser event.");
		var payloadKind = item.Payload.TryGetProperty("kind", out var kindValue)
			&& kindValue.ValueKind == JsonValueKind.String ? kindValue.GetString() : null;
		var payloadLimit = payloadKind is "reference-step-checkpoint" or "participant-step-completed" ? 1_000_000 : 8192;
		Require(item.Payload.ValueKind == JsonValueKind.Object
			&& Encoding.UTF8.GetByteCount(item.Payload.GetRawText()) <= payloadLimit,
			"Invalid or oversized browser payload.");
		var allowed = new HashSet<string>
		{
			"origin",
			"pageKey",
			"viewportWidth",
			"viewportHeight",
			"readyState",
			"clientX",
			"clientY",
			"scrollX",
			"scrollY",
			"previousScrollX",
			"previousScrollY",
			"deltaX",
			"deltaY",
			"element",
			"devicePixelRatio",
			"pageX",
			"pageY",
			"normalizedX",
			"normalizedY",
			"logicalStateId",
			"action",
			"actionType",
			"valueCategory",
			"errorType",
			"severity",
			"weight",
			"relatedElement",
			"description",
			"focusState",
			"visibilityState",
			"taskSuccess",
			"tag",
			"role",
			"inputType",
			"kind",
			"stepId",
			"pathIndex",
			"before",
			"after",
			"semanticActions",
			"durationMs",
			"timingPolicy",
			"resultObservedAt",
			"detectedSignature",
			"verificationMethod",
			"verificationScore",
			"targetKey"
		};
		if (payloadKind == "screen-observer-health")
		{
			allowed.UnionWith(new[] { "observerVersion", "documentVisible", "heartbeatIntervalMs",
				"navigationAnchorsAvailable", "navigationAnchorCount", "identityBasis" });
		}

		Require(item.Payload.EnumerateObject().All(p => allowed.Contains(p.Name)), "Unapproved browser payload field.");
		var healthFields = new HashSet<string>
		{
			"observerVersion",
			"documentVisible",
			"heartbeatIntervalMs",
			"navigationAnchorsAvailable",
			"navigationAnchorCount",
			"identityBasis"
		};
		foreach (var property in item.Payload.EnumerateObject().Where(p => healthFields.Contains(p.Name)))
		{
			Require(property.Name switch
			{
				"observerVersion" => property.Value.ValueKind == JsonValueKind.String
					&& property.Value.GetString() == "screen-observer-v4",
				"identityBasis" => property.Value.ValueKind == JsonValueKind.String
					&& property.Value.GetString()is "route-only" or "retained-navigation" or "route-and-selected-navigation",
				"documentVisible" or "navigationAnchorsAvailable" => property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False,
				"heartbeatIntervalMs" => property.Value.ValueKind == JsonValueKind.Number
					&& property.Value.TryGetInt32(out var interval) && interval > 0 && interval <= 60000,
				"navigationAnchorCount" => property.Value.ValueKind == JsonValueKind.Number
					&& property.Value.TryGetInt32(out var count) && count >= 0 && count <= 10000000,
				_ => false
			}, "Invalid screen observer health metadata.");
		}

		var strings = new HashSet<string>
		{
			"timingPolicy",
			"logicalStateId",
			"action",
			"actionType",
			"valueCategory",
			"errorType",
			"severity",
			"relatedElement",
			"description",
			"focusState",
			"visibilityState",
			"tag",
			"kind",
			"stepId",
			"verificationMethod",
			"resultObservedAt"
		};
		Require(!item.Payload.TryGetProperty("timingPolicy", out var timingPolicy)
			|| payloadKind == "reference-step-checkpoint" && timingPolicy.ValueKind == JsonValueKind.String
			&& timingPolicy.GetString() == "active-reference-v2",
			"Unsupported reference timing policy.");
		var nullableStrings = new HashSet<string>
		{
			"role",
			"inputType",
			"targetKey"
		};
		var nested = new HashSet<string>
		{
			"before",
			"after",
			"semanticActions",
			"detectedSignature"
		};
		foreach (var property in item.Payload.EnumerateObject()
			.Where(p => p.Name is not ("origin" or "pageKey" or "readyState" or "element")
			&& !strings.Contains(p.Name) && !nullableStrings.Contains(p.Name) && !nested.Contains(p.Name)
			&& !healthFields.Contains(p.Name) && p.Name != "taskSuccess"))
		// Попередні версії браузерного клієнта записували недоступні нормалізовані координати як null.
		// Зберігаємо відсутність вимірювання, не відхиляючи весь накопичений пакет.
		{
			Require(((property.Name is "normalizedX" or "normalizedY")
				&& property.Value.ValueKind == JsonValueKind.Null)
				|| (property.Value.ValueKind == JsonValueKind.Number && property.Value.TryGetDouble(out var value)
				&& double.IsFinite(value) && Math.Abs(value) <= 10000000),
				$"Invalid numeric browser payload field '{property.Name}' ({property.Value.ValueKind}).");
		}

		foreach (var property in item.Payload.EnumerateObject().Where(p => strings.Contains(p.Name)))
		{
			Require(property.Value.ValueKind == JsonValueKind.String && property.Value.GetString()!.Length <= 500,
				"Invalid semantic browser payload.");
		}

		foreach (var property in item.Payload.EnumerateObject().Where(p => nullableStrings.Contains(p.Name)))
		{
			Require(property.Value.ValueKind == JsonValueKind.Null
				|| (property.Value.ValueKind == JsonValueKind.String && property.Value.GetString()!.Length <= 64),
				"Invalid semantic element category.");
		}

		if (item.Payload.TryGetProperty("stepId", out var stepId))
		{
			Require(stepId.ValueKind == JsonValueKind.String && Guid.TryParse(stepId.GetString(), out _),
				"Invalid task step identifier.");
		}

		if (payloadKind is not null)
		{
			Require((payloadKind == "measurement-2" && item.EventType == "document-start")
				|| (payloadKind == "input" && item.EventType == "input-activity")
				|| ((payloadKind is "screen-visit" or "screen-observer-health")
				&& item.EventType == "state-changed")
				|| payloadKind is "reference-step-checkpoint" or "reference-recording-cancelled" or "participant-step-completed" or "failed-completion-attempt" or "verification-unconfirmed",
				"Unknown step event kind.");
		}

		if (item.Payload.TryGetProperty("semanticActions", out var actions))
		{
			ValidateSemanticActions(actions);
		}

		if (item.Payload.TryGetProperty("targetKey", out var targetKey))
		{
			Require(targetKey.ValueKind == JsonValueKind.String
				&& System.Text.RegularExpressions.Regex.IsMatch(targetKey.GetString()!,
				"^[a-f0-9]{64}$"), "Invalid target fingerprint.");
		}

		if (item.Payload.TryGetProperty("verificationScore", out var score))
		{
			Require(score.TryGetDouble(out var similarity) && similarity is >= 0 and <= 1, "Invalid similarity score.");
		}

		if (item.Payload.TryGetProperty("resultObservedAt", out var observedAt))
		{
			Require(observedAt.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(observedAt.GetString(),
				out var observed) && observed <= item.ClientWallClockAt
					&& observed >= item.ClientWallClockAt.AddHours(-24), "Invalid result observation timestamp.");
		}

		if (payloadKind == "screen-visit")
		{
			Require(item.Payload.TryGetProperty("logicalStateId", out var screenId)
				&& screenId.ValueKind == JsonValueKind.String
				&& System.Text.RegularExpressions.Regex.IsMatch(screenId.GetString()!,
				"^screen-v[23]:[a-f0-9]{64}$"), "Invalid screen identity.");
		}

		if (payloadKind == "reference-step-checkpoint")
		{
			Require(item.EventType == "state-changed" && item.Payload.TryGetProperty("before", out _)
				&& item.Payload.TryGetProperty("after",
				out _) && item.Payload.TryGetProperty("detectedSignature",
				out _), "Incomplete reference checkpoint payload.");
			var before = item.Payload.GetProperty("before");
			var after = item.Payload.GetProperty("after");
			var detected = item.Payload.GetProperty("detectedSignature");
			ValidateSanitizedPageState(before);
			ValidateSanitizedPageState(after);
			ValidateDetectedSignature(detected);
		}

		if (item.Payload.TryGetProperty("taskSuccess", out var success))
		{
			Require(success.ValueKind is JsonValueKind.True or JsonValueKind.False, "Invalid task outcome.");
		}

		if (item.Payload.TryGetProperty("readyState", out var ready))
		{
			Require(ready.ValueKind == JsonValueKind.String
				&& ready.GetString()is "loading" or "interactive" or "complete",
				"Invalid document state.");
		}

		Require(item.Payload.TryGetProperty("origin", out var origin) && origin.ValueKind == JsonValueKind.String
			&& Uri.TryCreate(origin.GetString(),
			UriKind.Absolute, out var uri) && uri.Scheme == "https"
				&& uri.GetLeftPart(UriPartial.Authority) == origin.GetString(),
				"Only target origin, not a full URL, is permitted.");
		Require(item.Payload.TryGetProperty("pageKey", out var page) && page.ValueKind == JsonValueKind.String
			&& System.Text.RegularExpressions.Regex.IsMatch(page.GetString()!,
			"^p1_[A-Za-z0-9_-]{22}$"), "Privacy-safe pageKey required.");
		if (item.Payload.TryGetProperty("element", out var element))
		{
			Require(element.ValueKind == JsonValueKind.Object, "Invalid element descriptor.");
			var elementFields = new HashSet<string>
			{
				"elementInstanceId",
				"tag",
				"role",
				"type",
				"domDepth",
				"rect"
			};
			Require(element.EnumerateObject().All(p => elementFields.Contains(p.Name)),
				"Raw DOM attributes are not permitted.");
			Require(element.TryGetProperty("elementInstanceId", out var instance)
				&& instance.ValueKind == JsonValueKind.String
				&& System.Text.RegularExpressions.Regex.IsMatch(instance.GetString()!,
				"^element-[0-9]+$"), "Local element identifier required.");
			foreach (var name in new[]
			{
				"tag",
				"role",
				"type"
			}

			)
			{
				if (element.TryGetProperty(name, out var attribute))
				{
					Require(attribute.ValueKind == JsonValueKind.Null
						|| (attribute.ValueKind == JsonValueKind.String
						&& System.Text.RegularExpressions.Regex.IsMatch(attribute.GetString()!,
						"^[a-z][a-z0-9-]{0,63}$")), "Invalid element category.");
				}
			}

			if (element.TryGetProperty("domDepth", out var depth))
			{
				Require(depth.ValueKind == JsonValueKind.Number && depth.TryGetInt32(out var value)
					&& value is >= 0 and <= 512,
					"Invalid DOM depth.");
			}

			if (element.TryGetProperty("rect", out var rect))
			{
				Require(rect.ValueKind == JsonValueKind.Object && rect.EnumerateObject().All(AllValidateBrowserPayload),
					"Invalid element rectangle.");
			}
		}
	}

	private static void ValidateSemanticActions(JsonElement actions)
	{
		Require(actions.ValueKind == JsonValueKind.Array && actions.GetArrayLength() <= 1000,
			"Invalid semantic action sequence.");
		var allowed = new HashSet<string>
		{
			"action",
			"tag",
			"role",
			"inputType",
			"targetKey"
		};
		foreach (var action in actions.EnumerateArray())
		{
			Require(action.ValueKind == JsonValueKind.Object && action.EnumerateObject()
				.All(x => allowed.Contains(x.Name)),
				"Unsafe semantic action.");
			if (action.TryGetProperty("targetKey", out var key))
			{
				Require(key.ValueKind == JsonValueKind.String
					&& System.Text.RegularExpressions.Regex.IsMatch(key.GetString()!,
					"^[a-f0-9]{64}$"), "Invalid action fingerprint.");
			}

			foreach (var value in action.EnumerateObject())
			{
				Require(value.Value.ValueKind == JsonValueKind.Null
					|| (value.Value.ValueKind == JsonValueKind.String && value.Value.GetString()!.Length <= 64),
					"Invalid semantic action value.");
			}
		}
	}

	private static void ValidateSanitizedPageState(JsonElement state)
	{
		var allowed = new HashSet<string>
		{
			"schemaVersion",
			"origin",
			"pathname",
			"title",
			"viewport",
			"scroll",
			"elements",
			"semantic",
			"truncated",
			"observations",
			"ready",
			"pageIdentity",
			"screen"
		};
		Require(state.ValueKind == JsonValueKind.Object && state.EnumerateObject().All(x => allowed.Contains(x.Name)),
			"Unsafe checkpoint state.");
		Require(state.TryGetProperty("schemaVersion", out var version) && version.TryGetInt32(out var schema)
			&& schema == 1,
			"Unsupported checkpoint schema.");
		if (state.TryGetProperty("screen", out var screen))
		{
			Require(Experiments.ExternalResultRules.ValidScreen(screen), "Invalid automatic screen model.");
		}

		if (state.TryGetProperty("observations", out var observations))
		{
			Require(Experiments.ExternalResultRules.ValidObservations(observations, 2500),
				"Invalid result observations.");
		}

		if (state.TryGetProperty("ready", out var ready))
		{
			Require(ready.ValueKind is JsonValueKind.True or JsonValueKind.False, "Invalid result readiness.");
		}

		if (state.TryGetProperty("pageIdentity", out var pageIdentity))
		{
			Require(pageIdentity.ValueKind == JsonValueKind.String
				&& System.Text.RegularExpressions.Regex.IsMatch(pageIdentity.GetString()!,
				"^$|^[a-f0-9]{64}$"), "Invalid page identity.");
		}

		Require(state.TryGetProperty("origin", out var origin) && origin.ValueKind == JsonValueKind.String
			&& Uri.TryCreate(origin.GetString(),
			UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
				&& uri.GetLeftPart(UriPartial.Authority) == origin.GetString(), "Unsafe checkpoint origin.");
		Require(state.TryGetProperty("pathname", out var path) && path.ValueKind == JsonValueKind.String
			&& path.GetString()!.Length <= 2048 && !path.GetString()!.Contains('?') && !path.GetString()!.Contains('#'),
			"Unsafe checkpoint path.");
		Require(state.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String
			&& System.Text.RegularExpressions.Regex.IsMatch(title.GetString()!,
			"^$|^title-[a-f0-9]{8}$"), "Raw page title is not permitted.");
		Require(state.TryGetProperty("elements", out var elements) && elements.ValueKind == JsonValueKind.Array
			&& elements.GetArrayLength() <= 500,
			"Invalid checkpoint elements.");
		var elementFields = new HashSet<string>
		{
			"locatorHash",
			"tag",
			"role",
			"type",
			"visible",
			"checked",
			"selected",
			"disabled",
			"expanded",
			"bounds"
		};
		foreach (var element in elements.EnumerateArray())
		{
			Require(element.ValueKind == JsonValueKind.Object && element.EnumerateObject()
				.All(x => elementFields.Contains(x.Name)),
				"Raw DOM data is not permitted.");
			Require(element.TryGetProperty("locatorHash", out var hash) && hash.ValueKind == JsonValueKind.String
				&& System.Text.RegularExpressions.Regex.IsMatch(hash.GetString()!,
				"^e[a-f0-9]{8}$"), "Invalid checkpoint locator.");
		}

		Require(state.TryGetProperty("viewport", out var viewport) && viewport.ValueKind == JsonValueKind.Object
			&& viewport.EnumerateObject().All(AllValidateSanitizedPageState),
			"Invalid checkpoint viewport.");
		Require(state.TryGetProperty("scroll", out var scroll) && scroll.ValueKind == JsonValueKind.Object
			&& scroll.EnumerateObject().All(AllValidateSanitizedPageState2),
			"Invalid checkpoint scroll.");
		Require(state.TryGetProperty("semantic", out var semantic) && semantic.ValueKind == JsonValueKind.Object
			&& semantic.EnumerateObject().All(AllValidateSanitizedPageState3),
			"Invalid checkpoint semantic state.");
	}

	private static void ValidateDetectedSignature(JsonElement detected)
	{
		if (detected.ValueKind == JsonValueKind.Object && detected.TryGetProperty("rule", out var candidate)
			&& candidate.ValueKind == JsonValueKind.Object && candidate.TryGetProperty("version",
			out _))
		{
			Require(detected.EnumerateObject().All(AllValidateDetectedSignature)
				&& Experiments.ExternalResultRules.IsUsable(candidate) && detected.TryGetProperty("summary",
				out var summary) && summary.ValueKind == JsonValueKind.String && summary.GetString()!.Length <= 200,
					"Invalid reviewed result rule.");
			return;
		}

		Require(detected.ValueKind == JsonValueKind.Object && detected.EnumerateObject()
			.All(AllValidateDetectedSignature) && detected.TryGetProperty("rule",
			out var ruleValue) && ruleValue.ValueKind == JsonValueKind.Object && ruleValue.EnumerateObject()
				.All(AllValidateDetectedSignature3) && detected.TryGetProperty("summary",
			out var summaryValue) && summaryValue.ValueKind == JsonValueKind.String
				&& summaryValue.GetString()!.Length <= 200, "Invalid completion signature proposal.");
		var rule = detected.GetProperty("rule");
		if (rule.TryGetProperty("pathname", out var pathname))
		{
			Require(pathname.ValueKind == JsonValueKind.String && pathname.GetString()!.Length <= 2048
				&& !pathname.GetString()!.Contains('?') && !pathname.GetString()!.Contains('#'),
				"Invalid completion pathname.");
		}

		foreach (var property in new[]
		{
			"requiredElementHashes",
			"requiredCheckedElementHashes",
			"requiredSelectedElementHashes",
			"requiredExpandedElementHashes"
		}

		)
		{
			if (!rule.TryGetProperty(property, out var hashes))
			{
				continue;
			}

			Require(hashes.ValueKind == JsonValueKind.Array && hashes.GetArrayLength() <= 100
				&& hashes.EnumerateArray().All(AllValidateDetectedSignature4),
				"Invalid completion element hashes.");
		}

		if (rule.TryGetProperty("minSelectedControls", out var minimum))
		{
			Require(minimum.TryGetInt32(out var count) && count is >= 0 and <= 500,
				"Invalid selected-control requirement.");
		}
	}

	private static string Hash<T>(T body)
	{
		using var buffer = new MemoryStream();
		using (var writer = new Utf8JsonWriter(buffer))
		{
			WriteCanonical(writer, JsonSerializer.SerializeToElement(body, JsonOptions));
		}

		return Convert.ToHexStringLower(SHA256.HashData(buffer.ToArray()));
	}

	private static string OriginOf(string? value, string settingName, bool requireOriginOnly)
	{
		Require(Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp
			|| uri.Scheme == Uri.UriSchemeHttps) && (!requireOriginOnly || (uri.Scheme == Uri.UriSchemeHttps
			&& uri.GetLeftPart(UriPartial.Authority) == value)),
			requireOriginOnly ? $"{settingName} must be an HTTPS origin." : $"{settingName} must be an absolute HTTP or HTTPS URL.",
			500);
		return uri!.GetLeftPart(UriPartial.Authority);
	}

	private static void WriteCanonical(Utf8JsonWriter writer, JsonElement value)
	{
		if (value.ValueKind == JsonValueKind.Object)
		{
			writer.WriteStartObject();
			foreach (var property in value.EnumerateObject().OrderBy(GetName, StringComparer.Ordinal))
			{
				writer.WritePropertyName(property.Name);
				WriteCanonical(writer, property.Value);
			}

			writer.WriteEndObject();
		}
		else if (value.ValueKind == JsonValueKind.Array)
		{
			writer.WriteStartArray();
			foreach (var element in value.EnumerateArray())
			{
				WriteCanonical(writer, element);
			}

			writer.WriteEndArray();
		}
		else if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number))
		{
			writer.WriteNumberValue(number);
		}
		else
		{
			value.WriteTo(writer);
		}
	}

	private TelemetryStreamView SelectList(TelemetryStream x)
	{
		var result10 = x.Id;
		var result11 = x.SessionInterfaceExecutionId;
		var convertedString12 = x.ProducerType.ToString();
		var convertedString13 = x.Status.ToString();
		return new TelemetryStreamView(result10, result11, convertedString12, convertedString13,
			x.HighestAcceptedSequence, x.IsIncomplete, x.HighestAcceptedDomSnapshotSequence, x.DomSnapshotsIncomplete);
	}

	private Task<StreamAcknowledgement> HandleHeartbeat(TelemetryStream s)
	{
		return Task.FromResult(State(s));
	}

	private static bool AllEnsureBatch((long First, long Second) x)
	{
		return x.First < x.Second;
	}

	private bool GetHasValue(Guid? x)
	{
		return x.HasValue;
	}

	private Guid GetValue(Guid? x)
	{
		return x!.Value;
	}

	private static string GetName(JsonProperty x)
	{
		return x.Name;
	}

	private static JsonElement GetValue2(JsonProperty x)
	{
		return x.Value;
	}

	private static bool AllValidateBrowserPayload(JsonProperty p)
	{
		return p.Name is "x" or "y" or "width" or "height" && p.Value.ValueKind == JsonValueKind.Number
			&& double.IsFinite(p.Value.GetDouble());
	}

	private static bool AllValidateSanitizedPageState(JsonProperty x)
	{
		return (x.Name is "width" or "height" or "devicePixelRatio") && x.Value.ValueKind == JsonValueKind.Number;
	}

	private static bool AllValidateSanitizedPageState2(JsonProperty x)
	{
		return (x.Name is "x" or "y") && x.Value.ValueKind == JsonValueKind.Number;
	}

	private static bool AllValidateSanitizedPageState3(JsonProperty x)
	{
		return (x.Name is "dialogs" or "invalidControls" or "selectedControls") && x.Value.TryGetInt32(out _);
	}

	private static bool AllValidateDetectedSignature(JsonProperty x)
	{
		return x.Name is "rule" or "summary";
	}

	private static bool AllValidateDetectedSignature3(JsonProperty x)
	{
		return x.Name is "pathname" or "requiredElementHashes" or "requiredCheckedElementHashes" or "requiredSelectedElementHashes" or "requiredExpandedElementHashes" or "minSelectedControls";
	}

	private static bool AllValidateDetectedSignature4(JsonElement hash)
	{
		return hash.ValueKind == JsonValueKind.String && System.Text.RegularExpressions.Regex.IsMatch(hash.GetString()!,
			"^e[a-f0-9]{8}$");
	}

	#endregion
}
