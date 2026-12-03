import { FrameGazeRuntime, projectToScreen } from "@cognitive-load/browser-gaze-core";
import { CalibrationController, calibrationFailureMessage } from "./gaze-calibration";
import { HostedGazeAdapter, type BrowserCalibration, type ExternalGazeMeasurement } from "./gaze-adapter";
import { FetchHostedTransport } from "./hosted-api";
import type { SessionCredential, SessionInterface } from "./hosted-model";
import { loadSessionCalibration, saveSessionCalibration } from "./session-calibration";

let runtime: FrameGazeRuntime | undefined;
let calibration: BrowserCalibration | undefined;
let adapter: HostedGazeAdapter | undefined;
let execution: SessionInterface | undefined;
let credential: SessionCredential;
let transport: FetchHostedTransport;
let scope = "", policy = "Disabled", skipped = false, busy = false;
let target: ExternalGazeMeasurement | null = null, targetAt = 0;
let calibratedWindowX = 0, calibratedWindowY = 0;
const element = <T extends HTMLElement>(id: string) => document.getElementById(id) as T;
const message = (value: string) =>
{
	element("external-camera-status").textContent = value;
};
function ready(): boolean
{
	return policy === "Disabled" || skipped || (!!calibration && !!runtime?.cameraActive);
}

async function connect(): Promise<void>
{
	if (busy)
	{
		return;
	}
	busy = true;
	element<HTMLButtonElement>("enable-external-gaze").disabled = true;
	try
	{
		runtime?.stop();
		calibration = undefined;
		message("Перевіряємо доступ до камери та завантажуємо моделі…");
		runtime = new FrameGazeRuntime(element<HTMLVideoElement>("external-camera-preview"), {
			faceModelUrl: "/browser-gaze-models/face_detection_yunet_2023mar.onnx",
			gazeModelUrl: "/browser-gaze-models/mobileone_s0_gaze.onnx",
			wasmPaths: "/js/ort/",
			samplesPerSecond: 8
		});
		await runtime.initialize();
		calibration = loadSessionCalibration(credential.sessionId) ?? undefined;
		if (calibration)
		{
			calibratedWindowX = window.screenX;
			calibratedWindowY = window.screenY;
			message("Використовується попереднє калібрування.");
			window.dispatchEvent(new Event("external-gaze-ready"));
		}
		else
		{
			message("Розташуйте обличчя в кадрі та почніть калібрування.");
		}
		element<HTMLButtonElement>("external-calibrate").disabled = false;
	}
	catch
	{
		runtime?.stop();
		runtime = undefined;
		message("Не вдалося підключити камеру. Дозвольте доступ у браузері та натисніть «Повторити підключення».");
	}
	finally
	{
		busy = false;
		element<HTMLButtonElement>("enable-external-gaze").disabled = false;
	}
}

async function calibrate(): Promise<void>
{
	if (busy || !runtime)
	{
		return;
	}
	busy = true;
	element<HTMLButtonElement>("external-calibrate").disabled = true;
	element<HTMLButtonElement>("enable-external-gaze").disabled = true;
	element<HTMLButtonElement>("external-skip-gaze").disabled = true;
	try
	{
		// Same browser viewport as the external tab; fullscreen would change its origin/size.
		calibration = await new CalibrationController(runtime, element("external-calibration-overlay"),
			element("external-calibration-dot"), element("external-calibration-prompt"), undefined, false, true).run();
		calibratedWindowX = window.screenX;
		calibratedWindowY = window.screenY;
		saveSessionCalibration(credential.sessionId, calibration);
		message("Калібрування успішно завершено.");
		window.dispatchEvent(new Event("external-gaze-ready"));
	}
	catch (error)
	{
		calibration = undefined;
		console.error("Browser gaze calibration failed.", error);
		message(calibrationFailureMessage(error));
	}
	finally
	{
		busy = false;
		element<HTMLButtonElement>("external-calibrate").disabled = false;
		element<HTMLButtonElement>("enable-external-gaze").disabled = false;
		element<HTMLButtonElement>("external-skip-gaze").disabled = false;
	}
}

const api = {
	configure(sessionCredential: SessionCredential, selected: SessionInterface, gazePolicy: string, apiBase: string): void
	{
		if (scope === selected.executionId)
		{
			if (execution)
			{
				execution.tasks = selected.tasks;
			}
			return;
		}
		scope = selected.executionId;
		credential = sessionCredential;
		execution = selected;
		policy = gazePolicy;
		skipped = false;
		calibration = undefined;
		adapter = undefined;
		transport = new FetchHostedTransport(apiBase);
		runtime?.stop();
		runtime = undefined;
		element("external-gaze-offer").hidden = gazePolicy === "Disabled";
		if (gazePolicy === "Disabled")
		{
			return;
		}
		element("external-skip-gaze").hidden = gazePolicy !== "Optional";
		element<HTMLButtonElement>("enable-external-gaze").onclick = () =>
		{
			void connect();
		};
		element<HTMLButtonElement>("external-calibrate").onclick = () =>
		{
			void calibrate();
		};
		element<HTMLButtonElement>("external-skip-gaze").onclick = () =>
		{
			if (policy !== "Optional" || busy)
			{
				return;
			}
			runtime?.stop();
			runtime = undefined;
			skipped = true;
			message("Ви продовжуєте без відстеження погляду.");
			window.dispatchEvent(new Event("external-gaze-ready"));
		};
		void connect();
	},
	ready,
	update(selected: SessionInterface): void
	{
		if (execution)
		{
			execution.tasks = selected.tasks;
		}
	},
	measurement(value: ExternalGazeMeasurement | null): void
	{
		target = value;
		targetAt = performance.now();
	},
	async prepare(): Promise<void>
	{
		if (!ready())
		{
			throw new Error("Камера ще не готова завершіть калібрування.");
		}
		if (adapter || policy === "Disabled" || skipped)
		{
			return;
		}
		if (!execution || !runtime || !calibration)
		{
			throw new Error("camera-not-ready");
		}
		adapter = new HostedGazeAdapter(credential, execution, transport, runtime, calibration, {
			onSample: (_sample, calibrated) =>
			{
				const point = projectToScreen(calibrated);
				window.dispatchEvent(new CustomEvent("external-gaze-point", {
					detail: {
						x: point?.x ?? 0,
						y: point?.y ?? 0,
						visible: !!point && !!target?.active
					}
				}));
			},
			onStatus: status =>
			{
				if (status === "error")
				{
					message("Передача даних затримується. Залиште сторінку відкритою для повторної спроби.");
				}
			}
		}, undefined, () => performance.now() - targetAt < 3000 && Math.abs(window.screenX - calibratedWindowX) < 20
			&& Math.abs(window.screenY - calibratedWindowY) < 20 ? target : null);
		try
		{
			await adapter.prepare();
		}
		catch (error)
		{
			adapter = undefined;
			throw error;
		}
	},
	start(): void
	{
		adapter?.start();
		for (const id of ["enable-external-gaze", "external-calibrate", "external-skip-gaze"])
			element<HTMLButtonElement>(id).disabled = true;
	},
	async stop(): Promise<void>
	{
		window.dispatchEvent(new CustomEvent("external-gaze-point", {
			detail: {
				x: 0,
				y: 0,
				visible: false
			}
		}));
		if (adapter)
		{
			await adapter.stopFlushSeal();
		}
		else
		{
			runtime?.stop();
		}
	}
};
Object.assign(window, { cognitiveLoadExternalGaze: api });
window.addEventListener("pagehide", () => runtime?.stop());
