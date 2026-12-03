import assert from "node:assert/strict";
import test from "node:test";
import { gazeSamplingDelay, aggregatePoint, selectCalibration, acceptsValidation, validationError, decodeAngle, evaluatePoint, expandedSquare, fitCalibration, predict, rgbaToImageNetNchw } from "../src/index";

test("preprocessing uses RGB ImageNet NCHW parity", () =>
{
	const value = rgbaToImageNetNchw(new Uint8ClampedArray([255, 128, 0, 255]), 1, 1);
	assert.ok(Math.abs(value[0] - (1 - .485) / .229) < 1e-6);
	assert.ok(Math.abs(value[1] - (128 / 255 - .456) / .224) < 1e-6);
	assert.ok(Math.abs(value[2] - (0 - .406) / .225) < 1e-6);
});
test("face crop is expanded square and clamped", () => assert.deepEqual(expandedSquare({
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
test("angle decoding matches expected bin", () =>
{
	const logits = Array(90).fill(-100);
	logits[45] = 100;
	assert.ok(Math.abs(decodeAngle(logits)) < 1e-8);
});
test("affine calibration predicts coordinates and zones", () =>
{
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
	const p = predict(fitCalibration(values), 0, 0);
	assert.ok(Math.abs(p.x - .5) < 1e-6);
	assert.match(p.zone2x2, /^[01]:[01]$/);
	assert.equal(p.zone3x3, "1:1");
});
test("quality rejects tracking loss and accepts stable samples", () =>
{
	const stable = Array.from({ length: 16 }, (_, i) => ({
		valid: true,
		yawRadians: .1 + i * .001,
		pitchRadians: .2 + i * .001,
		faceConfidence: .9
	}));
	assert.equal(evaluatePoint(stable).accepted, true);
	assert.equal(evaluatePoint(stable.slice(0, 2)).accepted, false);
	assert.equal(aggregatePoint(.5, .5, stable).targetX, .5);
});

test("offscreen predictions stay offscreen and validation cannot hide extrapolation", () =>
{
	const model = {
		modelType: "affine-v1" as const,
		xCoefficients: [0, 1, 0],
		yCoefficients: [0, 0, 1],
		featureOrder: ["1", "yaw", "pitch"]
	};
	assert.equal(predict(model, 2, -1).x, 2);
	assert.equal(predict(model, 2, -1).y, -1);
	assert.ok(validationError(model, [{
		yawRadians: 2,
		pitchRadians: 2,
		targetX: 1,
		targetY: 1
	}]).mean > 1);
	assert.equal(acceptsValidation({
		mean: .1,
		p95: .18
	}, 5), true);
	assert.equal(acceptsValidation({
		mean: .1,
		p95: .18
	}, 3), false);
	assert.equal(acceptsValidation({
		mean: .1,
		p95: .65
	}, 5), false);
	assert.equal(acceptsValidation(validationError(model, []), 5), false);
});

test("model selection detects curvature without using final validation points", () =>
{
	const points = [-1, 0, 1].flatMap(yaw => [-1, 0, 1].map(pitch => ({
		yawRadians: yaw,
		pitchRadians: pitch,
		targetX: .5 + .3 * yaw + .08 * yaw * yaw,
		targetY: .5 + .3 * pitch + .07 * yaw * pitch
	})));
	const model = selectCalibration(points);
	assert.equal(model.modelType, "polynomial2-v1");
	const heldOut = [-.5, .5].flatMap(yaw => [-.5, .5].map(pitch => ({
		yawRadians: yaw,
		pitchRadians: pitch,
		targetX: .5 + .3 * yaw + .08 * yaw * yaw,
		targetY: .5 + .3 * pitch + .07 * yaw * pitch
	})));
	assert.ok(validationError(model, heldOut).p95 < .001);
	assert.ok(validationError(model, heldOut).mean < validationError(fitCalibration(points), heldOut).mean);
});
test("model selection keeps affine for a linear relationship", () =>
{
	const points = [-1, 0, 1].flatMap(yaw => [-1, 0, 1].map(pitch => ({
		yawRadians: yaw,
		pitchRadians: pitch,
		targetX: .5 + .3 * yaw,
		targetY: .5 + .3 * pitch
	})));
	assert.equal(selectCalibration(points).modelType, "affine-v1");
});

test("measurement gives slow inference time back to the UI without slowing calibration", () =>
{
	assert.equal(gazeSamplingDelay(125, 500, "measurement"), 40);
	assert.equal(gazeSamplingDelay(125, 103, "measurement"), 40);
	assert.equal(gazeSamplingDelay(125, 500, "calibration"), 0);
	assert.equal(gazeSamplingDelay(125, 20, "measurement"), 105);
});
