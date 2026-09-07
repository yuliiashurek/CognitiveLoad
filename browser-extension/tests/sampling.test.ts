import assert from "node:assert/strict";
import test from "node:test";
import { IntervalSampler, POINTER_SAMPLE_INTERVAL_MS } from "../src/sampling";

test("pointer sampler emits at the configurable spike interval", () => {
    assert.equal(POINTER_SAMPLE_INTERVAL_MS, 100);
    const sampler = new IntervalSampler(POINTER_SAMPLE_INTERVAL_MS);

    assert.equal(sampler.shouldSample(0), true);
    assert.equal(sampler.shouldSample(20), false);
    assert.equal(sampler.shouldSample(99), false);
    assert.equal(sampler.shouldSample(100), true);
    assert.equal(sampler.shouldSample(150), false);
    assert.equal(sampler.shouldSample(200), true);
});
