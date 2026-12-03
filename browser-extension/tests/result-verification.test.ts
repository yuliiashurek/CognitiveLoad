import assert from "node:assert/strict";
import test from "node:test";
import { evaluateAutomatic, normalizeScreenText, validScreen, type ScreenModel, type AutomaticRule } from "../src/automatic-result";
import
{
	evaluateResult, proposeResults, resultCandidates, resourceIdentity, waitForResult,
	type VerificationState, type ResultRule
} from "../src/result-verification";
const key = "a".repeat(64), other = "b".repeat(64);
const state: VerificationState = {
	schemaVersion: 1,
	origin: "https://example.org",
	pathname: "/files",
	title: "",
	viewport: {
		width: 1280,
		height: 720,
		devicePixelRatio: 1
	},
	scroll: {
		x: 0,
		y: 0
	},
	elements: [],
	semantic: {
		dialogs: 0,
		invalidControls: 0,
		selectedControls: 0
	},
	truncated: false,
	ready: true,
	pageIdentity: "c".repeat(64),
	observations: [{
		key,
		property: "selected",
		value: true
	}]
};
const rule: ResultRule = {
	version: 2,
	origin: state.origin,
	pageIdentity: state.pageIdentity,
	reviewed: true,
	assertions: state.observations
};
const json = JSON.stringify(rule);
const screen = (text: string[], state: string[] = []): ScreenModel => ({
	text,
	state,
	structure: ["common-layout"],
	media: [],
	opaque: false
});
const autoRule = (before: ScreenModel, after: ScreenModel, actions: string[] = []): AutomaticRule => ({
	version: 3,
	origin: "https://example.org",
	before,
	after,
	actions
});
test("automatic same-URL screens tolerate changed dynamic content but reject unchanged and unrelated screens", () =>
{
	const before = screen(["toolbar", "list", "orders", "create"]);
	const after = screen(["toolbar", "attachments", "preview", "download", "document"]);
	const r = autoRule(before, after, ["open"]);
	assert.equal(evaluateAutomatic(r, r.origin, screen([...after.text, "new timestamp"])).outcome, "matched");
	assert.equal(evaluateAutomatic(r, r.origin, before, ["open"]).outcome, "not-matched");
	assert.equal(evaluateAutomatic(r, r.origin, screen(["toolbar", "settings", "password"]), ["open"]).outcome,
		"not-matched");
	assert.equal(evaluateAutomatic(r, "https://other.org", after).outcome, "inconclusive");
});
test("selection changes need the expected row, not merely an unchanged table", () =>
{
	const before = screen(["toolbar", "file-a", "file-b"]);
	const after = screen(before.text, ["selected-a"]);
	const r = autoRule(before, after, ["select-a"]);
	assert.equal(evaluateAutomatic(r, r.origin, after).outcome, "matched");
	assert.equal(evaluateAutomatic(r, r.origin, screen(before.text, ["selected-b"]), ["select-a"]).outcome,
		"not-matched");
});
test("invisible effects use explicitly labelled action inference without claiming a download", () =>
{
	const view = screen(["document", "download", "toolbar"]);
	const r = autoRule(view, view, ["download"]);
	assert.equal(evaluateAutomatic(r, r.origin, view, ["print"]).outcome, "not-matched");
	assert.equal(evaluateAutomatic(r, r.origin, view, ["download"]).method, "action-inferred");
	assert.equal(evaluateAutomatic(r, r.origin, view, []).outcome, "not-matched");
});
test("dates, time and sessions normalize but file names and short business IDs survive", () =>
{
	assert.equal(normalizeScreenText("Updated 12.10.2026 21:05:17 session=one"), normalizeScreenText("Updated 13.10.2026 22:09:52 session=two"));
	assert.notEqual(normalizeScreenText("file42.pdf"), normalizeScreenText("file43.pdf"));
	assert.notEqual(normalizeScreenText("Order 42"), normalizeScreenText("Order 43"));
	assert.equal(validScreen({
		...screen([]),
		text: ["private label"]
	}), false);
});
test("closing a dialog is recognized through removed content; an empty wrong screen cannot pass", () =>
{
	const after = screen(["toolbar", "files", "list"]);
	const before = screen([...after.text, "dialog", "cancel", "confirm"]);
	const r = autoRule(before, after);
	assert.equal(evaluateAutomatic(r, r.origin, after).outcome, "matched");
	assert.notEqual(evaluateAutomatic(r, r.origin, screen([])).outcome, "matched");
});
test("selection verifies the intended object, not the number of selected rows", () =>
{
	assert.equal(evaluateResult(state, json), "matched");
	assert.equal(evaluateResult({
		...state,
		observations: [{
			key,
			property: "selected",
			value: false
		},
		{
			key: other,
			property: "selected",
			value: true
		}]
	}, json), "not-matched");
});
test("missing, duplicate, incomplete, cross-origin and legacy evidence is inconclusive", () =>
{
	for (const changed of [{ observations: [] }, { observations: [...state.observations, ...state.observations] },
	{ truncated: true }, { ready: false }, { pageIdentity: "d".repeat(64) }, { origin: "https://other.example" }])
		assert.equal(evaluateResult({
			...state,
			...changed
		}, json), "inconclusive");
	for (const value of ["{}", "null", "[]", "bad-json", '{"minSelectedControls":1}',
		JSON.stringify({
			...rule,
			reviewed: false
		}), JSON.stringify({
			...rule,
			unknown: true
		}),
		JSON.stringify({
			...rule,
			assertions: []
		})])
		assert.equal(evaluateResult(state, value), "inconclusive");
});
test("unchanged controls and absent final evidence never create a completion proposal", () =>
{
	assert.deepEqual(proposeResults(state, state), []);
	assert.deepEqual(proposeResults(state, {
		...state,
		observations: []
	}), []);
	assert.deepEqual(proposeResults(state, {
		...state,
		truncated: true
	}), []);
	const before = {
		...state,
		observations: [{
			key,
			property: "selected" as const,
			value: false
		}]
	};
	assert.equal(proposeResults(before, state).length, 1);
});

