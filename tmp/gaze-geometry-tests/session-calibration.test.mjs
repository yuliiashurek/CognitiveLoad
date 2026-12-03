import assert from "node:assert/strict";
import test from "node:test";
import { canReuseCalibration } from "./session-calibration.mjs";
const calibration = {
    id: "44444444-4444-4444-4444-444444444444",
    clientCreatedAt: "2026-01-01T00:00:00.000Z",
    devicePixelRatio: 1,
    model: {
        modelType: "affine-v1",
        xCoefficients: [.5, .1, 0],
        yCoefficients: [.5, 0, .1],
        featureOrder: ["1", "yaw", "pitch"]
    },
    quality: { schemaVersion: 2 },
    viewportWidth: 1200,
    viewportHeight: 800,
    fullscreen: false
};
test("calibration is reusable only within the same Session and compatible display", () => {
    const stored = {
        sessionId: "session-a",
        calibration
    };
    assert.equal(canReuseCalibration(stored, "session-a", {
        width: 1200,
        height: 800,
        devicePixelRatio: 1
    }), true);
    assert.equal(canReuseCalibration(stored, "session-b", {
        width: 1200,
        height: 800,
        devicePixelRatio: 1
    }), false);
    assert.equal(canReuseCalibration(stored, "session-a", {
        width: 1200,
        height: 650,
        devicePixelRatio: 1
    }), false, "changed viewport geometry requires recalibration");
    assert.equal(canReuseCalibration(stored, "session-a", {
        width: 900,
        height: 800,
        devicePixelRatio: 1
    }), false);
    assert.equal(canReuseCalibration(stored, "session-a", {
        width: 1200,
        height: 800,
        devicePixelRatio: 2
    }), false);
});
test("current schema 3 remains reusable with stable geometry and safely resized viewports", () => {
    const geometry = {
        width: 1200, height: 800, devicePixelRatio: 1,
        screenX: 20, screenY: 30, browserInsetWidth: 16, browserInsetHeight: 88, fullscreen: false
    };
    const stored = {
        sessionId: "session-a",
        calibration: { ...calibration, quality: { schemaVersion: 3, viewportGeometry: geometry } }
    };
    assert.equal(canReuseCalibration(stored, "session-a", { width: 1200, height: 800, devicePixelRatio: 1, geometry }), true);
    assert.equal(canReuseCalibration(stored, "session-a", { width: 1500, height: 1000, devicePixelRatio: 1,
        geometry: { ...geometry, width: 1500, height: 1000 } }), true);
    assert.equal(canReuseCalibration(stored, "session-a", { width: 400, height: 800, devicePixelRatio: 1,
        geometry: { ...geometry, width: 400 } }), true, "compatible calibration remains useful for the visible portion after shrinking");
    assert.equal(canReuseCalibration({ ...stored, calibration: { ...calibration, quality: { schemaVersion: 3 } } }, "session-a", { width: 1200, height: 800, devicePixelRatio: 1, geometry: null }), true, "existing schema 3 artifacts without geometry retain legacy size compatibility");
});
test("schema 3 reuse rejects unsafe changed display geometry and unsupported artifacts", () => {
    const geometry = {
        width: 1200, height: 800, devicePixelRatio: 1,
        screenX: 20, screenY: 30, browserInsetWidth: 16, browserInsetHeight: 88, fullscreen: false
    };
    const stored = {
        sessionId: "session-a",
        calibration: { ...calibration, quality: { schemaVersion: 3, viewportGeometry: geometry } }
    };
    for (const change of [{ screenX: 40 }, { screenY: 60 }, { browserInsetHeight: 100 },
        { devicePixelRatio: 2 }, { fullscreen: true }]) {
        assert.equal(canReuseCalibration(stored, "session-a", { width: 1200, height: 800, devicePixelRatio: 1,
            geometry: { ...geometry, ...change } }), false, JSON.stringify(change));
    }
    assert.equal(canReuseCalibration(stored, "session-a", { width: 1500, height: 1000, devicePixelRatio: 1,
        geometry: null }), false, "unknown-origin geometry cannot safely recover a larger resize");
    assert.equal(canReuseCalibration({ ...stored, calibration: { ...calibration, quality: { schemaVersion: 4 } } }, "session-a", { width: 1200, height: 800, devicePixelRatio: 1, geometry }), false);
});
