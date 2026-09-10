import type { CapturedBrowserEvent, CapturedDomFeatureSnapshot } from "@cognitive-load/browser-tracking-core";
import type { HostedOutboxStore } from "../src/hosted-indexeddb";
import type { HostedBrowserItem, HostedDomFeatureSnapshotItem, HostedEpoch, HostedOutboxMetadata } from "../src/hosted-model";

export class MemoryHostedOutbox implements HostedOutboxStore {
    public state: HostedOutboxMetadata | undefined;
    public items: HostedBrowserItem[] = [];
    public snapshots: HostedDomFeatureSnapshotItem[] = [];
    public epochs = new Map<string, HostedEpoch>();

    public async initialize(sessionId: string, executionId: string): Promise<HostedOutboxMetadata> {
        this.state ??= {
            version: 3, sessionId, executionId, producerStreamId: "cccccccc-cccc-4ccc-8ccc-cccccccccccc",
            nextSequenceNumber: 1, highestCommitted: 0, queuedCount: 0, queuedBytes: 0,
            nextSnapshotSequenceNumber: 1, highestSnapshotCommitted: 0,
            dropped: 0, queuedSnapshotCount: 0, queuedSnapshotBytes: 0, droppedSnapshots: 0,
            stopping: false, sealed: false, failures: 0, retryAt: 0, lastBatch: [], lastSnapshotBatch: []
        };
        return this.state!;
    }
    public async adoptStream(producerStreamId: string): Promise<HostedOutboxMetadata> {
        if (!this.state) throw new Error("not initialized");
        if (this.state.producerStreamId !== producerStreamId && this.items.length) throw new Error("stream conflict");
        return this.state = { ...this.state, producerStreamId };
    }
    public async reconcile(serverHighest: number, serverSnapshotHighest: number): Promise<HostedOutboxMetadata> {
        if (!this.state) throw new Error("not initialized");
        this.items = this.items.filter(item => item.sequenceNumber > serverHighest);
        const max = this.items.reduce((value, item) => Math.max(value, item.sequenceNumber), 0);
        this.snapshots = this.snapshots.filter(item => item.sequenceNumber > serverSnapshotHighest);
        const snapshotMax = this.snapshots.reduce((value, item) => Math.max(value, item.sequenceNumber), 0);
        return this.state = { ...this.state, highestCommitted: serverHighest,
            nextSequenceNumber: Math.max(this.state.nextSequenceNumber, serverHighest + 1, max + 1),
            highestSnapshotCommitted: serverSnapshotHighest,
            nextSnapshotSequenceNumber: Math.max(this.state.nextSnapshotSequenceNumber, serverSnapshotHighest + 1, snapshotMax + 1),
            queuedCount: this.items.length, queuedSnapshotCount: this.snapshots.length, failures: 0, retryAt: 0 };
    }
    public async enqueue(captured: CapturedBrowserEvent): Promise<HostedOutboxMetadata> {
        if (!this.state) throw new Error("not initialized");
        if (this.state.stopping || this.state.sealed) return this.state;
        const item: HostedBrowserItem = {
            id: crypto.randomUUID(), sequenceNumber: this.state.nextSequenceNumber,
            clockEpochId: captured.documentInstanceId, documentInstanceId: captured.documentInstanceId,
            clientWallClockAt: new Date(captured.clientTimestamp.unixTimeMs).toISOString(),
            clientMonotonicMicroseconds: Math.round(captured.clientTimestamp.monotonicOffsetMs * 1000),
            eventType: captured.eventType, schemaVersion: 1, payload: captured.payload
        };
        this.items.push(item);
        this.epochs.set(item.clockEpochId, { id: item.clockEpochId, kind: "document",
            clientWallClockAt: item.clientWallClockAt, clientMonotonicMicroseconds: item.clientMonotonicMicroseconds,
            timeOriginUnixMs: captured.clientTimestamp.timeOriginMs });
        return this.state = { ...this.state, nextSequenceNumber: this.state.nextSequenceNumber + 1,
            queuedCount: this.items.length };
    }
    public async getBatch(limit: number): Promise<HostedBrowserItem[]> { return this.items.slice(0, limit); }
    public async getEpoch(id: string): Promise<HostedEpoch | undefined> { return this.epochs.get(id); }
    public async acknowledge(batch: readonly HostedBrowserItem[], highest: number): Promise<HostedOutboxMetadata> {
        if (!this.state) throw new Error("not initialized");
        const ids = new Set(batch.map(item => item.id));
        this.items = this.items.filter(item => !ids.has(item.id));
        return this.state = { ...this.state, queuedCount: this.items.length,
            highestCommitted: highest, failures: 0, retryAt: 0, lastBatch: [...batch] };
    }
    public async enqueueSnapshot(
        captured: CapturedDomFeatureSnapshot,
        fingerprint: string): Promise<HostedOutboxMetadata> {
        if (!this.state) throw new Error("not initialized");
        if (this.state.stopping || this.state.sealed) return this.state;
        const item: HostedDomFeatureSnapshotItem = {
            id: crypto.randomUUID(),
            sequenceNumber: this.state.nextSnapshotSequenceNumber,
            clockEpochId: captured.documentInstanceId,
            documentInstanceId: captured.documentInstanceId,
            clientWallClockAt: new Date(captured.clientTimestamp.unixTimeMs).toISOString(),
            clientMonotonicMicroseconds: Math.round(captured.clientTimestamp.monotonicOffsetMs * 1000),
            origin: captured.origin,
            pageKey: captured.pageKey,
            trigger: captured.trigger,
            schemaVersion: captured.schemaVersion,
            extractorVersion: captured.extractorVersion,
            fingerprint,
            devicePixelRatio: captured.devicePixelRatio,
            extractionDurationMs: captured.extractionDurationMs,
            coverage: captured.coverage,
            features: captured.features
        };
        this.snapshots.push(item);
        this.epochs.set(item.clockEpochId, { id: item.clockEpochId, kind: "document",
            clientWallClockAt: item.clientWallClockAt, clientMonotonicMicroseconds: item.clientMonotonicMicroseconds,
            timeOriginUnixMs: captured.clientTimestamp.timeOriginMs });
        return this.state = {
            ...this.state,
            nextSnapshotSequenceNumber: this.state.nextSnapshotSequenceNumber + 1,
            queuedSnapshotCount: this.snapshots.length
        };
    }
    public async getSnapshotBatch(limit: number): Promise<HostedDomFeatureSnapshotItem[]> {
        return this.snapshots.slice(0, limit);
    }
    public async acknowledgeSnapshots(
        batch: readonly HostedDomFeatureSnapshotItem[],
        highest: number): Promise<HostedOutboxMetadata> {
        if (!this.state) throw new Error("not initialized");
        const ids = new Set(batch.map(item => item.id));
        this.snapshots = this.snapshots.filter(item => !ids.has(item.id));
        return this.state = {
            ...this.state,
            queuedSnapshotCount: this.snapshots.length,
            highestSnapshotCommitted: highest,
            lastSnapshotBatch: [...batch],
            failures: 0,
            retryAt: 0
        };
    }
    public async setStopping(): Promise<HostedOutboxMetadata> {
        if (!this.state) throw new Error("not initialized"); return this.state = { ...this.state, stopping: true };
    }
    public async setSealed(): Promise<HostedOutboxMetadata> {
        if (!this.state) throw new Error("not initialized"); this.items = []; this.snapshots = [];
        return this.state = { ...this.state, sealed: true, queuedCount: 0, queuedSnapshotCount: 0 };
    }
    public async recordFailure(failures: number, retryAt: number): Promise<HostedOutboxMetadata> {
        if (!this.state) throw new Error("not initialized"); return this.state = { ...this.state, failures, retryAt };
    }
    public async metadata(): Promise<HostedOutboxMetadata> { if (!this.state) throw new Error("not initialized"); return this.state; }
}
