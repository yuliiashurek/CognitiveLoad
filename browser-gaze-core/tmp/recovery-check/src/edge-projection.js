"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.EDGE_PROJECTION_MARGIN = void 0;
exports.projectToScreen = projectToScreen;
// Measurement policy, not calibration preserve the original prediction separately.
exports.EDGE_PROJECTION_MARGIN = .15;
function projectToScreen(point) {
    if (!point || !Number.isFinite(point.x) || !Number.isFinite(point.y)) {
        return null;
    }
    const x = Math.max(0, Math.min(1, point.x)), y = Math.max(0, Math.min(1, point.y));
    // Euclidean distance to the rectangle prevents accepting a far diagonal corner.
    if (Math.hypot(point.x - x, point.y - y) > exports.EDGE_PROJECTION_MARGIN + 1e-12) {
        return null;
    }
    return {
        x,
        y,
        clamped: x !== point.x || y !== point.y
    };
}
