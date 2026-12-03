"use strict";
var __importDefault = (this && this.__importDefault) || function (mod) {
    return (mod && mod.__esModule) ? mod : { "default": mod };
};
Object.defineProperty(exports, "__esModule", { value: true });
const strict_1 = __importDefault(require("node:assert/strict"));
const node_test_1 = __importDefault(require("node:test"));
const observation_1 = require("../src/observation");
const frame_pump_1 = require("../src/frame-pump");
const runtime_1 = require("../src/runtime");
const frame_runtime_1 = require("../src/frame-runtime");
const valid = {
    valid: true, yawRadians: .1, pitchRadians: .2, faceConfidence: .9,
    inferenceLatencyMs: 10, faceDetectionLatencyMs: 5
};
(0, node_test_1.default)("one failed inference records missing data and acquisition continues on later real frames", async () => {
    const frames = new ReadableStream({
        start(controller) {
            for (let i = 0; i < 3; i++)
                controller.enqueue({ timestamp: i * 200000, close() { closed++; } });
            controller.close();
        }
    });
    let closed = 0;
    const observations = [];
    await (0, frame_pump_1.pumpFrames)(frames.getReader(), () => true, 125, async (frame) => {
        observations.push(await (0, observation_1.captureObservation)(async () => {
            if (frame.timestamp === 200000)
                throw new Error("transient model failure");
            return valid;
        }));
    });
    strict_1.default.deepEqual(observations.map(x => x.valid), [true, false, true]);
    strict_1.default.equal(observations[1].yawRadians, null);
    strict_1.default.equal(observations[1].invalidReason, "inference-failed");
    strict_1.default.equal(closed, 3);
});
(0, node_test_1.default)("capture timestamps represent frame acquisition before inference completes", async () => {
    let release;
    const pending = new Promise(resolve => { release = resolve; });
    const latestCapture = performance.timeOrigin + performance.now();
    const observation = (0, observation_1.captureObservation)(async () => { await pending; return valid; });
    await new Promise(resolve => setImmediate(resolve));
    const inferenceFinished = performance.timeOrigin + performance.now();
    strict_1.default.ok(inferenceFinished > latestCapture);
    release();
    const result = await observation;
    strict_1.default.ok(result.capturedAtEpochMs >= latestCapture);
    strict_1.default.ok(result.capturedAtEpochMs < inferenceFinished);
    strict_1.default.ok(Number.isFinite(result.capturedAtUnixMs));
});
function replaceGlobal(name, value) {
    const descriptor = Object.getOwnPropertyDescriptor(globalThis, name);
    Object.defineProperty(globalThis, name, { configurable: true, writable: true, value });
    return () => {
        if (descriptor)
            Object.defineProperty(globalThis, name, descriptor);
        else
            Reflect.deleteProperty(globalThis, name);
    };
}
(0, node_test_1.default)("fallback runtime continues after inference and delivery errors and suppresses a late paused frame", async () => {
    const restores = [];
    const scheduled = [];
    restores.push(replaceGlobal("document", { createElement: () => ({ getContext: () => ({}) }) }));
    restores.push(replaceGlobal("setTimeout", (callback) => { scheduled.push(callback); return 1; }));
    restores.push(replaceGlobal("clearTimeout", () => undefined));
    try {
        const runtime = new runtime_1.BrowserGazeRuntime({}, { faceModelUrl: "face", gazeModelUrl: "gaze" });
        const internal = runtime;
        internal.faceSession = {};
        internal.gazeSession = {};
        let inference = 0;
        internal.infer = async () => { if (++inference === 1)
            throw new Error("transient"); return valid; };
        const received = [];
        runtime.start(value => { received.push(value); if (received.length === 2)
            throw new Error("delivery"); });
        await new Promise(resolve => setImmediate(resolve));
        strict_1.default.equal(received[0].valid, false);
        await scheduled.shift()();
        strict_1.default.equal(received[1].valid, true);
        await scheduled.shift()();
        strict_1.default.equal(received[2].valid, true);
        let release;
        internal.infer = () => new Promise(resolve => { release = resolve; });
        const late = scheduled.shift()();
        runtime.pause();
        release(valid);
        await late;
        strict_1.default.equal(received.length, 3);
        strict_1.default.equal(scheduled.length, 0);
    }
    finally {
        restores.reverse().forEach(restore => restore());
    }
});
(0, node_test_1.default)("frame runtime can initialize again after worker failure and ignores callbacks after pause", async () => {
    const restores = [];
    const workers = [];
    class FakeWorker {
        onmessage;
        onerror;
        terminated = false;
        constructor() { workers.push(this); }
        postMessage(message) {
            if (message.type === "initialize")
                queueMicrotask(() => this.onmessage?.({ data: { type: "ready" } }));
        }
        terminate() { this.terminated = true; }
    }
    restores.push(replaceGlobal("Worker", FakeWorker));
    restores.push(replaceGlobal("OffscreenCanvas", class {
    }));
    restores.push(replaceGlobal("MediaStreamTrackProcessor", class {
        readable = new ReadableStream();
    }));
    restores.push(replaceGlobal("location", { href: "https://localhost/" }));
    restores.push(replaceGlobal("navigator", { mediaDevices: { getUserMedia: async () => {
                const track = { readyState: "live", stop() { this.readyState = "ended"; } };
                return { active: true, getVideoTracks: () => [track], getTracks: () => [track] };
            } } }));
    try {
        const video = { srcObject: null, play: async () => undefined };
        const runtime = new frame_runtime_1.FrameGazeRuntime(video, { faceModelUrl: "/face", gazeModelUrl: "/gaze" });
        await runtime.initialize();
        const received = [];
        runtime.start(value => { received.push(value); });
        workers[0].onmessage({ data: { type: "fatal", message: "camera-stream-ended" } });
        await new Promise(resolve => setImmediate(resolve));
        strict_1.default.equal(runtime.cameraActive, false);
        strict_1.default.equal(received[0].valid, false);
        await runtime.initialize();
        strict_1.default.equal(runtime.cameraActive, true);
        strict_1.default.equal(workers[0].terminated, true);
        runtime.start(value => { received.push(value); });
        const generation = runtime.generation;
        workers[1].onmessage({ data: { type: "observation", generation, observation: valid } });
        runtime.pause();
        await new Promise(resolve => setImmediate(resolve));
        strict_1.default.equal(received.length, 1);
        runtime.stop();
    }
    finally {
        restores.reverse().forEach(restore => restore());
    }
});
