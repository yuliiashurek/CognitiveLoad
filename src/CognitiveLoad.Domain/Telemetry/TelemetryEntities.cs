using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Telemetry;

public enum ProducerType : short
{
	Browser = 1,
	EyeTracking = 2
}

public enum TelemetryStreamStatus : short
{
	Prepared = 1,
	Active = 2,
	Stopping = 3,
	Sealed = 4,
	Revoked = 5
}

public sealed class SessionAccessCredential
{
	public Guid Id { get; init; } = Guid.NewGuid();
	public Guid SessionId { get; init; }
	public byte[] TokenHash { get; init; } = [];
	public DateTimeOffset CreatedAt { get; init; }
	public DateTimeOffset ExpiresAt { get; init; }
	public DateTimeOffset? RevokedAt { get; private set; }


	#region Публічні методи

	/// <summary>
	/// Скасовує доступ за посиланням.
	/// </summary>
	public void Revoke(DateTimeOffset now)
	{
		RevokedAt ??= now;
	}

	#endregion
}

public class TelemetryProducerCredential
{
	public Guid Id { get; init; } = Guid.NewGuid();
	public Guid TelemetryStreamId { get; init; }
	public byte[] TokenHash { get; init; } = [];
	public string Scope { get; init; } = "telemetry:write";
	public DateTimeOffset CreatedAt { get; init; }
	public DateTimeOffset ExpiresAt { get; init; }
	public DateTimeOffset? RevokedAt { get; private set; }


	#region Публічні методи

	/// <summary>
	/// Скасовує доступ за посиланням.
	/// </summary>
	public void Revoke(DateTimeOffset now)
	{
		RevokedAt ??= now;
	}

	#endregion
}

public class TelemetryStream
{
	public Guid Id { get; private set; }
	public Guid SessionId { get; private set; }
	public Guid SessionInterfaceExecutionId { get; private set; }
	public ProducerType ProducerType { get; private set; }
	public string ProducerVersion { get; private set; } = "";
	public int SchemaVersion { get; private set; } = 1;
	public TelemetryStreamStatus Status { get; private set; } = TelemetryStreamStatus.Prepared;
	public DateTimeOffset RegisteredAt { get; private set; }
	public DateTimeOffset? StartedAt { get; private set; }
	public DateTimeOffset? StopRequestedAt { get; private set; }
	public DateTimeOffset? SealedAt { get; private set; }
	public long HighestAcceptedSequence { get; private set; }
	public long? FinalSequenceNumber { get; private set; }
	public long HighestAcceptedDomSnapshotSequence { get; private set; }
	public long? FinalDomSnapshotSequenceNumber { get; private set; }
	public bool DomSnapshotsIncomplete { get; private set; }
	public bool IsIncomplete { get; private set; }


	#region Публічні методи

	public TelemetryStream(Guid id, Guid sessionId, Guid executionId, ProducerType type, string version,
		DateTimeOffset now)
	{
		Id = Guard.Identifier(id, nameof(id));
		SessionId = Guard.Identifier(sessionId, nameof(sessionId));
		SessionInterfaceExecutionId = Guard.Identifier(executionId, nameof(executionId));
		if (!Enum.IsDefined(type))
		{
			throw new DomainRuleViolationException("Unsupported producer type.");
		}

		ProducerType = type;
		ProducerVersion = version;
		RegisteredAt = now;
	}

	/// <summary>
	/// Активує запис потоку телеметрії.
	/// </summary>
	public void Activate(DateTimeOffset now)
	{
		if (Status != TelemetryStreamStatus.Prepared)
		{
			return;
		}

		Status = TelemetryStreamStatus.Active;
		StartedAt = now;
	}

	/// <summary>
	/// Запитує завершення запису потоку телеметрії.
	/// </summary>
	public void RequestStop(DateTimeOffset now)
	{
		if (Status is TelemetryStreamStatus.Sealed or TelemetryStreamStatus.Revoked)
		{
			return;
		}

		Status = TelemetryStreamStatus.Stopping;
		StopRequestedAt ??= now;
	}

