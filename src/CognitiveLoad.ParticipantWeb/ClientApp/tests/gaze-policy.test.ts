import assert from "node:assert/strict";
import test from "node:test";
import { gazePolicyDecision } from "../src/gaze-policy";
test("Disabled never requests camera", () => assert.deepEqual(gazePolicyDecision("Disabled"), {
	requestCamera: false,
	allowContinueWithoutGaze: false
}));
test("Optional permits safe fallback", () => assert.deepEqual(gazePolicyDecision("Optional"), {
	requestCamera: true,
	allowContinueWithoutGaze: true
}));
test("Required blocks fallback", () => assert.deepEqual(gazePolicyDecision("Required"), {
	requestCamera: true,
	allowContinueWithoutGaze: false
}));
