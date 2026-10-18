import assert from "node:assert/strict";
import test from "node:test";
import { appendCapturedEvent, appendDomFeatureSnapshot, createPreparedState, SerializedExecutor } from "../src/state";
import { DOM_FEATURE_COVERAGE } from "@cognitive-load/browser-tracking-core";
import { DOM_FEATURE_EXTRACTOR_VERSION, DOM_FEATURE_SCHEMA_VERSION, type DomFeaturesV1 } from "../src/dom-feature-model";
import type { CapturedBrowserEvent } from "../src/telemetry-model";

const context = {
    sessionId: "11111111-1111-4111-8111-111111111111",
    sessionInterfaceExecutionId: "22222222-2222-4222-8222-222222222222",
    sessionTaskExecutionId: "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
    experimentId: "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
    experimentInterfaceId: "33333333-3333-4333-8333-333333333333",
    experimentTaskId: "cccccccc-cccc-4ccc-8ccc-cccccccccccc",
    conditionVariant: null,
    trackingMode: "participant" as const,
    completionRule: { type: "Manual" as const, configuration: {} },
    significantActions: [], errorDefinitions: [],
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
    assert.equal(first.envelope.sessionTaskExecutionId, context.sessionTaskExecutionId);
    assert.equal(second.envelope.sessionTaskExecutionId, context.sessionTaskExecutionId);
    assert.equal(first.envelope.sequenceNumber, 1);
    assert.equal(second.envelope.sequenceNumber, 2);
    assert.notEqual(first.envelope.documentInstanceId, second.envelope.documentInstanceId);
});

test("task step progress survives a new document for the same task execution", () => {
    const state = createPreparedState(context);
    state.taskStepProgress = {
        sessionTaskExecutionId: context.sessionTaskExecutionId,
        currentStepIndex: 1,
        currentPathIndex: 2
    };

    const restored = createPreparedState({ ...context }, structuredClone(state));

    assert.deepEqual(restored.taskStepProgress, state.taskStepProgress);
    assert.equal(restored.producerStreamId, state.producerStreamId);
});

test("task step progress is reset when the active task execution changes", () => {
    const state = createPreparedState(context);
    state.taskStepProgress = {
        sessionTaskExecutionId: context.sessionTaskExecutionId,
        currentStepIndex: 1,
        currentPathIndex: 1
    };

    const nextTask = createPreparedState({
        ...context,
        sessionTaskExecutionId: "dddddddd-dddd-4ddd-8ddd-dddddddddddd"
    }, state);

    assert.equal(nextTask.taskStepProgress, undefined);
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

test("DOM snapshot sequence is independent from raw browser telemetry sequence", () => {
    let state = createPreparedState(context);
    const rawNext = state.nextSequenceNumber;
    const numericFeatures = Object.fromEntries([
        "totalDomNodes", "visibleDomNodes", "maxDomDepth", "meanDomDepth", "buttonsCount",
        "linksCount", "inputsCount", "selectsCount", "textareasCount", "formsCount", "imagesCount",
        "interactiveElementsCount", "headingsCount", "listsCount", "tablesCount", "dialogsCount",
        "navigationLandmarksCount", "semanticLandmarksCount", "visibleTextBlocksCount", "viewportWidth",
        "viewportHeight", "documentWidth", "documentHeight", "scrollablePageRatio",
        "interactiveElementsPerViewport", "interactiveDensity", "iframeElementsCount", "shadowHostCount"
    ].map(key => [key, 0])) as unknown as DomFeaturesV1;
    state = appendDomFeatureSnapshot(state, {
        documentInstanceId: "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
        clientTimestamp: { unixTimeMs: 3, timeOriginMs: 1, monotonicOffsetMs: 2 },
        origin: "https://example.org", pageKey: "p1_safe", trigger: "execution-start",
        schemaVersion: DOM_FEATURE_SCHEMA_VERSION, extractorVersion: DOM_FEATURE_EXTRACTOR_VERSION,
        devicePixelRatio: 1, extractionDurationMs: 2, coverage: DOM_FEATURE_COVERAGE,
        features: numericFeatures
    });
    assert.equal(state.domFeatureSnapshots[0].snapshotSequenceNumber, 1);
    assert.equal(state.nextDomFeatureSnapshotSequence, 2);
    assert.equal(state.nextSequenceNumber, rawNext);
});

test("DOM snapshot storage is bounded while its sequence remains monotonic", () => {
    let state = createPreparedState(context);
    const numericFeatures = Object.fromEntries([
        "totalDomNodes", "visibleDomNodes", "maxDomDepth", "meanDomDepth", "buttonsCount",
        "linksCount", "inputsCount", "selectsCount", "textareasCount", "formsCount", "imagesCount",
        "interactiveElementsCount", "headingsCount", "listsCount", "tablesCount", "dialogsCount",
        "navigationLandmarksCount", "semanticLandmarksCount", "visibleTextBlocksCount", "viewportWidth",
        "viewportHeight", "documentWidth", "documentHeight", "scrollablePageRatio",
        "interactiveElementsPerViewport", "interactiveDensity", "iframeElementsCount", "shadowHostCount"
    ].map(key => [key, 0])) as unknown as DomFeaturesV1;
    for (let index = 0; index < 105; index++) {
        state = appendDomFeatureSnapshot(state, {
            documentInstanceId: "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
            clientTimestamp: { unixTimeMs: index, timeOriginMs: 0, monotonicOffsetMs: index },
            origin: "https://example.org", pageKey: "p1_abcdefghijklmnopqrstuv", trigger: "dom-mutation",
            schemaVersion: DOM_FEATURE_SCHEMA_VERSION, extractorVersion: DOM_FEATURE_EXTRACTOR_VERSION,
            devicePixelRatio: 1, extractionDurationMs: 1, coverage: DOM_FEATURE_COVERAGE,
            features: numericFeatures
        });
    }
    assert.equal(state.domFeatureSnapshots.length, 100);
    assert.equal(state.domFeatureSnapshots[0].snapshotSequenceNumber, 6);
    assert.equal(state.domFeatureSnapshots.at(-1)?.snapshotSequenceNumber, 105);
    assert.equal(state.nextDomFeatureSnapshotSequence, 106);
    assert.equal(state.domFeatureSnapshotsDropped, 5);
});
