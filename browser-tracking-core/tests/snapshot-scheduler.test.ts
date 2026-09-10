import assert from "node:assert/strict";
import test from "node:test";
import { selectHigherPriorityTrigger, SnapshotScheduler } from "../src/snapshot-scheduler";

Object.defineProperty(globalThis, "window", { value: globalThis, configurable: true });

test("snapshot trigger priorities remain unchanged", () => {
    assert.equal(selectHigherPriorityTrigger("dom-mutation", "viewport-change"), "viewport-change");
    assert.equal(selectHigherPriorityTrigger("execution-start", "document-ready"), "execution-start");
    assert.equal(selectHigherPriorityTrigger("dom-mutation", "spa-navigation"), "spa-navigation");
});

test("snapshot scheduler debounces but maximum wait cannot be postponed", async () => {
    const captures: Array<{ trigger: string; forced: boolean; whileScheduling: boolean }> = [];
    let scheduling = true;
    const scheduler = new SnapshotScheduler(
        (trigger, forced) => captures.push({ trigger, forced, whileScheduling: scheduling }),
        30,
        80);
    scheduler.schedule("dom-mutation", false);
    const interval = setInterval(() => scheduler.schedule("dom-mutation", false), 10);
    await new Promise(resolve => setTimeout(resolve, 140));
    clearInterval(interval);
    scheduling = false;
    scheduler.clear();
    assert.equal(captures.length, 1);
    assert.equal(captures[0].trigger, "dom-mutation");
    assert.equal(captures[0].whileScheduling, true);
});
