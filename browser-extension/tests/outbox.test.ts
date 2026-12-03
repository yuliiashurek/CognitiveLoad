import assert from "node:assert/strict";
import test from "node:test";
import { acknowledge, acknowledgeDomFeatureSnapshots, emptyOutbox, enqueue, enqueueDomFeatureSnapshot, reconcileOutbox, retryDelay, post, WEB_GATEWAY_ORIGIN, isRetryableSealError, TransportError } from "../src/outbox";
import { DOM_FEATURE_COVERAGE, DOM_FEATURE_EXTRACTOR_VERSION, DOM_FEATURE_SCHEMA_VERSION, type DomFeaturesV1 } from "@cognitive-load/browser-tracking-core";
import type { DomFeatureSnapshot } from "../src/dom-feature-model";
import { appendCapturedEvent, createPreparedState } from "../src/state";

test("seal races remain retryable while authorization and invalid batches remain terminal", () =>
{
	assert.equal(isRetryableSealError(new TransportError(409, "Stop and flush all batches before sealing.").message), true);
	assert.equal(isRetryableSealError(new TransportError(409, "Stop and flush all DOM feature snapshots before sealing.").message), true);
	assert.equal(isRetryableSealError(new TransportError(403, "Stop and flush all batches before sealing.").message), false);
	assert.equal(isRetryableSealError(new TransportError(409, "Invalid browser batch.").message), false);
	assert.equal(isRetryableSealError(undefined), false);
});

const state = createPreparedState({
	sessionId: crypto.randomUUID(),
	sessionInterfaceExecutionId: crypto.randomUUID(),
	sessionTaskExecutionId: crypto.randomUUID(),
	experimentId: crypto.randomUUID(),
	experimentInterfaceId: crypto.randomUUID(),
	experimentTaskId: crypto.randomUUID(),
	conditionVariant: null,
	trackingMode: "participant",
	completionRule: {
		type: "Manual",
		configuration: {}
	},
	significantActions: [],
	errorDefinitions: [],
	targetUrl: "https://example.org",
	targetOrigin: "https://example.org"
});

test("producer sends scoped telemetry to the public web gateway and disallows redirects", async () =>
{
	const originalFetch = globalThis.fetch;
	let address = "";
	let options: RequestInit | undefined;
	globalThis.fetch = async (input, init) =>
	{
		address = String(input);
		options = init;
		return new Response(JSON.stringify({ acceptedCount: 1 }), { status: 200 });
	};
	try
	{
		const stream = crypto.randomUUID();
		await post({
			sessionId: crypto.randomUUID(),
			sessionInterfaceExecutionId: crypto.randomUUID(),
			producerStreamId: stream,
			producerType: "Browser",
			rawToken: "test-scoped-token",
			expiresAt: new Date().toISOString()
		}, "browser-batches", { items: [] });
		assert.equal(address, `${WEB_GATEWAY_ORIGIN}/api/telemetry/streams/${stream}/browser-batches`);
		assert.equal(new URL(address).port, "7016");
		assert.equal(options?.redirect, "error");
		assert.equal(options?.credentials, "omit");
		assert.equal((options?.headers as Record<string, string>).Authorization, "Bearer test-scoped-token");
	}
	finally
	{
		globalThis.fetch = originalFetch;
	}
});
test("transport rejection includes the server validation reason", async () =>
{
	const originalFetch = globalThis.fetch;
	globalThis.fetch = async () => new Response(JSON.stringify({ detail: "Invalid numeric browser payload field 'normalizedX' (Null)." }), { status: 400 });
	try
	{
		await assert.rejects(post({
			sessionId: crypto.randomUUID(),
			sessionInterfaceExecutionId: crypto.randomUUID(),
			producerStreamId: crypto.randomUUID(),
			producerType: "Browser",
			rawToken: "test",
			expiresAt: ""
		}, "browser-batches", { items: [] }), /Telemetry HTTP 400 Invalid numeric browser payload field 'normalizedX'/);
	}
	finally
	{
		globalThis.fetch = originalFetch;
	}
});

