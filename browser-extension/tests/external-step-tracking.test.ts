import assert from "node:assert/strict";
import test from "node:test";
import { classifyAutomaticSeverity, createPrivacySafeLocatorHash, detectCompletionSignature, matchesCompletionSignature,
    type SanitizedPageState } from "../src/external-step-tracking";

const state: SanitizedPageState = {
    schemaVersion: 1,
    origin: "https://example.org",
    pathname: "/reports/42",
    title: "Report",
    viewport: { width: 1280, height: 720, devicePixelRatio: 1 },
    scroll: { x: 0, y: 0 },
    elements: [{ locatorHash: "eabc", tag: "main", role: "region", type: null, visible: true,
        checked: null, selected: null, disabled: false, expanded: null,
        bounds: { x: 0, y: 0, width: 100, height: 100 } }],
    semantic: { dialogs: 0, invalidControls: 0, selectedControls: 2 },
    truncated: false
};

test("completion matching is based on final semantic state, not the action route", () => {
    const signature = JSON.stringify({ pathname: "/reports/42", requiredElementHashes: ["eabc"], minSelectedControls: 2 });
    assert.equal(matchesCompletionSignature(state, signature), true);
    assert.equal(matchesCompletionSignature({ ...state, pathname: "/reports/new" }, signature), false);
});

test("completion signature distinguishes the checked reference controls from a different final choice", () => {
    const control = (locatorHash: string, checked: boolean) => ({
        locatorHash, tag: "input", role: "control", type: "radio", visible: true,
        checked, selected: null, disabled: false, expanded: null,
        bounds: { x: 0, y: 0, width: 20, height: 20 }
    });
    const before: SanitizedPageState = {
        ...state,
        elements: [control("elight", true), control("edark", false)],
        semantic: { ...state.semantic, selectedControls: 1 }
    };
    const reference: SanitizedPageState = {
        ...state,
        elements: [control("elight", false), control("edark", true)],
        semantic: { ...state.semantic, selectedControls: 1 }
    };
    const signature = detectCompletionSignature(before, reference);

    assert.deepEqual(signature.rule.requiredCheckedElementHashes, ["edark"]);
    assert.equal(matchesCompletionSignature(reference, JSON.stringify(signature.rule)), true);
    assert.equal(matchesCompletionSignature(before, JSON.stringify(signature.rule)), false);
});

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