test("candidate lists retain duplicate ambiguity and ignore image placeholders", () =>
{
	const selected = {
		key,
		property: "selected" as const,
		value: true
	};
	const visible = {
		key: other,
		property: "visible" as const,
		value: true
	};
	const loaded = {
		key: other,
		property: "loaded" as const,
		value: false
	};
	const after = {
		...state,
		observations: [selected, { ...selected }, visible, loaded]
	};
	assert.deepEqual(resultCandidates(after).map(({ key, property }) => ({
		key,
		property
	})), [visible, loaded].map(({ key, property }) => ({
			key,
			property
		})));
	assert.deepEqual(proposeResults({
		...state,
		observations: []
	}, after), []);
	assert.deepEqual(proposeResults(after, {
		...state,
		observations: [selected]
	}), []);
	const changed = proposeResults({
		...state,
		observations: [loaded]
	}, {
			...state,
			observations: [visible, {
				...loaded,
				value: true
			}]
		});
	assert.deepEqual(changed.map(x => x.property), ["loaded"]);
});

test("large candidate lists do not repeatedly scan all observations", () =>
{
	let reads = 0;
	const observations = Array.from({ length: 2000 }, (_, i) => ({
		get key()
		{
			reads++;
			return i.toString(16).padStart(64, "0");
		},
		property: "selected" as const,
		value: true
	}));
	const large = {
		...state,
		observations
	};
	assert.equal(resultCandidates(large).length, observations.length);
	assert.equal(proposeResults(large, large).length, 0);
	assert.ok(reads < observations.length * 20, `Repeated full scans: ${reads} observation reads`);
});
test("alternatives retain their entire conjunction rather than common ambient state", () =>
{
	const alternative = {
		...rule,
		assertions: [{
			key: other,
			property: "loaded",
			value: true
		}]
	};
	const alternatives = JSON.stringify({
		version: 2,
		alternatives: [rule, alternative]
	});
	assert.equal(evaluateResult(state, alternatives), "matched");
	assert.equal(evaluateResult({
		...state,
		observations: []
	}, alternatives), "inconclusive");
});
test("session rotation preserves resources but different files and resource parameters differ", () =>
{
	const first = resourceIdentity("https://example.org/(S(first))/files/a.pdf?PHPSESSID=one&id=42&X-Amz-Signature=abc");
	assert.equal(first, resourceIdentity("https://example.org/(S(second))/files/a.pdf?id=42&PHPSESSID=two&X-Amz-Signature=def"));
	assert.notEqual(first, resourceIdentity("https://example.org/(S(second))/files/b.pdf?id=42"));
	assert.notEqual(first, resourceIdentity("https://example.org/(S(second))/files/a.pdf?id=43"));
	assert.notEqual(resourceIdentity("https://example.org/#/files/1"),
		resourceIdentity("https://example.org/#/files/2"));
	assert.notEqual(resourceIdentity("https://example.org/?token=a"), resourceIdentity("https://example.org/?token=b"));
	assert.equal(resourceIdentity("blob:https://example.org/opaque"), null);
});
test("delayed results are retried and transient matches cannot pass", async () =>
{
	let calls = 0;
	assert.equal(await waitForResult(json, async () => ++calls < 2 ? {
		...state,
		ready: false
	} : state, () => true, 1500), "matched");
	assert.ok(calls >= 3);
	let samples = 0;
	assert.notEqual(await waitForResult(json, async () => ++samples === 1 ? state : {
		...state,
		ready: false
	}, () => true, 400), "matched");
	assert.equal(await waitForResult(json, async () => state, () => false), "inconclusive");
});

