import { strict as assert } from "node:assert";
import { test, type TestContext } from "node:test";
import { webcrypto } from "node:crypto";
import { featureHash } from "../src/automatic-result";
import { navigationIdentity, observeScreenVisits, StableVisits } from "../src/screen-visits";
test("stable A-B-A records return; repeated checks and transient render states do not", () =>
{
	const v = new StableVisits();
	assert.equal(v.observe("A", 0), null);
	assert.equal(v.observe("A", 400), "A");
	assert.equal(v.observe("A", 800), null);
	assert.equal(v.observe("spinner", 900), null);
	assert.equal(v.observe("B", 1000), null);
	assert.equal(v.observe("B", 1400), "B");
	assert.equal(v.observe("A", 1600), null);
	assert.equal(v.observe("A", 2000), "A");
});
test("reload of the same task and screen is not a new visit", () =>
{
	const v = new StableVisits("A");
	v.observe("A", 0);
	assert.equal(v.observe("A", 500), null);
	v.observe("B", 600);
	assert.equal(v.observe("B", 1000), "B");
});

function observerFixture(t: TestContext)
{
	let now = 0, callback: (() => void) | undefined, visible = true, anchors: string[] = [], broken = false;
	const payloads: Record<string, unknown>[] = [];
	const saved = new Map<string, PropertyDescriptor | undefined>();
	for (const [name, value] of Object.entries({
		performance: { now: () => now },
		sessionStorage: { getItem: () => null, setItem: () => undefined },
		crypto: webcrypto
	}))
	{
		saved.set(name, Object.getOwnPropertyDescriptor(globalThis, name));
		Object.defineProperty(globalThis, name, { configurable: true, value });
	}
	t.after(() =>
	{
		for (const [name, descriptor] of saved)
		{
			if (descriptor) Object.defineProperty(globalThis, name, descriptor);
			else Reflect.deleteProperty(globalThis, name);
		}
	});
	t.mock.method(globalThis, "setInterval", ((handler: () => void) =>
	{
		callback = handler;
		return 1;
	}) as unknown as typeof setInterval);
	t.mock.method(globalThis, "clearInterval", (() => callback = undefined) as unknown as typeof clearInterval);
	const doc = {
		URL: "https://example.org/screen-health-tests",
		get visibilityState() { return visible ? "visible" : "hidden"; },
		querySelectorAll: () =>
		{
			if (broken) throw new Error("DOM unavailable");
			return anchors.map(text => ({
				closest: () => null, getClientRects: () => [1], getAttribute: () => null, textContent: text
			}));
		},
		defaultView: { getComputedStyle: () => ({ visibility: "visible" }) }
	} as unknown as Document;
	async function settle()
	{
		if (!broken && visible) await featureHash(navigationIdentity(doc));
		await Promise.resolve();
	}
	return {
		payloads, doc,
		setAnchors: (value: string[]) => anchors = value,
		setVisible: (value: boolean) => visible = value,
		setBroken: (value: boolean) => broken = value,
		settle,
		async tick(at: number) { now = at; callback?.(); await settle(); },
		health: () => payloads.filter(x => x.kind === "screen-observer-health"),
		visits: () => payloads.filter(x => x.kind === "screen-visit")
	};
}

test("route-only pages retain actual observer coverage without claiming selected navigation", async t =>
{
	const f = observerFixture(t);
	const stop = observeScreenVisits(f.doc, "route-only", payload => f.payloads.push(payload));
	await f.settle();
	await f.tick(400);
	await f.tick(1000);
	await f.tick(2000);
	assert.equal(f.health().length, 3);
	assert.equal(f.visits().length, 1, "repeated observations are not repeated visits");
	for (const health of f.health())
	{
		assert.equal(health.observerVersion, "screen-observer-v4");
		assert.equal(health.documentVisible, true);
		assert.equal(health.navigationAnchorsAvailable, false);
		assert.equal(health.identityBasis, "route-only");
	}
	stop();
	await f.tick(3000);
	assert.equal(f.health().length, 3, "stopped observers cannot extend coverage");
});

test("temporarily hidden selected navigation keeps health and avoids fabricated exit-return visits", async t =>
{
	const f = observerFixture(t);
	f.setAnchors(["Reports"]);
	const stop = observeScreenVisits(f.doc, "modal-navigation", payload => f.payloads.push(payload));
	await f.settle();
	await f.tick(400);
	f.setAnchors([]);
	await f.tick(1000);
	await f.tick(2000);
	f.setAnchors(["Reports"]);
	await f.tick(3000);
	assert.equal(f.visits().length, 1);
	assert.equal(f.health().length, 4);
	assert.equal(f.health()[1].identityBasis, "retained-navigation");
	assert.equal(f.health()[1].navigationAnchorsAvailable, false);
	assert.equal(f.health()[3].navigationAnchorsAvailable, true);
	stop();
});

test("hidden documents and failed DOM reads do not claim coverage; resumed observers recover", async t =>
{
	const f = observerFixture(t);
	const stop = observeScreenVisits(f.doc, "hidden-document", payload => f.payloads.push(payload));
	await f.settle();
	f.setVisible(false);
	await f.tick(1000);
	await f.tick(5000);
	assert.equal(f.health().length, 1);
	f.setVisible(true);
	f.setBroken(true);
	await f.tick(6000);
	assert.equal(f.health().length, 1);
	f.setBroken(false);
	await f.tick(7000);
	assert.equal(f.health().length, 2);
	stop();
});
