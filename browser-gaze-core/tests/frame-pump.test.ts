import { test } from "node:test";
import { strict as assert } from "node:assert";
import { pumpFrames } from "../src/frame-pump";
import { captureQuality } from "../src/capture-quality";
import { projectToScreen } from "../src/edge-projection";
test("edge projection preserves interior, bounds modest overshoot and rejects far corners", () =>
{
	assert.deepEqual(projectToScreen({
		x: .4,
		y: .6
	}), {
		x: .4,
		y: .6,
		clamped: false
	});
	assert.deepEqual(projectToScreen({
		x: -.1,
		y: .6
	}), {
		x: 0,
		y: .6,
		clamped: true
	});
	assert.deepEqual(projectToScreen({
		x: 1.15,
		y: .6
	}), {
		x: 1,
		y: .6,
		clamped: true
	});
	assert.equal(projectToScreen({
		x: 1.151,
		y: .6
	}), null);
	assert.equal(projectToScreen({
		x: -.12,
		y: -.12
	}), null);
	assert.equal(projectToScreen({
		x: NaN,
		y: 0
	}), null);
});
test("preflight rejects 1Hz, missing frame times and tracking loss", () =>
{
	const samples = Array.from({ length: 40 }, (_, i) => ({
		valid: true,
		capturedAtEpochMs: i * 125,
		yawRadians: 0,
		pitchRadians: 0,
		faceConfidence: 1,
		inferenceLatencyMs: 0,
		faceDetectionLatencyMs: 0
	}));
	assert.equal(captureQuality(samples).accepted, true);
	assert.equal(captureQuality(samples.map((x, i) => ({
		...x,
		capturedAtEpochMs: i * 1000
	}))).accepted, false);
	assert.equal(captureQuality(samples.map(x => ({
		...x,
		capturedAtEpochMs: undefined
	}))).accepted, false);
	assert.equal(captureQuality(samples.map((x, i) => ({
		...x,
		valid: i < 20
	}))).accepted, false);
});
test("frame clock caps capture at 8 Hz without timers and closes skipped frames", async () =>
{
	let closed = 0;
	const selected: number[] = [];
	const frames = new ReadableStream({
		start(c)
		{
			for (let i = 0; i < 31; i++)
				c.enqueue({
					timestamp: i * 1000000 / 30,
					close()
					{
						closed++;
					}
				});
			c.close();
		}
	});
	await pumpFrames(frames.getReader(), () => true, 125, async frame =>
	{
		selected.push(frame.timestamp);
	});
	assert.equal(closed, 31);
	assert.equal(selected.length, 8);
	assert.ok(selected.slice(1).every((t, i) => t - selected[i] >= 125000));
});
test("paused capture drains camera frames without inference", async () =>
{
	let closed = 0, called = 0;
	const frames = new ReadableStream({
		start(c)
		{
			c.enqueue({
				timestamp: 0,
				close()
				{
					closed++;
				}
			});
			c.close();
		}
	});
	await pumpFrames(frames.getReader(), () => false, 125, async () =>
	{
		called++;
	});
	assert.equal(closed, 1);
	assert.equal(called, 0);
});
test("inference failure still closes current frame and releases reader", async () =>
{
	let closed = 0;
	const frames = new ReadableStream({
		start(c)
		{
			c.enqueue({
				timestamp: 0,
				close()
				{
					closed++;
				}
			});
			c.close();
		}
	});
	await assert.rejects(pumpFrames(frames.getReader(), () => true, 125, async () =>
	{
		throw new Error("model failed");
	}));
	assert.equal(closed, 1);
	assert.equal(frames.locked, false);
});
