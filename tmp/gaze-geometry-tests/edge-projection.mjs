// Measurement policy, not calibration preserve the original prediction separately.
export const EDGE_PROJECTION_MARGIN = .15;
export function projectToScreen(point) {
    if (!point || !Number.isFinite(point.x) || !Number.isFinite(point.y)) {
        return null;
    }
    const x = Math.max(0, Math.min(1, point.x)), y = Math.max(0, Math.min(1, point.y));
    // Euclidean distance to the rectangle prevents accepting a far diagonal corner.
    if (Math.hypot(point.x - x, point.y - y) > EDGE_PROJECTION_MARGIN + 1e-12) {
        return null;
    }
    return {
        x,
        y,
        clamped: x !== point.x || y !== point.y
    };
}
