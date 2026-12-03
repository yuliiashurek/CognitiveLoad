"use strict";
var __importDefault = (this && this.__importDefault) || function (mod) {
    return (mod && mod.__esModule) ? mod : { "default": mod };
};
Object.defineProperty(exports, "__esModule", { value: true });
const strict_1 = __importDefault(require("node:assert/strict"));
const node_test_1 = __importDefault(require("node:test"));
const index_1 = require("../src/index");
(0, node_test_1.default)("preprocessing uses RGB ImageNet NCHW parity", () => {
    const value = (0, index_1.rgbaToImageNetNchw)(new Uint8ClampedArray([255, 128, 0, 255]), 1, 1);
    strict_1.default.ok(Math.abs(value[0] - (1 - .485) / .229) < 1e-6);
    strict_1.default.ok(Math.abs(value[1] - (128 / 255 - .456) / .224) < 1e-6);
    strict_1.default.ok(Math.abs(value[2] - (0 - .406) / .225) < 1e-6);
});
(0, node_test_1.default)("face crop is expanded square and clamped", () => strict_1.default.deepEqual((0, index_1.expandedSquare)({
    x: 0,
    y: 0,
    width: 100,
    height: 80
}, 640, 480), {
    x: 0,
    y: 0,
    width: 110,
    height: 100
}));
(0, node_test_1.default)("angle decoding matches expected bin", () => {
    const logits = Array(90).fill(-100);
    logits[45] = 100;
    strict_1.default.ok(Math.abs((0, index_1.decodeAngle)(logits)) < 1e-8);
});
(0, node_test_1.default)("affine calibration predicts coordinates and zones", () => {
    const values = [{
            targetX: .1,
            targetY: .1,
            yawRadians: -1,
            pitchRadians: -1
        }, {
            targetX: .9,
            targetY: .1,
            yawRadians: 1,
            pitchRadians: -1
        }, {
            targetX: .1,
            targetY: .9,
            yawRadians: -1,
            pitchRadians: 1
        }, {
            targetX: .9,
            targetY: .9,
            yawRadians: 1,
            pitchRadians: 1
        }];
    const p = (0, index_1.predict)((0, index_1.fitCalibration)(values), 0, 0);
    strict_1.default.ok(Math.abs(p.x - .5) < 1e-6);
    strict_1.default.match(p.zone2x2, /^[01]:[01]$/);
    strict_1.default.equal(p.zone3x3, "1:1");
});
(0, node_test_1.default)("quality rejects tracking loss and accepts stable samples", () => {
    const stable = Array.from({ length: 16 }, (_, i) => ({
        valid: true,
        yawRadians: .1 + i * .001,
        pitchRadians: .2 + i * .001,
        faceConfidence: .9
    }));
    strict_1.default.equal((0, index_1.evaluatePoint)(stable).accepted, true);
    strict_1.default.equal((0, index_1.evaluatePoint)(stable.slice(0, 2)).accepted, false);
    strict_1.default.equal((0, index_1.aggregatePoint)(.5, .5, stable).targetX, .5);
});
(0, node_test_1.default)("offscreen predictions stay offscreen and validation cannot hide extrapolation", () => {
    const model = {
        modelType: "affine-v1",
        xCoefficients: [0, 1, 0],
        yCoefficients: [0, 0, 1],
        featureOrder: ["1", "yaw", "pitch"]
    };
    strict_1.default.equal((0, index_1.predict)(model, 2, -1).x, 2);
    strict_1.default.equal((0, index_1.predict)(model, 2, -1).y, -1);
    strict_1.default.ok((0, index_1.validationError)(model, [{
            yawRadians: 2,
            pitchRadians: 2,
            targetX: 1,
            targetY: 1
        }]).mean > 1);
    strict_1.default.equal((0, index_1.acceptsValidation)({
        mean: .1,
        p95: .18
    }, 5), true);
    strict_1.default.equal((0, index_1.acceptsValidation)({
        mean: .1,
        p95: .18
    }, 3), false);
    strict_1.default.equal((0, index_1.acceptsValidation)({
        mean: .1,
        p95: .65
    }, 5), false);
    strict_1.default.equal((0, index_1.acceptsValidation)((0, index_1.validationError)(model, []), 5), false);
});
(0, node_test_1.default)("model selection detects curvature without using final validation points", () => {
    const points = [-1, 0, 1].flatMap(yaw => [-1, 0, 1].map(pitch => ({
        yawRadians: yaw,
        pitchRadians: pitch,
        targetX: .5 + .3 * yaw + .08 * yaw * yaw,
        targetY: .5 + .3 * pitch + .07 * yaw * pitch
    })));
    const model = (0, index_1.selectCalibration)(points);
    strict_1.default.equal(model.modelType, "polynomial2-v1");
    const heldOut = [-.5, .5].flatMap(yaw => [-.5, .5].map(pitch => ({
        yawRadians: yaw,
        pitchRadians: pitch,
        targetX: .5 + .3 * yaw + .08 * yaw * yaw,
        targetY: .5 + .3 * pitch + .07 * yaw * pitch
    })));
    strict_1.default.ok((0, index_1.validationError)(model, heldOut).p95 < .001);
    strict_1.default.ok((0, index_1.validationError)(model, heldOut).mean < (0, index_1.validationError)((0, index_1.fitCalibration)(points), heldOut).mean);
});
(0, node_test_1.default)("model selection keeps affine for a linear relationship", () => {
    const points = [-1, 0, 1].flatMap(yaw => [-1, 0, 1].map(pitch => ({
        yawRadians: yaw,
        pitchRadians: pitch,
        targetX: .5 + .3 * yaw,
        targetY: .5 + .3 * pitch
    })));
    strict_1.default.equal((0, index_1.selectCalibration)(points).modelType, "affine-v1");
});
(0, node_test_1.default)("measurement gives slow inference time back to the UI without slowing calibration", () => {
    strict_1.default.equal((0, index_1.gazeSamplingDelay)(125, 500, "measurement"), 40);
    strict_1.default.equal((0, index_1.gazeSamplingDelay)(125, 103, "measurement"), 40);
    strict_1.default.equal((0, index_1.gazeSamplingDelay)(125, 500, "calibration"), 0);
    strict_1.default.equal((0, index_1.gazeSamplingDelay)(125, 20, "measurement"), 105);
});
