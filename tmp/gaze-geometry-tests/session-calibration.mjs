import { canMapCalibrationToViewport, captureGazeViewportGeometry } from "./gaze-geometry.mjs";
const STORAGE_KEY = "cognitive-load.session-calibration.v2";
export function canReuseCalibration(stored, sessionId, viewport) {
    if (!stored || stored.sessionId !== sessionId) {
        return false;
    }
    const calibration = stored.calibration;
    return !!calibration && typeof calibration.id === "string"
        && typeof calibration.clientCreatedAt === "string"
        && calibration.devicePixelRatio === viewport.devicePixelRatio
        && (calibration.quality?.schemaVersion === 2 || calibration.quality?.schemaVersion === 3)
        && canMapCalibrationToViewport(calibration, viewport.width, viewport.height, viewport.geometry === undefined ? captureGazeViewportGeometry() : viewport.geometry)
        && Array.isArray(calibration.model?.xCoefficients)
        && Array.isArray(calibration.model?.yCoefficients);
}
export function loadSessionCalibration(sessionId, storage = sessionStorage) {
    try {
        const raw = storage.getItem(STORAGE_KEY);
        const stored = raw ? JSON.parse(raw) : null;
        const viewport = {
            width: innerWidth,
            height: innerHeight,
            devicePixelRatio: globalThis.devicePixelRatio ?? 1
        };
        return canReuseCalibration(stored, sessionId, viewport) ? stored.calibration : null;
    }
    catch {
        return null;
    }
}
export function saveSessionCalibration(sessionId, calibration, storage = sessionStorage) {
    storage.setItem(STORAGE_KEY, JSON.stringify({
        sessionId,
        calibration
    }));
}
