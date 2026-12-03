import * as ort from "onnxruntime-web";
import { FACE_MODEL, GAZE_MODEL, type RawGazeObservation } from "./model";
import { decodeAngle, expandedSquare, rgbaToImageNetNchw, type Rectangle } from "./preprocessing";
import { captureObservation } from "./observation";

interface Face
	extends Rectangle
{
	confidence: number;
}
export interface BrowserGazeRuntimeOptions
{
	faceModelUrl: string;
	gazeModelUrl: string;
	wasmPaths?: string;
	samplesPerSecond?: number;
	minimumFaceConfidence?: number;
}
export interface RuntimeStats
{
	attempts: number;
	valid: number;
	skipped: number;
	startedAt: number;
}

export class BrowserGazeRuntime
{
	private readonly frameCanvas = document.createElement("canvas");
	private readonly modelCanvas = document.createElement("canvas");
	private readonly frameContext = requiredContext(this.frameCanvas);
	private readonly modelContext = requiredContext(this.modelCanvas);
	private faceSession?: ort.InferenceSession;
	private gazeSession?: ort.InferenceSession;
	private timer?: ReturnType<typeof globalThis.setTimeout>;
	private running = false;
	private inferenceRunning = false;
	private generation = 0;
	private stream?: MediaStream;
	private statsValue: RuntimeStats = {
		attempts: 0,
		valid: 0,
		skipped: 0,
		startedAt: 0
	};

	public constructor(private readonly video: HTMLVideoElement, private readonly options: BrowserGazeRuntimeOptions)
	{
	}
	public get stats(): Readonly<RuntimeStats>
	{
		return this.statsValue;
	}
	public get cameraActive(): boolean
	{
		return !!this.stream?.active && this.stream.getVideoTracks().some(track => track.readyState === "live");
	}

