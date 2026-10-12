import assert from "node:assert/strict";
import test from "node:test";
import { classifyAutomaticSeverity, createPrivacySafeLocatorHash } from "../src/external-step-tracking";

test("stateful control identity stays stable when unrelated DOM nodes are inserted", () => {
    const before = createPrivacySafeLocatorHash("input", "control", "radio", "appearance-dark", "2.1", 15);
    const after = createPrivacySafeLocatorHash("input", "control", "radio", "appearance-dark", "5.9", 311);
    assert.equal(before, after);
});

test("failed completion and abandonment receive observable-consequence severity", () => {
    assert.equal(classifyAutomaticSeverity("validation", 1), 1);
    assert.equal(classifyAutomaticSeverity("failed-completion"), 2);
    assert.equal(classifyAutomaticSeverity("abandoned"), 3);
});
