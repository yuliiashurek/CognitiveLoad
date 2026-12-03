import { GAZE_MODEL, predict, type CalibratedPoint, type CalibrationModel, type RawGazeObservation } from "@cognitive-load/browser-gaze-core";
import type { BatchAcknowledgement, HostedTransport } from "./hosted-api";
import type { ProducerConnection, SessionCredential, SessionInterface } from "./hosted-model";
import { mapCalibratedGazeToViewport } from "./gaze-geometry";

interface GazeItem
{
	id: string;
	sequenceNumber: number;
	clockEpochId: string;
	clientWallClockAt: string;
	clientMonotonicMicroseconds: number;
	frameSequenceNumber: number;
	gazeYawRadians: number | null;
	gazePitchRadians: number | null;
	faceConfidence: number | null;
	rawIsValid: boolean;
	invalidReason: string | null;
	inferenceLatencyMs: number;
	calibrationRunId: string | null;
	screenXNormalized: number | null;
	screenYNormalized: number | null;
	calibratedIsValid: boolean | null;
	zone2x2: string | null;
	zone3x3: string | null;
	sessionTaskExecutionId?: string;
	measuredXNormalized: number | null;
	measuredYNormalized: number | null;
	isInsideMeasuredArea: boolean | null;
	viewportWidth: number;
	viewportHeight: number;
	scrollX: number;
	scrollY: number;
}

export interface BrowserCalibration
{
	id: string;
	clientCreatedAt: string;
	devicePixelRatio: number;
	model: CalibrationModel;
	quality: Record<string, unknown>;
	viewportWidth: number;
	viewportHeight: number;
	fullscreen: boolean;
}
export interface GazeRuntime
{
	start(callback: (sample: RawGazeObservation) => void | Promise<void>, mode?: "calibration" | "measurement"): void;
	stop(): void;
}
export interface GazeTransport
	extends Pick<HostedTransport, "listStreams" | "rotateStream" | "registerStream" | "registerEpoch" | "seal">
{
	registerCalibration(connection: ProducerConnection, artifact: unknown): Promise<void>;
	sendGazeBatch(connection: ProducerConnection, items: readonly unknown[]): Promise<BatchAcknowledgement>;
}
export interface GazeAdapterCallbacks
{
	onStatus?(state: "preparing" | "capturing" | "stopping" | "sealed" | "error", streamId?: string): void;
	onSample?(sample: RawGazeObservation, calibrated: CalibratedPoint | null, sequence: number): void;
	onBatch?(accepted: number, duplicates: number): void;
}
export interface ExternalGazeMeasurement
{
	active: boolean;
	width: number;
	height: number;
	scrollX: number;
	scrollY: number
}

export class HostedGazeAdapter
{
	private connection?: ProducerConnection;
	private readonly streamId = crypto.randomUUID();
	private readonly epochId = crypto.randomUUID();
	private sequence = 1;
	private frameSequence = 1;
	private queue: GazeItem[] = [];
	private pump?: Promise<void>;
	private stopPromise?: Promise<void>;
	private timer?: ReturnType<typeof globalThis.setInterval>;
	private sealed = false;
	private stopping = false;
	private capturing = false;

	public constructor(private readonly credential: SessionCredential, private readonly execution: SessionInterface,
		private readonly transport: GazeTransport, private readonly runtime: GazeRuntime,
		private readonly calibration: BrowserCalibration, private readonly callbacks: GazeAdapterCallbacks = {},
		private readonly measuredRoot?: Element,
		private readonly externalMeasurement?: () => ExternalGazeMeasurement | null)
	{
	}

	public async prepare(): Promise<void>
	{
		this.callbacks.onStatus?.("preparing");
		const streams = await this.transport.listStreams(this.credential);
		const open = streams.find(
			value => value.sessionInterfaceExecutionId === this.execution.executionId && value.producerType === "EyeTracking" && !['Sealed', 'Revoked'].includes(
				value.status));
		if (open)
		{
			this.sequence = open.highestAcceptedSequence + 1;
			this.frameSequence = this.sequence;
		}
		this.connection = open ? await this.transport.rotateStream(this.credential, open.producerStreamId) : await this.transport.registerStream(
			this.credential, this.execution.executionId, this.streamId, "EyeTracking",
			"participant-web-browser-gaze/0.3.0");
		const now = new Date();
		await this.transport.registerEpoch(this.connection, {
			id: this.epochId,
			kind: "agent-process",
			clientWallClockAt: now.toISOString(),
			clientMonotonicMicroseconds: Math.round(performance.now() * 1000),
			timeOriginUnixMs: performance.timeOrigin
		});
		await this.transport.registerCalibration(this.connection, {
			id: this.calibration.id,
			modelType: this.calibration.model.modelType,
			gazeModelId: GAZE_MODEL.id,
			gazeModelSha256: GAZE_MODEL.sha256,
			preprocessingVersion: GAZE_MODEL.preprocessingVersion,
			xCoefficients: this.calibration.model.xCoefficients,
			yCoefficients: this.calibration.model.yCoefficients,
			featureOrder: this.calibration.model.featureOrder,
			screenWidth: this.calibration.viewportWidth,
			screenHeight: this.calibration.viewportHeight,
			screenX: 0,
			screenY: 0,
			mirrored: true,
			clientCreatedAt: this.calibration.clientCreatedAt,
			qualityMetadata: {
				...this.calibration.quality,
				edgeProjectionPolicy: "nearest-edge-distance-0.15-v1",
				coordinateSpace: "css-viewport-normalized",
				devicePixelRatio: this.calibration.devicePixelRatio,
				fullscreen: this.calibration.fullscreen
			}
		});
		this.callbacks.onStatus?.("preparing", this.connection.producerStreamId);
	}

