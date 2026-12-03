"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.captureGazeViewportGeometry = captureGazeViewportGeometry;
exports.mapCalibratedGazeToViewport = mapCalibratedGazeToViewport;
const browser_gaze_core_1 = require("C:/Users/Yuliia/Documents/CognitiveLoad/browser-gaze-core/tmp/recovery-check/src/index.js");
function captureGazeViewportGeometry() {
    if (typeof window === "undefined" || typeof document === "undefined") {
        return null;
    }
    const geometry = {
        width: window.innerWidth,
        height: window.innerHeight,
        devicePixelRatio: window.devicePixelRatio,
        screenX: window.screenX,
        screenY: window.screenY,
        browserInsetWidth: window.outerWidth - window.innerWidth,
        browserInsetHeight: window.outerHeight - window.innerHeight,
        fullscreen: !!document.fullscreenElement
    };
    return isGeometry(geometry) ? geometry : null;
}
function isGeometry(value) {
    if (!value || typeof value !== "object")
        return false;
    const geometry = value;
    return [geometry.width, geometry.height, geometry.devicePixelRatio].every(x => Number.isFinite(x) && x > 0)
        && [geometry.screenX, geometry.screenY, geometry.browserInsetWidth, geometry.browserInsetHeight].every(Number.isFinite)
        && typeof geometry.fullscreen === "boolean";
}
function mapCalibratedGazeToViewport(point, calibration, viewportWidth, viewportHeight, current = captureGazeViewportGeometry()) {
    if (!point || !(0, browser_gaze_core_1.projectToScreen)(point) || ![viewportWidth, viewportHeight, calibration.viewportWidth, calibration.viewportHeight,
        calibration.devicePixelRatio].every(x => Number.isFinite(x) && x > 0)) {
        return null;
    }
    if (current && Math.abs(current.devicePixelRatio - calibration.devicePixelRatio) > 1e-6) {
        return null;
    }
    const saved = calibration.quality.viewportGeometry;
    if (isGeometry(saved) && current) {
        // Only reuse a calibration when viewport origin and CSS-pixel scale are known to be stable.
        // Unknown target-window geometry must not inherit provenance from the camera page.
        if (Math.abs(saved.width - calibration.viewportWidth) > 1 || Math.abs(saved.height - calibration.viewportHeight) > 1
            || Math.abs(saved.devicePixelRatio - calibration.devicePixelRatio) > 1e-6
            || Math.abs(current.width - viewportWidth) > 1 || Math.abs(current.height - viewportHeight) > 1
            || Math.abs(current.screenX - saved.screenX) > 1 || Math.abs(current.screenY - saved.screenY) > 1
            || Math.abs(current.browserInsetWidth - saved.browserInsetWidth) > 2
            || Math.abs(current.browserInsetHeight - saved.browserInsetHeight) > 2
            || current.fullscreen !== saved.fullscreen) {
            return null;
        }
    }
    else if (Math.abs(viewportWidth - calibration.viewportWidth) / calibration.viewportWidth > .02
        || Math.abs(viewportHeight - calibration.viewportHeight) / calibration.viewportHeight > .02) {
        // Old artifacts did not preserve enough geometry to safely recover a larger resize.
        return null;
    }
    return (0, browser_gaze_core_1.projectToScreen)({
        x: point.x * calibration.viewportWidth / viewportWidth,
        y: point.y * calibration.viewportHeight / viewportHeight
    });
}
