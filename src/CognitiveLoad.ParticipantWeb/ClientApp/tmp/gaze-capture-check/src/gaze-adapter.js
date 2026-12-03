"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.HostedGazeAdapter = void 0;
const browser_gaze_core_1 = require("C:/Users/Yuliia/Documents/CognitiveLoad/browser-gaze-core/tmp/recovery-check/src/index.js");
const gaze_geometry_1 = require("./gaze-geometry");
class HostedGazeAdapter {
    credential;
    execution;
    transport;
    runtime;
    calibration;
    callbacks;
    measuredRoot;
    externalMeasurement;
    connection;
    streamId = crypto.randomUUID();
    epochId = crypto.randomUUID();
    sequence = 1;
    frameSequence = 1;
    queue = [];
    pump;
    stopPromise;
    timer;
    sealed = false;
    stopping = false;
    capturing = false;
    constructor(credential, execution, transport, runtime, calibration, callbacks = {}, measuredRoot, externalMeasurement) {
        this.credential = credential;
        this.execution = execution;
        this.transport = transport;
        this.runtime = runtime;
        this.calibration = calibration;
        this.callbacks = callbacks;
        this.measuredRoot = measuredRoot;
        this.externalMeasurement = externalMeasurement;
    }
    async prepare() {
        this.callbacks.onStatus?.("preparing");
        const streams = await this.transport.listStreams(this.credential);
        const open = streams.find(value => value.sessionInterfaceExecutionId === this.execution.executionId && value.producerType === "EyeTracking" && !['Sealed', 'Revoked'].includes(value.status));
        if (open) {
            this.sequence = open.highestAcceptedSequence + 1;
            this.frameSequence = this.sequence;
        }
        this.connection = open ? await this.transport.rotateStream(this.credential, open.producerStreamId) : await this.transport.registerStream(this.credential, this.execution.executionId, this.streamId, "EyeTracking", "participant-web-browser-gaze/0.3.0");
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
            gazeModelId: browser_gaze_core_1.GAZE_MODEL.id,
            gazeModelSha256: browser_gaze_core_1.GAZE_MODEL.sha256,
            preprocessingVersion: browser_gaze_core_1.GAZE_MODEL.preprocessingVersion,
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
    start(onSample) {
        if (this.capturing || this.stopping || this.sealed) {
            return;
        }
        this.capturing = true;
        this.runtime.start(async (sample) => {
            if (this.sealed || this.stopping) {
                return;
            }
            const calibrated = sample.valid ? (0, browser_gaze_core_1.predict)(this.calibration.model, sample.yawRadians, sample.pitchRadians) : null;
            const external = this.externalMeasurement?.();
            const viewportWidth = external?.width || globalThis.innerWidth, viewportHeight = external?.height || globalThis.innerHeight;
            const projected = (0, gaze_geometry_1.mapCalibratedGazeToViewport)(calibrated, this.calibration, viewportWidth, viewportHeight);
            const rect = this.measuredRoot?.getBoundingClientRect();
            const clientX = projected ? projected.x * viewportWidth : null, clientY = projected ? projected.y * viewportHeight : null;
            const inside = this.externalMeasurement ? !!(external?.active && projected)
                : !!(rect && clientX !== null && clientY !== null && rect.width > 0 && rect.height > 0 && clientX >= rect.left && clientX <= rect.right && clientY >= rect.top && clientY <= rect.bottom);
            const measuredX = inside ? (external ? projected.x : (clientX - rect.left) / rect.width) : null, measuredY = inside ? (external ? projected.y : (clientY - rect.top) / rect.height) : null;
            const quadrant = inside ? `${measuredX >= .5 ? 1 : 0}:${measuredY >= .5 ? 1 : 0}` : null;
            const sequence = this.sequence++;
            this.queue.push({
                id: crypto.randomUUID(),
                sequenceNumber: sequence,
                clockEpochId: this.epochId,
                clientWallClockAt: new Date(sample.capturedAtUnixMs ?? Date.now()).toISOString(),
                clientMonotonicMicroseconds: Math.round(((sample.capturedAtEpochMs ?? (performance.timeOrigin + performance.now())) - performance.timeOrigin) * 1000),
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
            if (this.queue.length >= 25) {
                void this.flush().catch(() => undefined);
            }
        }, "measurement");
        this.callbacks.onStatus?.("capturing", this.connection?.producerStreamId);
        this.timer = globalThis.setInterval(() => void this.flush().catch(() => undefined), 1000);
    }
    stopFlushSeal() {
        if (this.stopPromise) {
            return this.stopPromise;
        }
        this.stopPromise = this.stopFlushSealCore().finally(() => this.stopPromise = undefined);
        return this.stopPromise;
    }
    async stopFlushSealCore() {
        if (this.sealed) {
            return;
        }
        this.stopping = true;
        this.callbacks.onStatus?.("stopping", this.connection?.producerStreamId);
        this.runtime.stop();
        if (this.timer !== undefined) {
            globalThis.clearInterval(this.timer);
        }
        this.timer = undefined;
        await this.flush();
        if (!this.connection) {
            throw new Error("Eye tracking stream is unavailable.");
        }
        await this.transport.seal(this.connection, this.sequence - 1, false, null, false);
        this.sealed = true;
        this.connection = undefined;
        this.callbacks.onStatus?.("sealed");
    }
    flush() {
        if (this.pump) {
            return this.pump;
        }
        this.pump = this.flushCore().finally(() => this.pump = undefined);
        return this.pump;
    }
    async flushCore() {
        if (!this.connection || !this.queue.length || this.sealed) {
            return;
        }
        while (this.queue.length) {
            const batch = this.queue.slice(0, 50);
            try {
                const ack = await this.transport.sendGazeBatch(this.connection, batch);
                if (ack.acceptedCount + ack.duplicateCount !== batch.length
                    || ack.highestAcceptedSequence < batch[batch.length - 1].sequenceNumber) {
                    throw new Error("Eye tracking batch was not fully acknowledged.");
                }
                this.queue.splice(0, batch.length);
                this.callbacks.onBatch?.(ack.acceptedCount, ack.duplicateCount);
            }
            catch (error) {
                this.callbacks.onStatus?.("error", this.connection.producerStreamId);
                throw error;
            }
        }
    }
}
exports.HostedGazeAdapter = HostedGazeAdapter;