	public async initialize(): Promise<void>
	{
		if (!navigator.mediaDevices?.getUserMedia)
		{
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
		if (this.options.wasmPaths)
		{
			ort.env.wasm.wasmPaths = this.options.wasmPaths;
		}
		ort.env.wasm.numThreads = 1;
		[this.faceSession, this.gazeSession] = await Promise.all([
			ort.InferenceSession.create(this.options.faceModelUrl, { executionProviders: ["wasm"] }),
			ort.InferenceSession.create(this.options.gazeModelUrl, { executionProviders: ["wasm"] })
		]);
	}

	public start(onObservation: (value: RawGazeObservation) => void | Promise<void>,
		mode: "calibration" | "measurement" = "calibration"): void
	{
		if (!this.faceSession || !this.gazeSession)
		{
			throw new Error("gaze-runtime-not-initialized");
		}
		if (this.running)
		{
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
		const tick = async () =>
		{
			if (!this.running || generation !== this.generation)
			{
				return;
			}
			const startedAt = performance.now();
			if (this.inferenceRunning)
			{
				this.statsValue.skipped++;
			}
			else
			{
				this.inferenceRunning = true;
				try
				{
					const value = await captureObservation(() => this.infer());
					if (!this.running || generation !== this.generation)
					{
						return;
					}
					this.statsValue.attempts++;
					if (value.valid)
					{
						this.statsValue.valid++;
					}
					// Delivery failures must not disable later camera measurements.
					await Promise.resolve().then(() => onObservation(value)).catch(() => undefined);
				}
				finally
				{
					this.inferenceRunning = false;
				}
			}
			if (this.running && generation === this.generation)
			{
				this.timer = globalThis.setTimeout(tick, gazeSamplingDelay(interval, performance.now() - startedAt, mode));
			}
		};
		void tick();
	}

	public async sampleOnce(): Promise<RawGazeObservation>
	{
		if (!this.faceSession || !this.gazeSession)
		{
			throw new Error("gaze-runtime-not-initialized");
		}
		return captureObservation(() => this.infer());
	}

	public pause(): void
	{
		this.running = false;
		this.generation++;
		if (this.timer !== undefined)
		{
			globalThis.clearTimeout(this.timer);
		}
		this.timer = undefined;
	}

	public stop(): void
	{
		this.pause();
		for (const track of this.stream?.getTracks() ?? [])
			track.stop();
		this.video.srcObject = null;
		this.stream = undefined;
	}

	private async infer(): Promise<RawGazeObservation>
	{
		const started = performance.now();
		if (!this.cameraActive)
		{
			return invalid(started, "camera-unavailable");
		}
		const width = this.video.videoWidth, height = this.video.videoHeight;
		if (!width || !height)
		{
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
		if (!face)
		{
			return invalid(started, "face-not-detected", faceLatency);
		}
		const crop = expandedSquare(face, width, height);
		if (!crop.width || !crop.height)
		{
			return invalid(started, "empty-face-crop", faceLatency, face.confidence);
		}
		const size = GAZE_MODEL.inputSize;
		this.modelCanvas.width = size;
		this.modelCanvas.height = size;
		this.modelContext.drawImage(this.frameCanvas, crop.x, crop.y, crop.width, crop.height, 0, 0, size, size);
		const rgba = this.modelContext.getImageData(0, 0, size, size).data;
		const tensor = new ort.Tensor("float32", rgbaToImageNetNchw(rgba, size, size), [1, 3, size, size]);
		const gazeStarted = performance.now();
		const outputs = await this.gazeSession!.run({ [this.gazeSession!.inputNames[0]]: tensor });
		const yawName = this.gazeSession!.outputNames.find(name => name.toLowerCase().includes("yaw")) ?? this.gazeSession!.outputNames[0];
		const pitchName = this.gazeSession!.outputNames.find(name => name.toLowerCase().includes("pitch")) ?? this.gazeSession!.outputNames[1];
		const yaw = decodeAngle(Array.from(outputs[yawName].data as Float32Array));
		const pitch = decodeAngle(Array.from(outputs[pitchName].data as Float32Array));
		return {
			valid: Number.isFinite(yaw) && Number.isFinite(pitch),
			yawRadians: yaw,
			pitchRadians: pitch,
			faceConfidence: face.confidence,
			faceDetectionLatencyMs: faceLatency,
			inferenceLatencyMs: performance.now() - gazeStarted
		};
	}

	private async detectFace(width: number, height: number): Promise<Face | null>
	{
		const size = FACE_MODEL.inputSize;
		this.modelCanvas.width = size;
		this.modelCanvas.height = size;
		this.modelContext.drawImage(this.frameCanvas, 0, 0, width, height, 0, 0, size, size);
		const rgba = this.modelContext.getImageData(0, 0, size, size).data;
		const chw = new Float32Array(size * size * 3), plane = size * size;
		for (let i = 0; i < plane; i++)
		{
			const p = i * 4;
			chw[i] = rgba[p + 2];
			chw[plane + i] = rgba[p + 1];
			chw[plane * 2 + i] = rgba[p];
		}
		const output = await this.faceSession!.run({ [this.faceSession!.inputNames[0]]: new ort.Tensor("float32", chw, [1, 3, size, size]) });
		const candidates: Face[] = [];
		for (const stride of [8, 16, 32])
		{
			const cls = findOutput(output, `cls_${stride}`), obj = findOutput(output, `obj_${stride}`), bbox = findOutput(
				output, `bbox_${stride}`);
			if (!cls || !obj || !bbox)
			{
				continue;
			}
			const rows = size / stride, count = rows * rows;
			for (let i = 0; i < count; i++)
			{
				const score = Math.sqrt(Math.max(0, Number(cls.data[i])) * Math.max(0, Number(obj.data[i])));
				if (score < (this.options.minimumFaceConfidence ?? 0.6))
				{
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

function requiredContext(canvas: HTMLCanvasElement): CanvasRenderingContext2D
{
	const value = canvas.getContext("2d", { willReadFrequently: true });
	if (!value)
	{
		throw new Error("canvas-2d-unavailable");
	}
	return value;
}
function findOutput(values: ort.InferenceSession.OnnxValueMapType, suffix: string): ort.Tensor | undefined
{
	const key = Object.keys(values).find(name => name.toLowerCase().includes(suffix));
	return key ? values[key] : undefined;
}
function invalid(started: number, reason: string, faceDetectionLatencyMs = 0, faceConfidence: number | null = null): RawGazeObservation
{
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
function nonMaximumSuppression(values: Face[], threshold: number): Face[]
{
	const sorted = [...values].sort((a, b) => b.confidence - a.confidence), kept: Face[] = [];
	for (const value of sorted)
		if (kept.every(other => iou(value, other) <= threshold))
		{
			kept.push(value);
		}
	return kept;
}
function iou(a: Rectangle, b: Rectangle): number
{
	const left = Math.max(a.x, b.x), top = Math.max(a.y, b.y), right = Math.min(a.x + a.width, b.x + b.width), bottom = Math.min(
		a.y + a.height, b.y + b.height);
	const intersection = Math.max(0, right - left) * Math.max(0, bottom - top);
	return intersection / (a.width * a.height + b.width * b.height - intersection);
}

// Keep time for rendering/input on devices where one inference exceeds the frame interval.
export function gazeSamplingDelay(intervalMs: number, workMs: number, mode: "calibration" | "measurement"): number
{
	return mode === "measurement" ? Math.max(40, intervalMs - workMs) : Math.max(0, intervalMs - workMs);
}
