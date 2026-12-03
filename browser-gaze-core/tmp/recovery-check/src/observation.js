"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.captureObservation = captureObservation;
// A failed frame remains a failed measurement. It must not stop acquisition of
// later frames or be replaced with the last known position.
async function captureObservation(infer) {
    const capturedAtUnixMs = Date.now();
    const capturedAtEpochMs = performance.timeOrigin + performance.now();
    const started = performance.now();
    try {
        return { ...await infer(), capturedAtUnixMs, capturedAtEpochMs };
    }
    catch {
        return {
            capturedAtUnixMs,
            capturedAtEpochMs,
            valid: false,
            yawRadians: null,
            pitchRadians: null,
            faceConfidence: null,
            inferenceLatencyMs: Math.max(0, performance.now() - started),
            faceDetectionLatencyMs: 0,
            invalidReason: "inference-failed"
        };
    }
}