test("reviewed field values require exact hashes and reject raw data", () =>
{
	const valueRule = {
		...rule,
		assertions: [{
			key,
			property: "value",
			value: "d".repeat(64)
		}]
	};
	const correct = {
		...state,
		observations: [{
			key,
			property: "value" as const,
			value: "d".repeat(64)
		}]
	};
	assert.equal(evaluateResult(correct, JSON.stringify(valueRule)), "matched");
	assert.equal(evaluateResult({
		...correct,
		observations: [{
			key,
			property: "value",
			value: "e".repeat(64)
		}]
	}, JSON.stringify(valueRule)), "not-matched");
	assert.equal(evaluateResult(correct, JSON.stringify({
		...valueRule,
		assertions: [{
			key,
			property: "value",
			value: "raw secret"
		}]
	})), "inconclusive");
});

test("reviewed action-only and combined conditions require actual matching action evidence", () =>
{
	const actionRule = {
		...rule,
		mode: "action",
		actions: [other],
		assertions: []
	};
	assert.equal(evaluateResult(state, JSON.stringify(actionRule)), "not-matched");
	assert.equal(evaluateResult(state, JSON.stringify(actionRule), [key]), "not-matched");
	assert.equal(evaluateResult(state, JSON.stringify(actionRule), [other]), "matched");
	const both = {
		...rule,
		mode: "both",
		actions: [other]
	};
	assert.equal(evaluateResult(state, JSON.stringify(both), []), "not-matched");
	assert.equal(evaluateResult(state, JSON.stringify(both), [other]), "matched");
	assert.equal(evaluateResult({
		...state,
		observations: []
	}, JSON.stringify(both), [other]), "inconclusive");
	for (const malformed of [{
		...actionRule,
		actions: []
	}, {
		...actionRule,
		assertions: rule.assertions
	}, {
		...both,
		mode: "unknown"
	}, {
		...rule,
		actions: [other]
	}])
		assert.equal(evaluateResult(state, JSON.stringify(malformed), [other]), "inconclusive");
});


test("table conditions bind columns in the same row, ignore order and unselected values", () =>
{
	const c = (column: string, value: string) => ({
		column: column.repeat(64),
		value: value.repeat(64)
	});
	const tables = [{
		key,
		rows: [[c("d", "1"), c("e", "2")], [c("d", "3"), c("e", "4")]]
	}];
	const expected = {
		...rule,
		assertions: [],
		mode: "result",
		actions: [],
		tables
	};
	const verify = (rows: typeof tables[0]["rows"]) => evaluateResult({
		...state,
		tables: [{
			key,
			rows
		}]
	}, JSON.stringify(expected));
	assert.equal(verify([[c("d", "3"), c("e", "4"), c("f", "5")], [c("e", "2"), c("d", "1"), c("f", "6")]]), "matched");
	assert.notEqual(verify([[c("d", "1"), c("e", "4")], [c("d", "3"), c("e", "2")]]), "matched");
	assert.notEqual(verify([[c("e", "1"), c("d", "2")], [c("e", "3"), c("d", "4")]]), "matched");
});
test("table selection requires distinct rows and can reassign overlapping row matches", () =>
{
	const cell = {
		column: other,
		value: "1".repeat(64)
	}, extra = {
		column: "d".repeat(64),
		value: "2".repeat(64)
	};
	const expected = {
		...rule,
		assertions: [],
		tables: [{
			key,
			rows: [[cell], [cell, extra]]
		}]
	};
	const verify = (rows: typeof expected.tables[0]["rows"]) => evaluateResult({
		...state,
		tables: [{
			key,
			rows
		}]
	}, JSON.stringify(expected));
	assert.equal(verify([[cell, extra], [cell]]), "matched");
	assert.notEqual(verify([[cell, extra]]), "matched");
	assert.notEqual(evaluateResult({
		...state,
		tables: [{
			key,
			rows: [[cell]]
		}, {
			key,
			rows: [[cell]]
		}]
	}, JSON.stringify(expected)), "matched");
});
