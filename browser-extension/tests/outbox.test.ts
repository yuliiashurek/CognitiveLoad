import assert from "node:assert/strict";
import test from "node:test";
import { acknowledge, emptyOutbox, enqueue, retryDelay } from "../src/outbox";
import { appendCapturedEvent, createPreparedState } from "../src/state";

const state = createPreparedState({ sessionId: crypto.randomUUID(), sessionInterfaceExecutionId: crypto.randomUUID(),
    experimentInterfaceId: crypto.randomUUID(), targetUrl: "https://example.org", targetOrigin: "https://example.org" });
function event(sequence: number) {
    return { ...appendCapturedEvent(state, { documentInstanceId: "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", eventType: "pointer",
        clientTimestamp: { unixTimeMs: 1700000000000 + sequence, timeOriginMs: 1700000000000, monotonicOffsetMs: sequence },
        payload: { origin: "https://example.org", pageKey: "p1_abcdefghijklmnopqrstuv" } }, "0.3.0").envelope, sequenceNumber: sequence };
}
test("restart and acknowledgement retain newer events and immutable document clock anchor", () => {
    let box = enqueue(emptyOutbox(), event(1));
    const batch = structuredClone(box.items);
    const epochs = structuredClone(box.epochs);
    box = enqueue(structuredClone(box), event(2));
    box = acknowledge(box, batch, 1);
    assert.deepEqual(box.items.map(x => x.sequenceNumber), [2]);
    box = acknowledge(box, box.items, 2);
    box = enqueue(box, event(3));
    assert.deepEqual(box.epochs, epochs);
});
test("bounded queue records drops without evicting unacknowledged rows", () => {
    let box = enqueue(emptyOutbox(), event(1));
    box.items = Array.from({ length: 2000 }, () => box.items[0]);
    const before = structuredClone(box.items);
    box = enqueue(box, event(2001));
    assert.equal(box.dropped, 1);
    assert.deepEqual(box.items, before);
});
test("retry uses capped exponential jitter", () => {
    assert.equal(retryDelay(0, 0.5), 1000);
    assert.equal(retryDelay(99, 0.5), 30000);
});
