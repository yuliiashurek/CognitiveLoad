import assert from "node:assert/strict";
import test from "node:test";
import { appendCapturedEvent, createPreparedState, SerializedExecutor } from "../src/state";
import type { CapturedBrowserEvent } from "../src/telemetry-model";

const context = {
    sessionId: "11111111-1111-4111-8111-111111111111",
    sessionInterfaceExecutionId: "22222222-2222-4222-8222-222222222222",
    experimentInterfaceId: "33333333-3333-4333-8333-333333333333",
    targetUrl: "https://example.org/demo",
    targetOrigin: "https://example.org"
};

function captured(documentInstanceId: string): CapturedBrowserEvent {
    return {
        documentInstanceId,
        eventType: "click",
        clientTimestamp: { unixTimeMs: 3, timeOriginMs: 1, monotonicOffsetMs: 2 },
        payload: { origin: "https://example.org", pageKey: "p1_safe" }
    };
}

test("producer stream survives navigation while document id and sequence advance", () => {
    let state = createPreparedState(context);
    const producerStreamId = state.producerStreamId;
    const first = appendCapturedEvent(state, captured("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa"), "0.2.0");
    state = first.state;

    // Simulates a service-worker restart by using only the persisted state value.
    const restartedState = structuredClone(state);
    const second = appendCapturedEvent(
        restartedState,
        captured("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb"),
        "0.2.0");

    assert.equal(first.envelope.producerStreamId, producerStreamId);
    assert.equal(second.envelope.producerStreamId, producerStreamId);
    assert.equal(first.envelope.sequenceNumber, 1);
    assert.equal(second.envelope.sequenceNumber, 2);
    assert.notEqual(first.envelope.documentInstanceId, second.envelope.documentInstanceId);
});

test("serialized executor preserves submission order for concurrent event work", async () => {
    const executor = new SerializedExecutor();
    const observed: number[] = [];
    const operations = Array.from({ length: 20 }, (_, index) => executor.run(async () => {
        await Promise.resolve();
        observed.push(index + 1);
        return index + 1;
    }));

    assert.deepEqual(await Promise.all(operations), Array.from({ length: 20 }, (_, index) => index + 1));
    assert.deepEqual(observed, Array.from({ length: 20 }, (_, index) => index + 1));
});
