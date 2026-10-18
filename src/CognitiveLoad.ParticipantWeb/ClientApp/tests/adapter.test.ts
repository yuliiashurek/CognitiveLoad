import assert from "node:assert/strict";
import test from "node:test";
import {
    DOM_FEATURE_COVERAGE,
    DOM_FEATURE_EXTRACTOR_VERSION,
    DOM_FEATURE_SCHEMA_VERSION,
    type BrowserTrackerCallbacks,
    type CapturedBrowserEvent,
    type CapturedDomFeatureSnapshot,
    type DomFeaturesV1
} from "@cognitive-load/browser-tracking-core";
import { HostedTelemetryAdapter, type TrackerFactory } from "../src/hosted-adapter";
import type { BatchAcknowledgement, DomFeatureBatchAcknowledgement, HostedTransport } from "../src/hosted-api";
import type { HostedBrowserItem, HostedDomFeatureSnapshotItem, HostedEpoch, ProducerConnection, SessionCredential, SessionInterface, SessionPlan, TelemetryStreamView } from "../src/hosted-model";
import { MemoryHostedOutbox } from "./memory-outbox";

test("Hosted lifecycle serializes callbacks, retries stable IDs, seals before complete and rejects post-seal capture", async () => {
    const transport = new FakeTransport();
    const outbox = new MemoryHostedOutbox();
    let coreCallbacks: BrowserTrackerCallbacks | undefined;
    let stopped = false;
    const trackerFactory: TrackerFactory = async callbacks => {
        coreCallbacks = callbacks;
        return { start: () => undefined, stop: () => { stopped = true; } };
    };
    const adapter = new HostedTelemetryAdapter(credential, execution, {} as Element, {} as Element,
        outbox, transport, { onStatus: () => undefined, onDomFeatureSnapshot: () => undefined }, trackerFactory);

    await adapter.start();
    await Promise.all([
        coreCallbacks!.onBrowserEvent(captured("click", 1)),
        coreCallbacks!.onBrowserEvent(captured("pointer", 2)),
        coreCallbacks!.onBrowserEvent(captured("scroll", 3)),
        coreCallbacks!.onDomFeatureSnapshot(capturedSnapshot("execution-start", 4))
    ]);
    await adapter.flush();
    assert.equal(transport.failedOnce, true);
    assert.deepEqual(transport.committed.map(item => item.sequenceNumber), [1, 2, 3]);
    assert.equal(new Set(transport.committed.map(item => item.id)).size, 3);
    assert.deepEqual(transport.committedSnapshots.map(item => item.sequenceNumber), [1]);
    assert.equal(JSON.stringify(outbox.state).includes("raw-token"), false);
    assert.equal(await adapter.replayLastBatch(), 3);
    assert.equal(await adapter.replayLastSnapshotBatch(), 1);
    const nextBeforeSeal = adapter.currentState!.nextSequenceNumber;
    await adapter.stopFlushSealAndComplete();
    assert.equal(stopped, true);
    assert.deepEqual(transport.lifecycle.slice(-3), ["request-stop", "seal", "complete"]);
    await adapter.capture(captured("click", 4));
    assert.equal(adapter.currentState!.nextSequenceNumber, nextBeforeSeal);
    assert.equal(adapter.currentState!.sealed, true);
});

test("Hosted reload rotates one stream, reconciles committed rows and continues sequence", async () => {
    const transport = new FakeTransport();
    const outbox = new MemoryHostedOutbox();
    await outbox.initialize(credential.sessionId, execution.executionId);
    await outbox.enqueue(captured("click", 1));
    await outbox.enqueue(captured("pointer", 2));
    await outbox.enqueue(captured("scroll", 3));
    transport.streams = [{ producerStreamId: transport.connection.producerStreamId,
        sessionInterfaceExecutionId: execution.executionId, producerType: "Browser", status: "Active",
        highestAcceptedSequence: 2, highestAcceptedDomSnapshotSequence: 0, domSnapshotsIncomplete: false }];
    transport.failedOnce = true;
    const adapter = new HostedTelemetryAdapter(credential, { ...execution, status: 2 }, {} as Element, {} as Element,
        outbox, transport, { onStatus: () => undefined, onDomFeatureSnapshot: () => undefined },
        async () => ({ start: () => undefined, stop: () => undefined }));
    await adapter.start();
    assert.equal(transport.lifecycle.includes("rotate"), true);
    assert.deepEqual(outbox.items.map(value => value.sequenceNumber), [3]);
    assert.equal(adapter.currentState!.nextSequenceNumber, 4);
    await adapter.stopFlushSealAndComplete();
});

const credential: SessionCredential = { sessionId: "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", token: "session-token" };
const documentId = "11111111-1111-4111-8111-111111111111";
const execution: SessionInterface = { executionId: "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb", name: "Hosted demo",
    deliveryMode: "Hosted", externalStartUrl: null, hostedRunPath: "/run/bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
    hostedTemplateKey: "cognitive-load-demo-v1", status: 1, tasks: [] };

