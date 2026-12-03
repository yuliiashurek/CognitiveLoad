import assert from "node:assert/strict";
import test from "node:test";
import { validateAndRefineCalibration, VALIDATION_POINTS, REFINEMENT_VALIDATION_POINTS, collectCalibrationSamples, calibrationFailureMessage, CalibrationQualityError } from "../src/gaze-calibration";
import { evaluatePoint, acceptsValidation, type RawGazeObservation } from "@cognitive-load/browser-gaze-core";
const sample: RawGazeObservation = {
	valid: true,
	yawRadians: .1,
	pitchRadians: .2,
	faceConfidence: .95,
	inferenceLatencyMs: 300,
	faceDetectionLatencyMs: 50
};
test("slow valid camera extends validation beyond 1.6 seconds", async () =>
{
	const values: RawGazeObservation[] = [];
	let elapsed = 0;
	const result = await collectCalibrationSamples(() => values, 1600, async ms =>
	{
		elapsed += ms;
		if (elapsed % 400 === 0)
		{
			values.push({ ...sample });
		}
	});
	assert.equal(elapsed, 6400);
	assert.equal(result.length, 16);
	assert.equal(evaluatePoint(result).accepted, true);
});
test("collection respects minimum observation time and has a bounded timeout", async () =>
{
	let elapsed = 0;
	await collectCalibrationSamples(() => Array.from({ length: 20 }, () => ({ ...sample })), 2800, async ms =>
	{
		elapsed += ms;
	});
	assert.equal(elapsed, 2800);
	elapsed = 0;
	const empty = await collectCalibrationSamples(() => [], 1600, async ms =>
	{
		elapsed += ms;
	});
	assert.equal(elapsed, 8000);
	assert.equal(evaluatePoint(empty).accepted, false);
});
test("additional time does not bypass quality or accuracy criteria", async () =>
{
	const values = Array.from({ length: 20 }, () => ({
		...sample,
		faceConfidence: .2
	}));
	const result = await collectCalibrationSamples(() => values, 1600, async () =>
	{
	});
	assert.equal(evaluatePoint(result).accepted, false);
	assert.equal(acceptsValidation({
		mean: .15,
		p95: .25
	}, 5), true);
	assert.equal(acceptsValidation({
		mean: .151,
		p95: .25
	}, 5), false);
	assert.equal(acceptsValidation({
		mean: .05,
		p95: .1
	}, 4), false);
});
test("failure messages distinguish slow collection, accuracy and technical failures", () =>
{
	const slow = calibrationFailureMessage(new CalibrationQualityError("insufficient-valid-samples"));
	const accuracy = calibrationFailureMessage(new CalibrationQualityError("validation 5/5 points; p95=0.4"));
	assert.notEqual(slow, accuracy);
	assert.notEqual(accuracy, calibrationFailureMessage(new Error("runtime failure")));
	assert.equal(accuracy, "Недостатня точність камери або недостатнє освітлення.");
});

const training = [.1, .5, .9].flatMap(x => [.1, .5, .9].map(y => ({
	targetX: x,
	targetY: y,
	yawRadians: x,
	pitchRadians: y
})));
test("accurate calibration finishes without extra points", async () =>
{
	let calls = 0;
	const result = await validateAndRefineCalibration(training, async (targets, refining) =>
	{
		calls++;
		assert.equal(refining, false);
		return targets.map(([x, y]) => ({
			targetX: x,
			targetY: y,
			yawRadians: x,
			pitchRadians: y
		}));
	});
	assert.equal(calls, 1);
	assert.equal(result.refined, false);
	assert.equal(acceptsValidation(result.metrics, 5), true);
});
test("refinement requires fresh targets and does not accept the training fit", async () =>
{
	let calls = 0;
	const result = await validateAndRefineCalibration(training, async (targets, refining) =>
	{
		calls++;
		assert.equal(refining, calls === 2);
		assert.deepEqual(targets, calls === 1 ? VALIDATION_POINTS : REFINEMENT_VALIDATION_POINTS);
		if (refining)
		{
			assert.ok(targets.every(([x, y]) => !VALIDATION_POINTS.some(([a, b]) => a === x && b === y)));
		}
		// A signal unrelated to target position must remain rejected after refinement.
		return targets.map(([x, y]) => ({
			targetX: x,
			targetY: y,
			yawRadians: 0,
			pitchRadians: 0
		}));
	});
	assert.equal(calls, 2);
	assert.equal(result.refined, true);
	assert.equal(acceptsValidation(result.metrics, 5), false);
});
