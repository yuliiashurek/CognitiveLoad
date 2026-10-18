import assert from "node:assert/strict";
import test from "node:test";
import { createPrivacySafeLocatorHash } from "../src/external-step-tracking";

test("stateful control identity stays stable when unrelated DOM nodes are inserted", () => {
    const before = createPrivacySafeLocatorHash("input", "control", "radio", "appearance-dark", "2.1", 15);
    const after = createPrivacySafeLocatorHash("input", "control", "radio", "appearance-dark", "5.9", 311);
    assert.equal(before, after);
});
