import assert from "node:assert/strict";
import test from "node:test";
import { captureObservation } from "../src/observation";
import { pumpFrames } from "../src/frame-pump";
import { BrowserGazeRuntime } from "../src/runtime";
import { FrameGazeRuntime } from "../src/frame-runtime";
import type { RawGazeObservation } from "../src/model";

const valid: RawGazeObservation = {
	valid: true, yawRadians: .1, pitchRadians: .2, faceConfidence: .9,
	inferenceLatencyMs: 10, faceDetectionLatencyMs: 5
};

test("one failed inference records missing data and acquisition continues on later real frames", async () =>
{
	const frames = new ReadableStream<{ timestamp: number; close(): void }>({
		start(controller)
		{
			for (let i = 0; i < 3; i++)
				controller.enqueue({ timestamp: i * 200000, close() { closed++; } });
			controller.close();
		}
	});
	let closed = 0;
	const observations: RawGazeObservation[] = [];
	await pumpFrames(frames.getReader(), () => true, 125, async frame =>
	{
		observations.push(await captureObservation(async () =>
		{
			if (frame.timestamp === 200000)
				throw new Error("transient model failure");
			return valid;
		}));
	});
	assert.deepEqual(observations.map(x => x.valid), [true, false, true]);
	assert.equal(observations[1].yawRadians, null);
	assert.equal(observations[1].invalidReason, "inference-failed");
	assert.equal(closed, 3);
});

test("capture timestamps represent frame acquisition before inference completes", async () =>
{
	let release!: () => void;
	const pending = new Promise<void>(resolve => { release = resolve; });
	const latestCapture = performance.timeOrigin + performance.now();
	const observation = captureObservation(async () => { await pending; return valid; });
	await new Promise<void>(resolve => setImmediate(resolve));
	const inferenceFinished = performance.timeOrigin + performance.now();
	assert.ok(inferenceFinished > latestCapture);
	release();
	const result = await observation;
	assert.ok(result.capturedAtEpochMs! >= latestCapture);
	assert.ok(result.capturedAtEpochMs! < inferenceFinished);
	assert.ok(Number.isFinite(result.capturedAtUnixMs));
});

function replaceGlobal(name: string, value: unknown): () => void
{
	const descriptor = Object.getOwnPropertyDescriptor(globalThis, name);
	Object.defineProperty(globalThis, name, { configurable: true, writable: true, value });
	return () =>
	{
		if (descriptor) Object.defineProperty(globalThis, name, descriptor);
		else Reflect.deleteProperty(globalThis, name);
	};
}

test("fallback runtime continues after inference and delivery errors and suppresses a late paused frame", async () =>
{
	const restores: (() => void)[] = [];
	const scheduled: (() => Promise<void>)[] = [];
	restores.push(replaceGlobal("document", { createElement: () => ({ getContext: () => ({}) }) }));
	restores.push(replaceGlobal("setTimeout", (callback: () => Promise<void>) => { scheduled.push(callback); return 1; }));
	restores.push(replaceGlobal("clearTimeout", () => undefined));
	try
	{
		const runtime = new BrowserGazeRuntime({} as HTMLVideoElement, { faceModelUrl: "face", gazeModelUrl: "gaze" });
		const internal = runtime as unknown as { faceSession: object; gazeSession: object; infer(): Promise<RawGazeObservation> };
		internal.faceSession = {};
		internal.gazeSession = {};
		let inference = 0;
		internal.infer = async () => { if (++inference === 1) throw new Error("transient"); return valid; };
		const received: RawGazeObservation[] = [];
		runtime.start(value => { received.push(value); if (received.length === 2) throw new Error("delivery"); });
		await new Promise<void>(resolve => setImmediate(resolve));
		assert.equal(received[0].valid, false);
		await scheduled.shift()!();
		assert.equal(received[1].valid, true);
		await scheduled.shift()!();
		assert.equal(received[2].valid, true);
		let release!: (sample: RawGazeObservation) => void;
		internal.infer = () => new Promise(resolve => { release = resolve; });
		const late = scheduled.shift()!();
		runtime.pause();
		release(valid);
		await late;
		assert.equal(received.length, 3);
		assert.equal(scheduled.length, 0);
	}
	finally { restores.reverse().forEach(restore => restore()); }
});

test("frame runtime can initialize again after worker failure and ignores callbacks after pause", async () =>
{
	const restores: (() => void)[] = [];
	const workers: FakeWorker[] = [];
	class FakeWorker
	{
		onmessage?: (event: { data: any }) => void;
		onerror?: () => void;
		terminated = false;
		constructor() { workers.push(this); }
		postMessage(message: { type: string })
		{
			if (message.type === "initialize") queueMicrotask(() => this.onmessage?.({ data: { type: "ready" } }));
		}
		terminate() { this.terminated = true; }
	}
	restores.push(replaceGlobal("Worker", FakeWorker));
	restores.push(replaceGlobal("OffscreenCanvas", class {}));
	restores.push(replaceGlobal("MediaStreamTrackProcessor", class { readable = new ReadableStream(); }));
	restores.push(replaceGlobal("location", { href: "https://localhost/" }));
	restores.push(replaceGlobal("navigator", { mediaDevices: { getUserMedia: async () =>
	{
		const track = { readyState: "live", stop() { this.readyState = "ended"; } };
		return { active: true, getVideoTracks: () => [track], getTracks: () => [track] };
	} } }));
	try
	{
		const video = { srcObject: null, play: async () => undefined } as unknown as HTMLVideoElement;
		const runtime = new FrameGazeRuntime(video, { faceModelUrl: "/face", gazeModelUrl: "/gaze" });
		await runtime.initialize();
		const received: RawGazeObservation[] = [];
		runtime.start(value => { received.push(value); });
		workers[0].onmessage!({ data: { type: "fatal", message: "camera-stream-ended" } });
		await new Promise<void>(resolve => setImmediate(resolve));
		assert.equal(runtime.cameraActive, false);
		assert.equal(received[0].valid, false);
		await runtime.initialize();
		assert.equal(runtime.cameraActive, true);
		assert.equal(workers[0].terminated, true);
		runtime.start(value => { received.push(value); });
		const generation = (runtime as unknown as { generation: number }).generation;
		workers[1].onmessage!({ data: { type: "observation", generation, observation: valid } });
		runtime.pause();
		await new Promise<void>(resolve => setImmediate(resolve));
		assert.equal(received.length, 1);
		runtime.stop();
	}
	finally { restores.reverse().forEach(restore => restore()); }
});