	public start(onSample?: (sample: RawGazeObservation) => void): void
	{
		if (this.capturing || this.stopping || this.sealed)
		{
			return;
		}
		this.capturing = true;
		this.runtime.start(async sample =>
		{
			if (this.sealed || this.stopping)
			{
				return;
			}
			const calibrated = sample.valid ? predict(this.calibration.model, sample.yawRadians!, sample.pitchRadians!) : null;
			const external = this.externalMeasurement?.();
			const viewportWidth = external?.width || globalThis.innerWidth, viewportHeight = external?.height || globalThis.innerHeight;
			const projected = mapCalibratedGazeToViewport(calibrated, this.calibration, viewportWidth, viewportHeight);
			const rect = this.measuredRoot?.getBoundingClientRect();
			const clientX = projected ? projected.x * viewportWidth : null, clientY = projected ? projected.y * viewportHeight : null;
			const inside = this.externalMeasurement ? !!(external?.active && projected)
				: !!(rect && clientX !== null && clientY !== null && rect.width > 0 && rect.height > 0 && clientX >= rect.left && clientX <= rect.right && clientY >= rect.top && clientY <= rect.bottom);
			const measuredX = inside ? (external ? projected!.x : (clientX! - rect!.left) / rect!.width) : null, measuredY = inside ? (external ? projected!.y : (clientY! - rect!.top) / rect!.height) : null;
			const quadrant = inside ? `${measuredX! >= .5 ? 1 : 0}:${measuredY! >= .5 ? 1 : 0}` : null;
			const sequence = this.sequence++;
			this.queue.push({
				id: crypto.randomUUID(),
				sequenceNumber: sequence,
				clockEpochId: this.epochId,
				clientWallClockAt: new Date(sample.capturedAtUnixMs ?? Date.now()).toISOString(),
				clientMonotonicMicroseconds: Math.round(
					((sample.capturedAtEpochMs ?? (performance.timeOrigin + performance.now())) - performance.timeOrigin) * 1000),
				frameSequenceNumber: this.frameSequence++,
				gazeYawRadians: sample.yawRadians,
				gazePitchRadians: sample.pitchRadians,
				faceConfidence: sample.faceConfidence,
				rawIsValid: sample.valid,
				invalidReason: sample.invalidReason ?? null,
				inferenceLatencyMs: sample.inferenceLatencyMs,
				calibrationRunId: sample.valid ? this.calibration.id : null,
				screenXNormalized: calibrated?.x ?? null,
				screenYNormalized: calibrated?.y ?? null,
				calibratedIsValid: sample.valid ? true : null,
				zone2x2: quadrant,
				zone3x3: null,
				sessionTaskExecutionId: this.execution.tasks.find(task => task.status === 2)?.executionId ?? this.execution.tasks[0]?.executionId,
				measuredXNormalized: measuredX,
				measuredYNormalized: measuredY,
				isInsideMeasuredArea: sample.valid ? inside : null,
				viewportWidth,
				viewportHeight,
				scrollX: external?.scrollX ?? globalThis.scrollX,
				scrollY: external?.scrollY ?? globalThis.scrollY
			});
			// Keep every unacknowledged observation, including during a temporary
			// network outage. Removing old rows here also corrupted in-flight batches.
			onSample?.(sample);
			this.callbacks.onSample?.(sample, calibrated, sequence);
			if (this.queue.length >= 25)
			{
				void this.flush().catch(() => undefined);
			}
		}, "measurement");
		this.callbacks.onStatus?.("capturing", this.connection?.producerStreamId);
		this.timer = globalThis.setInterval(() => void this.flush().catch(() => undefined), 1000);
	}

	public stopFlushSeal(): Promise<void>
	{
		if (this.stopPromise)
		{
			return this.stopPromise;
		}
		this.stopPromise = this.stopFlushSealCore().finally(() => this.stopPromise = undefined);
		return this.stopPromise;
	}

	private async stopFlushSealCore(): Promise<void>
	{
		if (this.sealed)
		{
			return;
		}
		this.stopping = true;
		this.callbacks.onStatus?.("stopping", this.connection?.producerStreamId);
		this.runtime.stop();
		if (this.timer !== undefined)
		{
			globalThis.clearInterval(this.timer);
		}
		this.timer = undefined;
		await this.flush();
		if (!this.connection)
		{
			throw new Error("Eye tracking stream is unavailable.");
		}
		await this.transport.seal(this.connection, this.sequence - 1, false, null, false);
		this.sealed = true;
		this.connection = undefined;
		this.callbacks.onStatus?.("sealed");
	}

	public flush(): Promise<void>
	{
		if (this.pump)
		{
			return this.pump;
		}
		this.pump = this.flushCore().finally(() => this.pump = undefined);
		return this.pump;
	}
	private async flushCore(): Promise<void>
	{
		if (!this.connection || !this.queue.length || this.sealed)
		{
			return;
		}
		while (this.queue.length)
		{
			const batch = this.queue.slice(0, 50);
			try
			{
				const ack = await this.transport.sendGazeBatch(this.connection, batch);
				if (ack.acceptedCount + ack.duplicateCount !== batch.length
					|| ack.highestAcceptedSequence < batch[batch.length - 1].sequenceNumber)
				{
					throw new Error("Eye tracking batch was not fully acknowledged.");
				}
				this.queue.splice(0, batch.length);
				this.callbacks.onBatch?.(ack.acceptedCount, ack.duplicateCount);
			}
			catch (error)
			{
				this.callbacks.onStatus?.("error", this.connection.producerStreamId);
				throw error;
			}
		}
	}
}
