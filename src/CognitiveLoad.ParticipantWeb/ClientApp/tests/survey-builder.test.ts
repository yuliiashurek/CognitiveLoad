import assert from "node:assert/strict";
import test from "node:test";
import { classifyRecoveredFinalState } from "../src/survey-builder";

test("an immediately corrected failed save is minor, never critical", () => {
    assert.equal(classifyRecoveredFinalState(10, 12), "Minor");
});

test("a failed save requiring several recovery actions is major, never critical", () => {
    assert.equal(classifyRecoveredFinalState(10, 15), "Major");
});
