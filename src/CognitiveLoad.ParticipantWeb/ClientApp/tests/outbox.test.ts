import assert from "node:assert/strict";
import test from "node:test";
import { retryDelay } from "../src/hosted-outbox";

test("retry uses the same capped exponential policy as the External adapter", () => {
    assert.equal(retryDelay(1, 0), 1500);
    assert.equal(retryDelay(20, 1), 37500);
});
