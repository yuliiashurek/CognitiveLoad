import assert from "node:assert/strict";
import test from "node:test";
import { mapCalibratedGazeToViewport } from "./gaze-geometry.mjs";
const geometry = {
    width: 1000, height: 800, devicePixelRatio: 1,
    screenX: 20, screenY: 30, browserInsetWidth: 16, browserInsetHeight: 88, fullscreen: false
};
const calibration = {
    viewportWidth: 1000, viewportHeight: 800, devicePixelRatio: 1,
    quality: { viewportGeometry: geometry }
};
test("stable-origin resize retains calibrated pixel position rather than stretching gaze", () => {
    const point = mapCalibratedGazeToViewport({ x: .6, y: .75 }, calibration, 1200, 1000, { ...geometry, width: 1200, height: 1000 });
    assert.equal(point?.x, .5);
    assert.equal(point?.y, .6);
    assert.equal(point?.clamped, false);
});
test("shrinking viewport maps only bounded near-edge errors and preserves out-of-area data", () => {
    const current = { ...geometry, width: 800 };
    const near = mapCalibratedGazeToViewport({ x: .85, y: .5 }, calibration, 800, 800, current);
    assert.equal(near?.x, 1);
    assert.equal(near?.clamped, true);
    assert.equal(mapCalibratedGazeToViewport({ x: 1, y: .5 }, calibration, 800, 800, current), null);
});
test("moved windows, scale, chrome, fullscreen, and a different target viewport reject unsafe transforms", () => {
    for (const change of [
        { screenX: geometry.screenX + 10 }, { screenY: geometry.screenY + 10 },
        { devicePixelRatio: 1.25 }, { browserInsetHeight: 110 }, { browserInsetWidth: 40 },
        { fullscreen: true }, { width: 900 }, { height: 700 }
    ]) {
        assert.equal(mapCalibratedGazeToViewport({ x: .5, y: .5 }, calibration, 1000, 800, { ...geometry, ...change }), null, JSON.stringify(change));
    }
});
test("legacy and unknown-origin calibration retains conservative size compatibility", () => {
    const legacy = { ...calibration, quality: {} };
    assert.ok(mapCalibratedGazeToViewport({ x: .5, y: .5 }, legacy, 1000, 800, null));
    assert.equal(mapCalibratedGazeToViewport({ x: .5, y: .5 }, legacy, 1200, 800, null), null);
    assert.equal(mapCalibratedGazeToViewport({ x: .5, y: .5 }, calibration, 1200, 800, null), null);
    assert.equal(mapCalibratedGazeToViewport({ x: .5, y: .5 }, legacy, 1000, 800, { ...geometry, devicePixelRatio: 1.25 }), null);
});
test("invalid input cannot create usable geometry or gaze", () => {
    assert.equal(mapCalibratedGazeToViewport({ x: NaN, y: .5 }, calibration, 1000, 800, geometry), null);
    assert.equal(mapCalibratedGazeToViewport({ x: .5, y: .5 }, calibration, 0, 800, geometry), null);
    assert.equal(mapCalibratedGazeToViewport(null, calibration, 1000, 800, geometry), null);
    assert.equal(mapCalibratedGazeToViewport({ x: 1.8, y: .5 }, calibration, 2000, 800, { ...geometry, width: 2000 }), null, "larger windows must not admit arbitrary calibration extrapolation");
    const stale = { ...calibration, quality: { viewportGeometry: { ...geometry, width: 700 } } };
    assert.equal(mapCalibratedGazeToViewport({ x: .5, y: .5 }, stale, 1000, 800, geometry), null);
});