	/// <summary>
	/// Фіксує прийняті дані потоку телеметрії.
	/// </summary>
	public void Accept(long sequence)
	{
		if (Status is not (TelemetryStreamStatus.Active or TelemetryStreamStatus.Stopping)
			|| sequence <= HighestAcceptedSequence)
		{
			throw new DomainRuleViolationException("Stream does not accept this sequence.");
		}

		if (sequence != HighestAcceptedSequence + 1)
		{
			IsIncomplete = true;
		}

		HighestAcceptedSequence = sequence;
	}

	/// <summary>
	/// Фіксує прийнятий знімок структури сторінки.
	/// </summary>
	public void AcceptDomSnapshot(long sequence)
	{
		if (ProducerType != ProducerType.Browser
			|| Status is not (TelemetryStreamStatus.Active or TelemetryStreamStatus.Stopping)
			|| sequence <= HighestAcceptedDomSnapshotSequence)
		{
			throw new DomainRuleViolationException("Stream does not accept this DOM snapshot sequence.");
		}

		if (sequence != HighestAcceptedDomSnapshotSequence + 1)
		{
			DomSnapshotsIncomplete = true;
		}

		HighestAcceptedDomSnapshotSequence = sequence;
	}

	/// <summary>
	/// Закриває потік і фіксує повноту отриманих даних.
	/// </summary>
	public void Seal(long finalSequence, bool incomplete, DateTimeOffset now, long? finalDomSnapshotSequence = null,
		bool domSnapshotsIncomplete = false)
	{
		if (Status == TelemetryStreamStatus.Sealed && finalSequence == FinalSequenceNumber
			&& finalDomSnapshotSequence == FinalDomSnapshotSequenceNumber)
		{
			return;
		}

		if (Status != TelemetryStreamStatus.Stopping || finalSequence != HighestAcceptedSequence)
		{
			throw new DomainRuleViolationException("Stop and flush all batches before sealing.");
		}

		if (ProducerType == ProducerType.Browser && (finalDomSnapshotSequence is null
			|| finalDomSnapshotSequence != HighestAcceptedDomSnapshotSequence))
		{
			throw new DomainRuleViolationException("Stop and flush all DOM feature snapshots before sealing.");
		}

		if (ProducerType != ProducerType.Browser && finalDomSnapshotSequence is not null)
		{
			throw new DomainRuleViolationException("Only Browser streams have DOM feature snapshots.");
		}

		FinalSequenceNumber = finalSequence;
		FinalDomSnapshotSequenceNumber = finalDomSnapshotSequence;
		DomSnapshotsIncomplete |= domSnapshotsIncomplete;
		SealedAt = now;
		IsIncomplete |= incomplete || DomSnapshotsIncomplete;
		Status = TelemetryStreamStatus.Sealed;
	}

	/// <summary>
	/// Скасовує доступ за посиланням.
	/// </summary>
	public void Revoke(DateTimeOffset now)
	{
		if (Status == TelemetryStreamStatus.Sealed)
		{
			return;
		}

		Status = TelemetryStreamStatus.Revoked;
		SealedAt = now;
		IsIncomplete = true;
	}

	#endregion


	#region Приватні методи

	private TelemetryStream()
	{
	}

	#endregion
}

public class TelemetryClockEpoch
{
	public Guid Id { get; init; }
	public Guid TelemetryStreamId { get; init; }
	public string Kind { get; init; } = "";
	public DateTimeOffset ClientWallClockAt { get; init; }
	public long ClientMonotonicMicroseconds { get; init; }
	public double? TimeOriginUnixMs { get; init; }
	public DateTimeOffset ServerReceivedAt { get; init; }
}

public class ClockProbeObservation
{
	public Guid Id { get; init; }
	public Guid TelemetryStreamId { get; init; }
	public Guid ClockEpochId { get; init; }
	public DateTimeOffset ClientSentAt { get; init; }
	public long ClientSentMonotonicUs { get; init; }
	public DateTimeOffset ServerReceivedAt { get; init; }
	public DateTimeOffset ServerSentAt { get; init; }
	public DateTimeOffset? ClientReceivedAt { get; private set; }
	public long? ClientReceivedMonotonicUs { get; private set; }


	#region Публічні методи

