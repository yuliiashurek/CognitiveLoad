import type { BrowserCalibration } from "./gaze-adapter";
import { canMapCalibrationToViewport, captureGazeViewportGeometry, type GazeViewportGeometry } from "./gaze-geometry";

const STORAGE_KEY = "cognitive-load.session-calibration.v2";

interface StoredSessionCalibration
{
	sessionId: string;
	calibration: BrowserCalibration;
}

export interface CalibrationViewport
{
	width: number;
	height: number;
	devicePixelRatio: number;
	geometry?: GazeViewportGeometry | null;
}

export function canReuseCalibration(stored: StoredSessionCalibration | null, sessionId: string,
	viewport: CalibrationViewport): stored is StoredSessionCalibration
{
	if (!stored || stored.sessionId !== sessionId)
	{
		return false;
	}
	const calibration = stored.calibration;
	return !!calibration && typeof calibration.id === "string"
		&& typeof calibration.clientCreatedAt === "string"
		&& calibration.devicePixelRatio === viewport.devicePixelRatio
		&& (calibration.quality?.schemaVersion === 2 || calibration.quality?.schemaVersion === 3)
		&& canMapCalibrationToViewport(calibration, viewport.width, viewport.height,
			viewport.geometry === undefined ? captureGazeViewportGeometry() : viewport.geometry)
		&& Array.isArray(calibration.model?.xCoefficients)
		&& Array.isArray(calibration.model?.yCoefficients);
}

export function loadSessionCalibration(sessionId: string, storage?: Storage): BrowserCalibration | null
{
	try
	{
		const raw = (storage ?? sessionStorage).getItem(STORAGE_KEY);
		const stored = raw ? JSON.parse(raw) as StoredSessionCalibration : null;
		const viewport = {
			width: innerWidth,
			height: innerHeight,
			devicePixelRatio: globalThis.devicePixelRatio ?? 1
		};
		return canReuseCalibration(stored, sessionId, viewport) ? stored.calibration : null;
	}
	catch
	{
		return null;
	}
}

export function saveSessionCalibration(sessionId: string, calibration: BrowserCalibration,
	storage?: Storage): void
{
	try
	{
		(storage ?? sessionStorage).setItem(STORAGE_KEY, JSON.stringify({
			sessionId,
			calibration
		} satisfies StoredSessionCalibration));
	}
	catch
	{
		// A blocked cache must not invalidate a successful calibration.
	}
}
