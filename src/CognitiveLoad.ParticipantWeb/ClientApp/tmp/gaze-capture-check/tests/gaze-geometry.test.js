"use strict";
var __importDefault = (this && this.__importDefault) || function (mod) {
    return (mod && mod.__esModule) ? mod : { "default": mod };
};
Object.defineProperty(exports, "__esModule", { value: true });
const strict_1 = __importDefault(require("node:assert/strict"));
const node_test_1 = __importDefault(require("node:test"));
const gaze_geometry_1 = require("../src/gaze-geometry");
const geometry = {
    width: 1000, height: 800, devicePixelRatio: 1,
    screenX: 20, screenY: 30, browserInsetWidth: 16, browserInsetHeight: 88, fullscreen: false
};
const calibration = {
    viewportWidth: 1000, viewportHeight: 800, devicePixelRatio: 1,
    quality: { viewportGeometry: geometry }
};
(0, node_test_1.default)("stable-origin resize retains calibrated pixel position rather than stretching gaze", () => {
    const point = (0, gaze_geometry_1.mapCalibratedGazeToViewport)({ x: .6, y: .75 }, calibration, 1200, 1000, { ...geometry, width: 1200, height: 1000 });
    strict_1.default.equal(point?.x, .5);
    strict_1.default.equal(point?.y, .6);
    strict_1.default.equal(point?.clamped, false);
});
(0, node_test_1.default)("shrinking viewport maps only bounded near-edge errors and preserves out-of-area data", () => {
    const current = { ...geometry, width: 800 };
    const near = (0, gaze_geometry_1.mapCalibratedGazeToViewport)({ x: .85, y: .5 }, calibration, 800, 800, current);
    strict_1.default.equal(near?.x, 1);
    strict_1.default.equal(near?.clamped, true);
    strict_1.default.equal((0, gaze_geometry_1.mapCalibratedGazeToViewport)({ x: 1, y: .5 }, calibration, 800, 800, current), null);
});
(0, node_test_1.default)("moved windows, scale, chrome, fullscreen, and a different target viewport reject unsafe transforms", () => {
    for (const change of [
        { screenX: geometry.screenX + 10 }, { screenY: geometry.screenY + 10 },
        { devicePixelRatio: 1.25 }, { browserInsetHeight: 110 }, { browserInsetWidth: 40 },
        { fullscreen: true }, { width: 900 }, { height: 700 }
    ]) {
        strict_1.default.equal((0, gaze_geometry_1.mapCalibratedGazeToViewport)({ x: .5, y: .5 }, calibration, 1000, 800, { ...geometry, ...change }), null, JSON.stringify(change));
    }
});
(0, node_test_1.default)("legacy and unknown-origin calibration retains conservative size compatibility", () => {
    const legacy = { ...calibration, quality: {} };
    strict_1.default.ok((0, gaze_geometry_1.mapCalibratedGazeToViewport)({ x: .5, y: .5 }, legacy, 1000, 800, null));
    strict_1.default.equal((0, gaze_geometry_1.mapCalibratedGazeToViewport)({ x: .5, y: .5 }, legacy, 1200, 800, null), null);
    strict_1.default.equal((0, gaze_geometry_1.mapCalibratedGazeToViewport)({ x: .5, y: .5 }, calibration, 1200, 800, null), null);
    strict_1.default.equal((0, gaze_geometry_1.mapCalibratedGazeToViewport)({ x: .5, y: .5 }, legacy, 1000, 800, { ...geometry, devicePixelRatio: 1.25 }), null);
});
(0, node_test_1.default)("invalid input cannot create usable geometry or gaze", () => {
    strict_1.default.equal((0, gaze_geometry_1.mapCalibratedGazeToViewport)({ x: NaN, y: .5 }, calibration, 1000, 800, geometry), null);
    strict_1.default.equal((0, gaze_geometry_1.mapCalibratedGazeToViewport)({ x: .5, y: .5 }, calibration, 0, 800, geometry), null);
    strict_1.default.equal((0, gaze_geometry_1.mapCalibratedGazeToViewport)(null, calibration, 1000, 800, geometry), null);
    strict_1.default.equal((0, gaze_geometry_1.mapCalibratedGazeToViewport)({ x: 1.8, y: .5 }, calibration, 2000, 800, { ...geometry, width: 2000 }), null, "larger windows must not admit arbitrary calibration extrapolation");
    const stale = { ...calibration, quality: { viewportGeometry: { ...geometry, width: 700 } } };
    strict_1.default.equal((0, gaze_geometry_1.mapCalibratedGazeToViewport)({ x: .5, y: .5 }, stale, 1000, 800, geometry), null);
});