	/// <summary>
	/// Підтверджує отримання даних.
	/// </summary>
	public void Acknowledge(DateTimeOffset received, long monotonicUs)
	{
		if (monotonicUs < ClientSentMonotonicUs)
		{
			throw new DomainRuleViolationException("Clock probe epoch mismatch.");
		}

		if (ClientReceivedAt.HasValue && (received != ClientReceivedAt || monotonicUs != ClientReceivedMonotonicUs))
		{
			throw new DomainRuleViolationException("Clock acknowledgement is immutable.");
		}

		ClientReceivedAt = received;
		ClientReceivedMonotonicUs = monotonicUs;
	}

	#endregion
}

public sealed class CalibrationRun
{
	public Guid Id { get; init; }
	public Guid SessionId { get; init; }
	public string ModelType { get; init; } = "";
	public string GazeModelId { get; init; } = "";
	public string GazeModelSha256 { get; init; } = "";
	public string ArtifactJson { get; init; } = "{}";
	public string ContentHash { get; init; } = "";
	public DateTimeOffset ClientCreatedAt { get; init; }
	public DateTimeOffset ServerReceivedAt { get; init; }
}

public sealed class BrowserTelemetryEvent
{
	public Guid Id { get; init; }
	public Guid TelemetryStreamId { get; init; }
	public Guid? SessionTaskExecutionId { get; init; }
	public ProducerType ProducerType { get; init; } = ProducerType.Browser;
	public long SequenceNumber { get; init; }
	public Guid ClockEpochId { get; init; }
	public Guid DocumentInstanceId { get; init; }
	public DateTimeOffset ClientWallClockAt { get; init; }
	public long ClientMonotonicMicroseconds { get; init; }
	public DateTimeOffset ServerReceivedAt { get; init; }
	public string EventType { get; init; } = "";
	public int SchemaVersion { get; init; }
	public string Payload { get; init; } = "{}";
	public string ContentHash { get; init; } = "";
}

public class DomFeatureSnapshot
{
	public Guid Id { get; init; }
	public Guid TelemetryStreamId { get; init; }
	public ProducerType ProducerType { get; init; } = ProducerType.Browser;
	public long SequenceNumber { get; init; }
	public Guid ClockEpochId { get; init; }
	public Guid DocumentInstanceId { get; init; }
	public DateTimeOffset ClientWallClockAt { get; init; }
	public long ClientMonotonicMicroseconds { get; init; }
	public DateTimeOffset ServerReceivedAt { get; init; }
	public string Origin { get; init; } = "";
	public string PageKey { get; init; } = "";
	public string Trigger { get; init; } = "";
	public int SchemaVersion { get; init; }
	public string ExtractorVersion { get; init; } = "";
	public string Fingerprint { get; init; } = "";
	public double DevicePixelRatio { get; init; }
	public double ExtractionDurationMs { get; init; }
	public string Coverage { get; init; } = "{}";
	public string Features { get; init; } = "{}";
	public string ContentHash { get; init; } = "";
}

public sealed class GazeSample
{
	public Guid Id { get; init; }
	public Guid TelemetryStreamId { get; init; }
	public Guid SessionId { get; init; }
	public Guid? SessionTaskExecutionId { get; init; }
	public ProducerType ProducerType { get; init; } = ProducerType.EyeTracking;
	public long SequenceNumber { get; init; }
	public Guid ClockEpochId { get; init; }
	public DateTimeOffset ClientWallClockAt { get; init; }
	public long ClientMonotonicMicroseconds { get; init; }
	public DateTimeOffset ServerReceivedAt { get; init; }
	public long FrameSequenceNumber { get; init; }
	public double? GazeYawRadians { get; init; }
	public double? GazePitchRadians { get; init; }
	public double? FaceConfidence { get; init; }
	public bool RawIsValid { get; init; }
	public string? InvalidReason { get; init; }
	public double InferenceLatencyMs { get; init; }
	public Guid? CalibrationRunId { get; init; }
	public double? ScreenXNormalized { get; init; }
	public double? ScreenYNormalized { get; init; }
	public bool? CalibratedIsValid { get; init; }
	public string? Zone2x2 { get; init; }
	public string? Zone3x3 { get; init; }
	public double? MeasuredXNormalized { get; init; }
	public double? MeasuredYNormalized { get; init; }
	public bool? IsInsideMeasuredArea { get; init; }
	public int? ViewportWidth { get; init; }
	public int? ViewportHeight { get; init; }
	public double? ScrollX { get; init; }
	public double? ScrollY { get; init; }
	public string ContentHash { get; init; } = "";
}
