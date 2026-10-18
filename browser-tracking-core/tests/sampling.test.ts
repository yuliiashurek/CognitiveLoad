import assert from "node:assert/strict";
import test from "node:test";
import { IntervalSampler, POINTER_SAMPLE_INTERVAL_MS } from "../src/sampling";

test("pointer sampler emits at the configurable spike interval", () => {
    assert.equal(POINTER_SAMPLE_INTERVAL_MS, 33);
    const sampler = new IntervalSampler(POINTER_SAMPLE_INTERVAL_MS);
    assert.equal(sampler.shouldSample(0), true);
    assert.equal(sampler.shouldSample(20), false);
    assert.equal(sampler.shouldSample(32), false);
    assert.equal(sampler.shouldSample(33), true);
    assert.equal(sampler.shouldSample(50), false);
    assert.equal(sampler.shouldSample(66), true);
});
