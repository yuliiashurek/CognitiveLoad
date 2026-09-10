import assert from "node:assert/strict";
import test from "node:test";
import { isBrowserSessionContext, negotiateProtocolVersion, parseExternalRequest, PROTOCOL_VERSION } from "../src/protocol";

const validContext = {
    sessionId: "11111111-1111-4111-8111-111111111111",
    sessionInterfaceExecutionId: "22222222-2222-4222-8222-222222222222",
    experimentInterfaceId: "33333333-3333-4333-8333-333333333333",
    targetUrl: "https://example.org/demo?ignored=true#fragment",
    targetOrigin: "https://example.org"
};

test("negotiates only the supported protocol version", () => {
    assert.equal(negotiateProtocolVersion([1, 2]), 2);
    assert.equal(negotiateProtocolVersion([1, 3]), null);
});

test("accepts a valid HTTPS session context", () => {
    assert.equal(isBrowserSessionContext(validContext), true);
    assert.notEqual(parseExternalRequest({
        type: "PREPARE_SESSION_CONTEXT",
        requestId: "44444444-4444-4444-8444-444444444444",
        protocolVersion: 2,
        context: validContext
    }), null);
});

test("rejects malformed messages and unsafe targets", () => {
    assert.equal(parseExternalRequest({ type: "GET_STATE", requestId: "not-a-uuid", protocolVersion: 1 }), null);
    assert.equal(isBrowserSessionContext({ ...validContext, targetUrl: "http://example.org/demo", targetOrigin: "http://example.org" }), false);
    assert.equal(isBrowserSessionContext({ ...validContext, targetOrigin: "https://other.example" }), false);
});

test("accepts a bounded server watermark when reconnecting a producer", () => {
    const connection = { sessionId: validContext.sessionId, sessionInterfaceExecutionId: validContext.sessionInterfaceExecutionId,
        producerStreamId: "55555555-5555-4555-8555-555555555555", producerType: "Browser", rawToken: "a".repeat(43), expiresAt: new Date().toISOString() };
    assert.notEqual(parseExternalRequest({ type: "CONNECT_PRODUCER", requestId: "66666666-6666-4666-8666-666666666666",
        protocolVersion: 2, connection, highestAcceptedSequence: 42, highestAcceptedDomSnapshotSequence: 7 }), null);
    assert.equal(parseExternalRequest({ type: "CONNECT_PRODUCER", requestId: "66666666-6666-4666-8666-666666666666",
        protocolVersion: 2, connection, highestAcceptedSequence: -1 }), null);
    assert.equal(parseExternalRequest({ type: "CONNECT_PRODUCER", requestId: "66666666-6666-4666-8666-666666666666",
        protocolVersion: 2, connection, highestAcceptedSequence: 1, highestAcceptedDomSnapshotSequence: -1 }), null);
});

test("accepts only a non-negative DOM snapshot watermark", () => {
    const base = {
        type: "GET_DOM_FEATURE_SNAPSHOTS",
        requestId: "11111111-1111-4111-8111-111111111111",
        protocolVersion: PROTOCOL_VERSION
    };
    assert.ok(parseExternalRequest({ ...base, afterSnapshotSequenceNumber: 12 }));
    assert.equal(parseExternalRequest({ ...base, afterSnapshotSequenceNumber: -1 }), null);
    assert.equal(parseExternalRequest({ ...base, afterSnapshotSequenceNumber: 1.5 }), null);
});
