import type { BrowserCalibration } from "./gaze-adapter";

const STORAGE_KEY = "cognitive-load.session-calibration.v1";

interface StoredSessionCalibration {
    sessionId: string;
    calibration: BrowserCalibration;
}

export interface CalibrationViewport {
    width: number;
    height: number;
    devicePixelRatio: number;
}

export function canReuseCalibration(
    stored: StoredSessionCalibration | null,
    sessionId: string,
    viewport: CalibrationViewport): stored is StoredSessionCalibration {
    if (!stored || stored.sessionId !== sessionId) return false;
    const calibration = stored.calibration;
    const widthChange = Math.abs(calibration.viewportWidth - viewport.width) / Math.max(1, calibration.viewportWidth);
    const heightChange = Math.abs(calibration.viewportHeight - viewport.height) / Math.max(1, calibration.viewportHeight);
    return typeof calibration.id === "string"
        && typeof calibration.clientCreatedAt === "string"
        // Calibration is collected in fullscreen, while tasks run below browser chrome.
        // Reject a different display/orientation, but tolerate that expected viewport-height change.
        && widthChange <= .1
        && heightChange <= .3
        && calibration.devicePixelRatio === viewport.devicePixelRatio
        && Array.isArray(calibration.model?.xCoefficients)
        && Array.isArray(calibration.model?.yCoefficients);
}

export function loadSessionCalibration(sessionId: string, storage: Storage = sessionStorage): BrowserCalibration | null {
    try {
        const raw = storage.getItem(STORAGE_KEY);
        const stored = raw ? JSON.parse(raw) as StoredSessionCalibration : null;
        const viewport = { width: innerWidth, height: innerHeight, devicePixelRatio: globalThis.devicePixelRatio ?? 1 };
        return canReuseCalibration(stored, sessionId, viewport) ? stored.calibration : null;
    } catch {
        return null;
    }
}

export function saveSessionCalibration(sessionId: string, calibration: BrowserCalibration, storage: Storage = sessionStorage): void {
    storage.setItem(STORAGE_KEY, JSON.stringify({ sessionId, calibration } satisfies StoredSessionCalibration));
}
