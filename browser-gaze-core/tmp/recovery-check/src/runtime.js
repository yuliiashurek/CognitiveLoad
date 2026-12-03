"use strict";
var __createBinding = (this && this.__createBinding) || (Object.create ? (function(o, m, k, k2) {
    if (k2 === undefined) k2 = k;
    var desc = Object.getOwnPropertyDescriptor(m, k);
    if (!desc || ("get" in desc ? !m.__esModule : desc.writable || desc.configurable)) {
      desc = { enumerable: true, get: function() { return m[k]; } };
    }
    Object.defineProperty(o, k2, desc);
}) : (function(o, m, k, k2) {
    if (k2 === undefined) k2 = k;
    o[k2] = m[k];
}));
var __setModuleDefault = (this && this.__setModuleDefault) || (Object.create ? (function(o, v) {
    Object.defineProperty(o, "default", { enumerable: true, value: v });
}) : function(o, v) {
    o["default"] = v;
});
var __importStar = (this && this.__importStar) || (function () {
    var ownKeys = function(o) {
        ownKeys = Object.getOwnPropertyNames || function (o) {
            var ar = [];
            for (var k in o) if (Object.prototype.hasOwnProperty.call(o, k)) ar[ar.length] = k;
            return ar;
        };
        return ownKeys(o);
    };
    return function (mod) {
        if (mod && mod.__esModule) return mod;
        var result = {};
        if (mod != null) for (var k = ownKeys(mod), i = 0; i < k.length; i++) if (k[i] !== "default") __createBinding(result, mod, k[i]);
        __setModuleDefault(result, mod);
        return result;
    };
})();
Object.defineProperty(exports, "__esModule", { value: true });
exports.BrowserGazeRuntime = void 0;
exports.gazeSamplingDelay = gazeSamplingDelay;
const ort = __importStar(require("onnxruntime-web"));
const model_1 = require("./model");
const preprocessing_1 = require("./preprocessing");
const observation_1 = require("./observation");
class BrowserGazeRuntime {
    video;
    options;
    frameCanvas = document.createElement("canvas");
    modelCanvas = document.createElement("canvas");
    frameContext = requiredContext(this.frameCanvas);
    modelContext = requiredContext(this.modelCanvas);
    faceSession;
    gazeSession;
    timer;
    running = false;
    inferenceRunning = false;
    generation = 0;
    stream;
    statsValue = {
        attempts: 0,
        valid: 0,
        skipped: 0,
        startedAt: 0
    };
    constructor(video, options) {
        this.video = video;
        this.options = options;
    }
    get stats() {
        return this.statsValue;
    }
    get cameraActive() {
        return !!this.stream?.active && this.stream.getVideoTracks().some(track => track.readyState === "live");
    }
    async initialize() {
        if (!navigator.mediaDevices?.getUserMedia) {
            throw new Error("camera-unavailable");
        }
        this.stream = await navigator.mediaDevices.getUserMedia({
            video: {
                facingMode: "user",
                width: { ideal: 640 },
                height: { ideal: 480 }
            },
            audio: false
        });
        this.video.srcObject = this.stream;
        this.video.muted = true;
        this.video.playsInline = true;
        await this.video.play();
        if (this.options.wasmPaths) {
            ort.env.wasm.wasmPaths = this.options.wasmPaths;
        }
        ort.env.wasm.numThreads = 1;
        [this.faceSession, this.gazeSession] = await Promise.all([
            ort.InferenceSession.create(this.options.faceModelUrl, { executionProviders: ["wasm"] }),
            ort.InferenceSession.create(this.options.gazeModelUrl, { executionProviders: ["wasm"] })
        ]);
    }
    start(onObservation, mode = "calibration") {
        if (!this.faceSession || !this.gazeSession) {
            throw new Error("gaze-runtime-not-initialized");
        }
        if (this.running) {
            return;
        }
        this.running = true;
        const generation = ++this.generation;
        this.statsValue = {
            attempts: 0,
            valid: 0,
            skipped: 0,
            startedAt: performance.now()
        };
        const interval = 1000 / Math.max(1, Math.min(15, this.options.samplesPerSecond ?? 8));
        const tick = async () => {
            if (!this.running || generation !== this.generation) {
                return;
            }
            const startedAt = performance.now();
            if (this.inferenceRunning) {
                this.statsValue.skipped++;
            }
            else {
                this.inferenceRunning = true;
                try {
                    const value = await (0, observation_1.captureObservation)(() => this.infer());
                    if (!this.running || generation !== this.generation) {
                        return;
                    }
                    this.statsValue.attempts++;
                    if (value.valid) {
                        this.statsValue.valid++;
                    }
                    // Delivery failures must not disable later camera measurements.
                    await Promise.resolve().then(() => onObservation(value)).catch(() => undefined);
                }
                finally {
                    this.inferenceRunning = false;
                }
            }
            if (this.running && generation === this.generation) {
                this.timer = globalThis.setTimeout(tick, gazeSamplingDelay(interval, performance.now() - startedAt, mode));
            }
        };
        void tick();
    }
    async sampleOnce() {
        if (!this.faceSession || !this.gazeSession) {
            throw new Error("gaze-runtime-not-initialized");
        }
        return (0, observation_1.captureObservation)(() => this.infer());
    }
    pause() {
        this.running = false;
        this.generation++;
        if (this.timer !== undefined) {
            globalThis.clearTimeout(this.timer);
        }
        this.timer = undefined;
    }
    stop() {
        this.pause();
        for (const track of this.stream?.getTracks() ?? [])
            track.stop();
        this.video.srcObject = null;
        this.stream = undefined;
    }
    async infer() {
        const started = performance.now();
        if (!this.cameraActive) {
            return invalid(started, "camera-unavailable");
        }
        const width = this.video.videoWidth, height = this.video.videoHeight;
        if (!width || !height) {
            return invalid(started, "video-not-ready");
        }
        this.frameCanvas.width = width;
        this.frameCanvas.height = height;
        this.frameContext.save();
        this.frameContext.translate(width, 0);
        this.frameContext.scale(-1, 1);
        this.frameContext.drawImage(this.video, 0, 0, width, height);
        this.frameContext.restore();
        const faceStarted = performance.now();
        const face = await this.detectFace(width, height);
        const faceLatency = performance.now() - faceStarted;
        if (!face) {
            return invalid(started, "face-not-detected", faceLatency);
        }
        const crop = (0, preprocessing_1.expandedSquare)(face, width, height);
        if (!crop.width || !crop.height) {
            return invalid(started, "empty-face-crop", faceLatency, face.confidence);
        }
        const size = model_1.GAZE_MODEL.inputSize;
        this.modelCanvas.width = size;
        this.modelCanvas.height = size;
        this.modelContext.drawImage(this.frameCanvas, crop.x, crop.y, crop.width, crop.height, 0, 0, size, size);
        const rgba = this.modelContext.getImageData(0, 0, size, size).data;
        const tensor = new ort.Tensor("float32", (0, preprocessing_1.rgbaToImageNetNchw)(rgba, size, size), [1, 3, size, size]);
        const gazeStarted = performance.now();
        const outputs = await this.gazeSession.run({ [this.gazeSession.inputNames[0]]: tensor });
        const yawName = this.gazeSession.outputNames.find(name => name.toLowerCase().includes("yaw")) ?? this.gazeSession.outputNames[0];
        const pitchName = this.gazeSession.outputNames.find(name => name.toLowerCase().includes("pitch")) ?? this.gazeSession.outputNames[1];
        const yaw = (0, preprocessing_1.decodeAngle)(Array.from(outputs[yawName].data));
        const pitch = (0, preprocessing_1.decodeAngle)(Array.from(outputs[pitchName].data));
        return {
            valid: Number.isFinite(yaw) && Number.isFinite(pitch),
            yawRadians: yaw,
            pitchRadians: pitch,
            faceConfidence: face.confidence,
            faceDetectionLatencyMs: faceLatency,
            inferenceLatencyMs: performance.now() - gazeStarted
        };
    }
    async detectFace(width, height) {
        const size = model_1.FACE_MODEL.inputSize;
        this.modelCanvas.width = size;
        this.modelCanvas.height = size;
        this.modelContext.drawImage(this.frameCanvas, 0, 0, width, height, 0, 0, size, size);
        const rgba = this.modelContext.getImageData(0, 0, size, size).data;
        const chw = new Float32Array(size * size * 3), plane = size * size;
        for (let i = 0; i < plane; i++) {
            const p = i * 4;
            chw[i] = rgba[p + 2];
            chw[plane + i] = rgba[p + 1];
            chw[plane * 2 + i] = rgba[p];
        }
        const output = await this.faceSession.run({ [this.faceSession.inputNames[0]]: new ort.Tensor("float32", chw, [1, 3, size, size]) });
        const candidates = [];
        for (const stride of [8, 16, 32]) {
            const cls = findOutput(output, `cls_${stride}`), obj = findOutput(output, `obj_${stride}`), bbox = findOutput(output, `bbox_${stride}`);
            if (!cls || !obj || !bbox) {
                continue;
            }
            const rows = size / stride, count = rows * rows;
            for (let i = 0; i < count; i++) {
                const score = Math.sqrt(Math.max(0, Number(cls.data[i])) * Math.max(0, Number(obj.data[i])));
                if (score < (this.options.minimumFaceConfidence ?? 0.6)) {
                    continue;
                }
                const col = i % rows, row = Math.floor(i / rows), b = i * 4;
                const w = Math.exp(Number(bbox.data[b + 2])) * stride, h = Math.exp(Number(bbox.data[b + 3])) * stride;
                const cx = (col + Number(bbox.data[b])) * stride, cy = (row + Number(bbox.data[b + 1])) * stride;
                candidates.push({
                    x: (cx - w / 2) * width / size,
                    y: (cy - h / 2) * height / size,
                    width: w * width / size,
                    height: h * height / size,
                    confidence: score
                });
            }
        }
        return nonMaximumSuppression(candidates, .3)[0] ?? null;
    }
}
exports.BrowserGazeRuntime = BrowserGazeRuntime;
function requiredContext(canvas) {
    const value = canvas.getContext("2d", { willReadFrequently: true });
    if (!value) {
        throw new Error("canvas-2d-unavailable");
    }
    return value;
}
function findOutput(values, suffix) {
    const key = Object.keys(values).find(name => name.toLowerCase().includes(suffix));
    return key ? values[key] : undefined;
}
function invalid(started, reason, faceDetectionLatencyMs = 0, faceConfidence = null) {
    return {
        valid: false,
        yawRadians: null,
        pitchRadians: null,
        faceConfidence,
        inferenceLatencyMs: Math.max(0, performance.now() - started - faceDetectionLatencyMs),
        faceDetectionLatencyMs,
        invalidReason: reason
    };
}
function nonMaximumSuppression(values, threshold) {
    const sorted = [...values].sort((a, b) => b.confidence - a.confidence), kept = [];
    for (const value of sorted)
        if (kept.every(other => iou(value, other) <= threshold)) {
            kept.push(value);
        }
    return kept;
}
function iou(a, b) {
    const left = Math.max(a.x, b.x), top = Math.max(a.y, b.y), right = Math.min(a.x + a.width, b.x + b.width), bottom = Math.min(a.y + a.height, b.y + b.height);
    const intersection = Math.max(0, right - left) * Math.max(0, bottom - top);
    return intersection / (a.width * a.height + b.width * b.height - intersection);
}
// Keep time for rendering/input on devices where one inference exceeds the frame interval.
function gazeSamplingDelay(intervalMs, workMs, mode) {
    return mode === "measurement" ? Math.max(40, intervalMs - workMs) : Math.max(0, intervalMs - workMs);
}
