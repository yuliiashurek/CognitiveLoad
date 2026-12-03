"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
const node_test_1 = require("node:test");
const node_assert_1 = require("node:assert");
const frame_pump_1 = require("../src/frame-pump");
const capture_quality_1 = require("../src/capture-quality");
const edge_projection_1 = require("../src/edge-projection");
(0, node_test_1.test)("edge projection preserves interior, bounds modest overshoot and rejects far corners", () => {
    node_assert_1.strict.deepEqual((0, edge_projection_1.projectToScreen)({
        x: .4,
        y: .6
    }), {
        x: .4,
        y: .6,
        clamped: false
    });
    node_assert_1.strict.deepEqual((0, edge_projection_1.projectToScreen)({
        x: -.1,
        y: .6
    }), {
        x: 0,
        y: .6,
        clamped: true
    });
    node_assert_1.strict.deepEqual((0, edge_projection_1.projectToScreen)({
        x: 1.15,
        y: .6
    }), {
        x: 1,
        y: .6,
        clamped: true
    });
    node_assert_1.strict.equal((0, edge_projection_1.projectToScreen)({
        x: 1.151,
        y: .6
    }), null);
    node_assert_1.strict.equal((0, edge_projection_1.projectToScreen)({
        x: -.12,
        y: -.12
    }), null);
    node_assert_1.strict.equal((0, edge_projection_1.projectToScreen)({
        x: NaN,
        y: 0
    }), null);
});
(0, node_test_1.test)("preflight rejects 1Hz, missing frame times and tracking loss", () => {
    const samples = Array.from({ length: 40 }, (_, i) => ({
        valid: true,
        capturedAtEpochMs: i * 125,
        yawRadians: 0,
        pitchRadians: 0,
        faceConfidence: 1,
        inferenceLatencyMs: 0,
        faceDetectionLatencyMs: 0
    }));
    node_assert_1.strict.equal((0, capture_quality_1.captureQuality)(samples).accepted, true);
    node_assert_1.strict.equal((0, capture_quality_1.captureQuality)(samples.map((x, i) => ({
        ...x,
        capturedAtEpochMs: i * 1000
    }))).accepted, false);
    node_assert_1.strict.equal((0, capture_quality_1.captureQuality)(samples.map(x => ({
        ...x,
        capturedAtEpochMs: undefined
    }))).accepted, false);
    node_assert_1.strict.equal((0, capture_quality_1.captureQuality)(samples.map((x, i) => ({
        ...x,
        valid: i < 20
    }))).accepted, false);
});
(0, node_test_1.test)("frame clock caps capture at 8 Hz without timers and closes skipped frames", async () => {
    let closed = 0;
    const selected = [];
    const frames = new ReadableStream({
        start(c) {
            for (let i = 0; i < 31; i++)
                c.enqueue({
                    timestamp: i * 1000000 / 30,
                    close() {
                        closed++;
                    }
                });
            c.close();
        }
    });
    await (0, frame_pump_1.pumpFrames)(frames.getReader(), () => true, 125, async (frame) => {
        selected.push(frame.timestamp);
    });
    node_assert_1.strict.equal(closed, 31);
    node_assert_1.strict.equal(selected.length, 8);
    node_assert_1.strict.ok(selected.slice(1).every((t, i) => t - selected[i] >= 125000));
});
(0, node_test_1.test)("paused capture drains camera frames without inference", async () => {
    let closed = 0, called = 0;
    const frames = new ReadableStream({
        start(c) {
            c.enqueue({
                timestamp: 0,
                close() {
                    closed++;
                }
            });
            c.close();
        }
    });
    await (0, frame_pump_1.pumpFrames)(frames.getReader(), () => false, 125, async () => {
        called++;
    });
    node_assert_1.strict.equal(closed, 1);
    node_assert_1.strict.equal(called, 0);
});
(0, node_test_1.test)("inference failure still closes current frame and releases reader", async () => {
    let closed = 0;
    const frames = new ReadableStream({
        start(c) {
            c.enqueue({
                timestamp: 0,
                close() {
                    closed++;
                }
            });
            c.close();
        }
    });
    await node_assert_1.strict.rejects((0, frame_pump_1.pumpFrames)(frames.getReader(), () => true, 125, async () => {
        throw new Error("model failed");
    }));
    node_assert_1.strict.equal(closed, 1);
    node_assert_1.strict.equal(frames.locked, false);
});
