"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
const node_assert_1 = require("node:assert");
const node_test_1 = require("node:test");
const node_crypto_1 = require("node:crypto");
const automatic_result_1 = require("../src/automatic-result");
const screen_visits_1 = require("../src/screen-visits");
(0, node_test_1.test)("stable A-B-A records return; repeated checks and transient render states do not", () => {
    const v = new screen_visits_1.StableVisits();
    node_assert_1.strict.equal(v.observe("A", 0), null);
    node_assert_1.strict.equal(v.observe("A", 400), "A");
    node_assert_1.strict.equal(v.observe("A", 800), null);
    node_assert_1.strict.equal(v.observe("spinner", 900), null);
    node_assert_1.strict.equal(v.observe("B", 1000), null);
    node_assert_1.strict.equal(v.observe("B", 1400), "B");
    node_assert_1.strict.equal(v.observe("A", 1600), null);
    node_assert_1.strict.equal(v.observe("A", 2000), "A");
});
(0, node_test_1.test)("reload of the same task and screen is not a new visit", () => {
    const v = new screen_visits_1.StableVisits("A");
    v.observe("A", 0);
    node_assert_1.strict.equal(v.observe("A", 500), null);
    v.observe("B", 600);
    node_assert_1.strict.equal(v.observe("B", 1000), "B");
});
function observerFixture(t) {
    let now = 0, callback, visible = true, anchors = [], broken = false;
    const payloads = [];
    const saved = new Map();
    for (const [name, value] of Object.entries({
        performance: { now: () => now },
        sessionStorage: { getItem: () => null, setItem: () => undefined },
        crypto: node_crypto_1.webcrypto
    })) {
        saved.set(name, Object.getOwnPropertyDescriptor(globalThis, name));
        Object.defineProperty(globalThis, name, { configurable: true, value });
    }
    t.after(() => {
        for (const [name, descriptor] of saved) {
            if (descriptor)
                Object.defineProperty(globalThis, name, descriptor);
            else
                Reflect.deleteProperty(globalThis, name);
        }
    });
    t.mock.method(globalThis, "setInterval", ((handler) => {
        callback = handler;
        return 1;
    }));
    t.mock.method(globalThis, "clearInterval", (() => callback = undefined));
    const doc = {
        URL: "https://example.org/screen-health-tests",
        get visibilityState() { return visible ? "visible" : "hidden"; },
        querySelectorAll: () => {
            if (broken)
                throw new Error("DOM unavailable");
            return anchors.map(text => ({
                closest: () => null, getClientRects: () => [1], getAttribute: () => null, textContent: text
            }));
        },
        defaultView: { getComputedStyle: () => ({ visibility: "visible" }) }
    };
    async function settle() {
        if (!broken && visible)
            await (0, automatic_result_1.featureHash)((0, screen_visits_1.navigationIdentity)(doc));
        await Promise.resolve();
    }
    return {
        payloads, doc,
        setAnchors: (value) => anchors = value,
        setVisible: (value) => visible = value,
        setBroken: (value) => broken = value,
        settle,
        async tick(at) { now = at; callback?.(); await settle(); },
        health: () => payloads.filter(x => x.kind === "screen-observer-health"),
        visits: () => payloads.filter(x => x.kind === "screen-visit")
    };
}
(0, node_test_1.test)("route-only pages retain actual observer coverage without claiming selected navigation", async (t) => {
    const f = observerFixture(t);
    const stop = (0, screen_visits_1.observeScreenVisits)(f.doc, "route-only", payload => f.payloads.push(payload));
    await f.settle();
    await f.tick(400);
    await f.tick(1000);
    await f.tick(2000);
    node_assert_1.strict.equal(f.health().length, 3);
    node_assert_1.strict.equal(f.visits().length, 1, "repeated observations are not repeated visits");
    for (const health of f.health()) {
        node_assert_1.strict.equal(health.observerVersion, "screen-observer-v4");
        node_assert_1.strict.equal(health.documentVisible, true);
        node_assert_1.strict.equal(health.navigationAnchorsAvailable, false);
        node_assert_1.strict.equal(health.identityBasis, "route-only");
    }
    stop();
    await f.tick(3000);
    node_assert_1.strict.equal(f.health().length, 3, "stopped observers cannot extend coverage");
});
(0, node_test_1.test)("temporarily hidden selected navigation keeps health and avoids fabricated exit-return visits", async (t) => {
    const f = observerFixture(t);
    f.setAnchors(["Reports"]);
    const stop = (0, screen_visits_1.observeScreenVisits)(f.doc, "modal-navigation", payload => f.payloads.push(payload));
    await f.settle();
    await f.tick(400);
    f.setAnchors([]);
    await f.tick(1000);
    await f.tick(2000);
    f.setAnchors(["Reports"]);
    await f.tick(3000);
    node_assert_1.strict.equal(f.visits().length, 1);
    node_assert_1.strict.equal(f.health().length, 4);
    node_assert_1.strict.equal(f.health()[1].identityBasis, "retained-navigation");
    node_assert_1.strict.equal(f.health()[1].navigationAnchorsAvailable, false);
    node_assert_1.strict.equal(f.health()[3].navigationAnchorsAvailable, true);
    stop();
});
(0, node_test_1.test)("hidden documents and failed DOM reads do not claim coverage; resumed observers recover", async (t) => {
    const f = observerFixture(t);
    const stop = (0, screen_visits_1.observeScreenVisits)(f.doc, "hidden-document", payload => f.payloads.push(payload));
    await f.settle();
    f.setVisible(false);
    await f.tick(1000);
    await f.tick(5000);
    node_assert_1.strict.equal(f.health().length, 1);
    f.setVisible(true);
    f.setBroken(true);
    await f.tick(6000);
    node_assert_1.strict.equal(f.health().length, 1);
    f.setBroken(false);
    await f.tick(7000);
    node_assert_1.strict.equal(f.health().length, 2);
    stop();
});
