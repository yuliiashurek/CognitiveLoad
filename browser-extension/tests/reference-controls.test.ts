import test from "node:test";
import assert from "node:assert/strict";
import { ReferenceClock, resizePanelRect, matchesResultSearch } from "../src/reference-controls";
import { recommendResults, type VerificationState } from "../src/result-verification";
test("nested panel/manual/review pauses exclude time only once", () =>
{
	const c = new ReferenceClock();
	c.reset(100);
	c.set("panel", true, 200);
	c.set("review", true, 250);
	c.set("panel", false, 300);
	assert.equal(c.elapsed(900), 100);
	c.set("review", false, 1000);
	assert.equal(c.elapsed(1100), 200);
	c.clear(1200);
	assert.equal(c.paused, false);
	assert.equal(c.elapsed(1300), 100);
});
test("active reference time survives navigation and remains frozen while paused", () =>
{
	const c = new ReferenceClock();
	c.restore(100, 1500, true);
	assert.equal(c.elapsed(10000), 1500);
	c.set("manual", false, 10000);
	assert.equal(c.elapsed(11000), 2500);
	c.clear(12000);
	assert.equal(c.elapsed(13000), 1000);
});
test("recommendations ignore text equality, unchanged surroundings and weak visibility", () =>
{
	const base = {
		ready: true,
		truncated: false,
		origin: "https://example.org",
		observations: []
	} as unknown as VerificationState;
	const after = {
		...base,
		observations: [{
			key: "tab",
			property: "selected" as const,
			value: true
		}, {
			key: "ambient",
			property: "visible" as const,
			value: true
		}, {
			key: "text",
			property: "text" as const,
			value: "hash"
		}]
	};
	assert.deepEqual(recommendResults(base, after).map(x => x.key), ["tab"]);
	assert.deepEqual(recommendResults(after, after), []);
	assert.deepEqual(recommendResults(base, {
		...after,
		ready: false
	}), []);
});

test("all corners resize while keeping the opposite corner fixed", () =>
{
	const r = {
		left: 100,
		top: 100,
		width: 400,
		height: 300
	};
	assert.deepEqual(resizePanelRect(r, "nw", -20, -30, 1000, 800), {
		left: 80,
		top: 70,
		width: 420,
		height: 330
	});
	assert.deepEqual(resizePanelRect(r, "ne", 20, -30, 1000, 800), {
		left: 100,
		top: 70,
		width: 420,
		height: 330
	});
	assert.deepEqual(resizePanelRect(r, "sw", -20, 30, 1000, 800), {
		left: 80,
		top: 100,
		width: 420,
		height: 330
	});
	assert.deepEqual(resizePanelRect(r, "se", 20, 30, 1000, 800), {
		left: 100,
		top: 100,
		width: 420,
		height: 330
	});
	assert.deepEqual(resizePanelRect(r, "nw", 999, 999, 1000, 800), {
		left: 240,
		top: 300,
		width: 260,
		height: 100
	});
	assert.deepEqual(resizePanelRect(r, "se", 999, 999, 1000, 800), {
		left: 100,
		top: 100,
		width: 900,
		height: 700
	});
});
test("search supports Ukrainian, case folding and words in any order", () =>
{
	assert.ok(matchesResultSearch("тест252: вибрано", "ТЕСТ252 вибрано"));
	assert.ok(matchesResultSearch("Код | Дата початку | Дата закінчення: видимий", "видимий початку"));
	assert.ok(matchesResultSearch("anything", "  "));
	assert.equal(matchesResultSearch("тест252: вибрано", "грід"), false);
});
