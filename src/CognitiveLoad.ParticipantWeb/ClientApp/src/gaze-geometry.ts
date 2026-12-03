import { projectToScreen } from "@cognitive-load/browser-gaze-core";

// Calibration predicts positions in the CSS viewport that was shown during calibration.
// A resize changes the measured rectangle, not the physical position predicted by that model.
export interface GazeViewportGeometry
{
	width: number;
	height: number;
	devicePixelRatio: number;
	screenX: number;
	screenY: number;
	browserInsetWidth: number;
	browserInsetHeight: number;
	fullscreen: boolean;
}

interface CalibrationGeometry
{
	viewportWidth: number;
	viewportHeight: number;
	devicePixelRatio: number;
	quality: Record<string, unknown>;
}

export function captureGazeViewportGeometry(): GazeViewportGeometry | null
{
	if (typeof window === "undefined" || typeof document === "undefined")
	{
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

function isGeometry(value: unknown): value is GazeViewportGeometry
{
	if (!value || typeof value !== "object") return false;
	const geometry = value as GazeViewportGeometry;
	return [geometry.width, geometry.height, geometry.devicePixelRatio].every(x => Number.isFinite(x) && x > 0)
		&& [geometry.screenX, geometry.screenY, geometry.browserInsetWidth, geometry.browserInsetHeight].every(Number.isFinite)
		&& typeof geometry.fullscreen === "boolean";
}

export function canMapCalibrationToViewport(calibration: CalibrationGeometry, viewportWidth: number, viewportHeight: number,
	current = captureGazeViewportGeometry())
{
	if (![viewportWidth, viewportHeight, calibration.viewportWidth, calibration.viewportHeight,
		calibration.devicePixelRatio].every(x => Number.isFinite(x) && x > 0))
	{
		return false;
	}
	if (current && Math.abs(current.devicePixelRatio - calibration.devicePixelRatio) > 1e-6)
	{
		return false;
	}
	const saved = calibration.quality.viewportGeometry;
	if (isGeometry(saved) && current)
	{
		// Only reuse a calibration when viewport origin and CSS-pixel scale are known to be stable.
		// Unknown target-window geometry must not inherit provenance from the camera page.
		if (Math.abs(saved.width - calibration.viewportWidth) > 1 || Math.abs(saved.height - calibration.viewportHeight) > 1
			|| Math.abs(saved.devicePixelRatio - calibration.devicePixelRatio) > 1e-6
			|| Math.abs(current.width - viewportWidth) > 1 || Math.abs(current.height - viewportHeight) > 1
			|| Math.abs(current.screenX - saved.screenX) > 1 || Math.abs(current.screenY - saved.screenY) > 1
			|| Math.abs(current.browserInsetWidth - saved.browserInsetWidth) > 2
			|| Math.abs(current.browserInsetHeight - saved.browserInsetHeight) > 2
			|| current.fullscreen !== saved.fullscreen)
		{
			return false;
		}
	}
	else if (Math.abs(viewportWidth - calibration.viewportWidth) / calibration.viewportWidth > .02
		|| Math.abs(viewportHeight - calibration.viewportHeight) / calibration.viewportHeight > .02)
	{
		// Old artifacts did not preserve enough geometry to safely recover a larger resize.
		return false;
	}
	return true;
}

export function mapCalibratedGazeToViewport(point: { x: number; y: number } | null,
	calibration: CalibrationGeometry, viewportWidth: number, viewportHeight: number,
	current = captureGazeViewportGeometry())
{
	if (!point || !projectToScreen(point)
		|| !canMapCalibrationToViewport(calibration, viewportWidth, viewportHeight, current)) return null;
	return projectToScreen({
		x: point.x * calibration.viewportWidth / viewportWidth,
		y: point.y * calibration.viewportHeight / viewportHeight
	});
}