function event(sequence: number)
{
	return {
		...appendCapturedEvent(state, {
			documentInstanceId: "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
			eventType: "pointer",
			clientTimestamp: {
				unixTimeMs: 1700000000000 + sequence,
				timeOriginMs: 1700000000000,
				monotonicOffsetMs: sequence
			},
			payload: {
				origin: "https://example.org",
				pageKey: "p1_abcdefghijklmnopqrstuv"
			}
		}, "0.3.0").envelope,
		sequenceNumber: sequence
	};
}
test("restart and acknowledgement retain newer events and immutable document clock anchor", () =>
{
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
test("bounded queue records drops without evicting unacknowledged rows", () =>
{
	let box = enqueue(emptyOutbox(), event(1));
	box.items = Array.from({ length: 2000 }, () => box.items[0]);
	const before = structuredClone(box.items);
	box = enqueue(box, event(2001));
	assert.equal(box.dropped, 1);
	assert.deepEqual(box.items, before);
});
test("retry uses capped exponential jitter", () =>
{
	assert.equal(retryDelay(0, 0.5), 1000);
	assert.equal(retryDelay(99, 0.5), 30000);
});

test("DOM snapshot outbox retries stable identity, acknowledges separately and reconciles its own watermark", () =>
{
	let box = enqueueDomFeatureSnapshot(emptyOutbox(), snapshot(1), "a".repeat(64));
	box = enqueueDomFeatureSnapshot(box, snapshot(2), "b".repeat(64));
	const batch = structuredClone(box.snapshots);
	assert.deepEqual(batch.map(item => item.sequenceNumber), [1, 2]);
	assert.deepEqual(batch.map(item => item.id), box.snapshots.map(item => item.id));
	box = acknowledgeDomFeatureSnapshots(box, [batch[0]], 1);
	assert.deepEqual(box.snapshots.map(item => item.sequenceNumber), [2]);
	assert.equal(box.highestSnapshotCommitted, 1);
	assert.equal(box.highestCommitted, 0);
	box = reconcileOutbox(box, 0, 2);
	assert.equal(box.snapshots.length, 0);
	assert.equal(box.highestSnapshotCommitted, 2);
});

const features = Object.fromEntries([
	"totalDomNodes", "visibleDomNodes", "maxDomDepth", "meanDomDepth", "buttonsCount",
	"linksCount", "inputsCount", "selectsCount", "textareasCount", "formsCount", "imagesCount",
	"interactiveElementsCount", "headingsCount", "listsCount", "tablesCount", "dialogsCount",
	"navigationLandmarksCount", "semanticLandmarksCount", "visibleTextBlocksCount", "viewportWidth",
	"viewportHeight", "documentWidth", "documentHeight", "scrollablePageRatio",
	"interactiveElementsPerViewport", "interactiveDensity", "iframeElementsCount", "shadowHostCount"
].map(key => [key, 0])) as unknown as DomFeaturesV1;

function snapshot(sequence: number): DomFeatureSnapshot
{
	return {
		snapshotId: crypto.randomUUID(),
		snapshotSequenceNumber: sequence,
		sessionId: state.context.sessionId,
		sessionInterfaceExecutionId: state.context.sessionInterfaceExecutionId,
		sessionTaskExecutionId: state.context.sessionTaskExecutionId,
		producerStreamId: state.producerStreamId,
		documentInstanceId: "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
		clientTimestamp: {
			unixTimeMs: 1_700_000_000_000 + sequence,
			timeOriginMs: 1_700_000_000_000,
			monotonicOffsetMs: sequence
		},
		origin: "https://example.org",
		pageKey: "p1_abcdefghijklmnopqrstuv",
		trigger: "dom-mutation",
		schemaVersion: DOM_FEATURE_SCHEMA_VERSION,
		extractorVersion: DOM_FEATURE_EXTRACTOR_VERSION,
		devicePixelRatio: 1,
		extractionDurationMs: 2,
		coverage: DOM_FEATURE_COVERAGE,
		features
	};
}
