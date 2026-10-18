import { FrameGazeEngine } from "./frame-engine";
import { pumpFrames } from "./frame-pump";
import type { BrowserGazeRuntimeOptions } from "./runtime";

let active = false, generation = 0;
const worker = globalThis as unknown as {
    onmessage: (event: MessageEvent) => void; postMessage(value: unknown): void;
};
worker.onmessage = event => {
    const data = event.data;
    if (data.type === "start" || data.type === "pause") {
        generation = data.generation; active = data.type === "start"; return;
    }
    if (data.type !== "initialize") return;
    void run(data.options, data.frames).catch(error => worker.postMessage({ type: "fatal", message: String(error) }));
};
async function run(options: BrowserGazeRuntimeOptions, frames: ReadableStream<VideoFrame>): Promise<void> {
    const engine = new FrameGazeEngine(options);
    await engine.initialize();
    worker.postMessage({ type: "ready" });
    await pumpFrames(frames.getReader(), () => active, 1000 / Math.max(1, Math.min(15, options.samplesPerSecond ?? 8)), async frame => {
        const token = generation;
        const capturedAtUnixMs = Date.now();
        const capturedAtEpochMs = performance.timeOrigin + performance.now();
        const observation = await engine.infer(frame, frame.displayWidth, frame.displayHeight);
        if (active && token === generation) worker.postMessage({ type: "observation", generation: token,
            observation: { ...observation, capturedAtUnixMs, capturedAtEpochMs } });
    });
    worker.postMessage({ type: "fatal", message: "camera-stream-ended" });
}
