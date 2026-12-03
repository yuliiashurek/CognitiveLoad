"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
const frame_engine_1 = require("./frame-engine");
const frame_pump_1 = require("./frame-pump");
const observation_1 = require("./observation");
let active = false, generation = 0;
const worker = globalThis;
worker.onmessage = event => {
    const data = event.data;
    if (data.type === "start" || data.type === "pause") {
        generation = data.generation;
        active = data.type === "start";
        return;
    }
    if (data.type !== "initialize") {
        return;
    }
    void run(data.options, data.frames).catch(error => worker.postMessage({
        type: "fatal",
        message: String(error)
    }));
};
async function run(options, frames) {
    const engine = new frame_engine_1.FrameGazeEngine(options);
    await engine.initialize();
    worker.postMessage({ type: "ready" });
    await (0, frame_pump_1.pumpFrames)(frames.getReader(), () => active, 1000 / Math.max(1, Math.min(15, options.samplesPerSecond ?? 8)), async (frame) => {
        const token = generation;
        const observation = await (0, observation_1.captureObservation)(() => engine.infer(frame, frame.displayWidth, frame.displayHeight));
        if (active && token === generation) {
            worker.postMessage({
                type: "observation",
                generation: token,
                observation
            });
        }
    });
    worker.postMessage({
        type: "fatal",
        message: "camera-stream-ended"
    });
}
