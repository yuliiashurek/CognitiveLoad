import type { RawGazeObservation } from "./model";
import type { BrowserGazeRuntimeOptions, RuntimeStats } from "./runtime";
import { captureObservation } from "./observation";

// Chromium's track processor exposes transferable frame streams. No muted video
// rendering, requestAnimationFrame, or hidden-window setTimeout drives sampling.
export class FrameGazeRuntime
{
	private stream?: MediaStream;
	private worker?: Worker;
	private callback?: (sample: RawGazeObservation) => void | Promise<void>;
	private generation = 0;
	private failed = false;
	private statsValue: RuntimeStats = {
		attempts: 0,
		valid: 0,
		skipped: 0,
		startedAt: 0
	};
	public constructor(private readonly video: HTMLVideoElement, private readonly options: BrowserGazeRuntimeOptions,
		private readonly workerUrl = "/js/gaze-frame-worker.js")
	{
	}
	public get stats(): Readonly<RuntimeStats>
	{
		return this.statsValue;
	}
	public get cameraActive(): boolean
	{
		return !this.failed && !!this.stream?.active && this.stream.getVideoTracks().some(x => x.readyState === "live");
	}
	public async initialize(): Promise<void>
	{
		this.stop();
		this.failed = false;
		const Processor = (globalThis as unknown as {
			MediaStreamTrackProcessor?: new (options: {
				track: MediaStreamTrack;
				maxBufferSize: number
			}) => {
				readable: ReadableStream<VideoFrame>
			}
		}).MediaStreamTrackProcessor;
		if (!Processor || !globalThis.Worker || !globalThis.OffscreenCanvas)
		{
			throw new Error("frame-worker-not-supported");
		}
		try
		{
			this.stream = await navigator.mediaDevices.getUserMedia({
				video: {
					facingMode: "user",
					width: { ideal: 640 },
					height: { ideal: 480 },
					frameRate: { ideal: 30 }
				},
				audio: false
			});
			this.video.srcObject = this.stream;
			this.video.muted = true;
			this.video.playsInline = true;
			await this.video.play();
			const frames = new Processor({
				track: this.stream.getVideoTracks()[0],
				maxBufferSize: 1
			}).readable;
			this.worker = new Worker(this.workerUrl);
			await new Promise<void>((resolve, reject) =>
			{
				const timeout = setTimeout(() => reject(new Error("frame-worker-initialization-timeout")), 60000);
				this.worker!.onerror = () =>
				{
					clearTimeout(timeout);
					this.failed = true;
					reject(new Error("frame-worker-error"));
					this.reportFailure();
				};
				this.worker!.onmessage = event =>
				{
					const data = event.data;
					if (data.type === "ready")
					{
						clearTimeout(timeout);
						resolve();
					}
					else if (data.type === "fatal")
					{
						clearTimeout(timeout);
						this.failed = true;
						reject(new Error(data.message));
						this.reportFailure();
					}
					else if (data.type === "observation" && data.generation === this.generation && this.callback)
					{
						this.statsValue.attempts++;
						if (data.observation.valid)
						{
							this.statsValue.valid++;
						}
						const callback = this.callback;
						void Promise.resolve().then(() =>
						{
							if (data.generation === this.generation && callback === this.callback)
							{
								return callback(data.observation);
							}
						}).catch(() => undefined);
					}
				};
				this.worker!.postMessage({
					type: "initialize",
					frames,
					options: {
						...this.options,
						faceModelUrl: new URL(this.options.faceModelUrl, location.href).href,
						gazeModelUrl: new URL(this.options.gazeModelUrl, location.href).href,
						wasmPaths: new URL(this.options.wasmPaths ?? "/js/ort/", location.href).href
					}
				}, [frames]);
			});
		}
		catch (error)
		{
			this.stop();
			throw error;
		}
	}
	public start(callback: (sample: RawGazeObservation) => void | Promise<void>, _mode?: "calibration" | "measurement"): void
	{
		if (!this.worker || !this.cameraActive)
		{
			throw new Error("frame-camera-not-ready");
		}
		this.callback = callback;
		this.statsValue = {
			attempts: 0,
			valid: 0,
			skipped: 0,
			startedAt: performance.now()
		};
		this.worker.postMessage({
			type: "start",
			generation: ++this.generation
		});
	}
	public pause(): void
	{
		this.callback = undefined;
		this.worker?.postMessage({
			type: "pause",
			generation: ++this.generation
		});
	}
	public stop(): void
	{
		this.pause();
		this.worker?.terminate();
		this.worker = undefined;
		for (const track of this.stream?.getTracks() ?? [])
			track.stop();
		this.stream = undefined;
		this.video.srcObject = null;
	}
	private reportFailure(): void
	{
		const callback = this.callback;
		if (!callback)
		{
			return;
		}
		void captureObservation(async () => ({
			valid: false,
			yawRadians: null,
			pitchRadians: null,
			faceConfidence: null,
			inferenceLatencyMs: 0,
			faceDetectionLatencyMs: 0,
			invalidReason: "camera-stream-ended"
		})).then(observation => callback(observation)).catch(() => undefined);
	}
}