class FakeTransport implements HostedTransport {
    public streams: TelemetryStreamView[] = []; public lifecycle: string[] = []; public committed: HostedBrowserItem[] = []; public failedOnce = false;
    public committedSnapshots: HostedDomFeatureSnapshotItem[] = [];
    public readonly connection: ProducerConnection = { sessionId: credential.sessionId, sessionInterfaceExecutionId: execution.executionId,
        producerStreamId: "cccccccc-cccc-4ccc-8ccc-cccccccccccc", producerType: "Browser", rawToken: "raw-token", expiresAt: "2026-09-09T11:00:00Z" };
    public async getPlan(): Promise<SessionPlan> { return { sessionId: credential.sessionId, gazeTrackingPolicy: "Disabled", status: 2, interfaces: [execution] }; }
    public async listStreams(): Promise<TelemetryStreamView[]> { return this.streams; }
    public async registerStream(): Promise<ProducerConnection> { this.lifecycle.push("register"); return this.connection; }
    public async rotateStream(): Promise<ProducerConnection> { this.lifecycle.push("rotate"); return this.connection; }
    public async startExecution(): Promise<SessionPlan> { this.lifecycle.push("start"); return this.getPlan(); }
    public async transitionTask(): Promise<SessionPlan> { return this.getPlan(); }
    public async requestStop(): Promise<void> { this.lifecycle.push("request-stop"); }
    public async registerEpoch(_connection: ProducerConnection, _epoch: HostedEpoch): Promise<void> { }
    public async sendBrowserBatch(_connection: ProducerConnection, items: readonly HostedBrowserItem[]): Promise<BatchAcknowledgement> {
        if (!this.failedOnce) { this.failedOnce = true; throw new Error("synthetic failure"); }
        const duplicateCount = items.filter(item => this.committed.some(old => old.id === item.id)).length;
        this.committed.push(...items.filter(item => !this.committed.some(old => old.id === item.id)));
        return { acceptedCount: items.length - duplicateCount, duplicateCount,
            highestAcceptedSequence: Math.max(...items.map(item => item.sequenceNumber)), directive: "continue" };
    }
    public async sendDomFeatureBatch(
        _connection: ProducerConnection,
        items: readonly HostedDomFeatureSnapshotItem[]): Promise<DomFeatureBatchAcknowledgement> {
        const duplicateCount = items.filter(item => this.committedSnapshots.some(old => old.id === item.id)).length;
        this.committedSnapshots.push(...items.filter(item => !this.committedSnapshots.some(old => old.id === item.id)));
        return {
            acceptedCount: items.length - duplicateCount,
            duplicateCount,
            highestAcceptedSnapshotSequence: Math.max(...items.map(item => item.sequenceNumber)),
            directive: "continue"
        };
    }
    public async seal(): Promise<void> { this.lifecycle.push("seal"); }
    public async completeExecution(): Promise<SessionPlan> { assert.equal(this.lifecycle.at(-1), "seal"); this.lifecycle.push("complete"); return this.getPlan(); }
    public async completeSession(): Promise<SessionPlan> { this.lifecycle.push("complete-session"); return this.getPlan(); }
}

const emptyFeatures = Object.fromEntries([
    "totalDomNodes", "visibleDomNodes", "maxDomDepth", "meanDomDepth", "buttonsCount",
    "linksCount", "inputsCount", "selectsCount", "textareasCount", "formsCount", "imagesCount",
    "interactiveElementsCount", "headingsCount", "listsCount", "tablesCount", "dialogsCount",
    "navigationLandmarksCount", "semanticLandmarksCount", "visibleTextBlocksCount", "viewportWidth",
    "viewportHeight", "documentWidth", "documentHeight", "scrollablePageRatio",
    "interactiveElementsPerViewport", "interactiveDensity", "iframeElementsCount", "shadowHostCount"
].map(key => [key, 0])) as unknown as DomFeaturesV1;

function capturedSnapshot(
    trigger: CapturedDomFeatureSnapshot["trigger"],
    offset: number): CapturedDomFeatureSnapshot {
    return {
        documentInstanceId: documentId,
        clientTimestamp: { unixTimeMs: 1_750_000_000_000 + offset, timeOriginMs: 1_750_000_000_000, monotonicOffsetMs: offset },
        origin: "https://localhost:7016",
        pageKey: "p1_abcdefghijklmnopqrstuv",
        trigger,
        schemaVersion: DOM_FEATURE_SCHEMA_VERSION,
        extractorVersion: DOM_FEATURE_EXTRACTOR_VERSION,
        devicePixelRatio: 1,
        extractionDurationMs: 2,
        coverage: DOM_FEATURE_COVERAGE,
        features: emptyFeatures
    };
}

function captured(eventType: "click" | "pointer" | "scroll", offset: number): CapturedBrowserEvent {
    return { documentInstanceId: documentId, eventType,
        clientTimestamp: { unixTimeMs: 1_750_000_000_000 + offset, timeOriginMs: 1_750_000_000_000, monotonicOffsetMs: offset },
        payload: { origin: "https://localhost:7016", pageKey: "p1_abcdefghijklmnopqrstuv", clientX: offset, clientY: offset } };
}
