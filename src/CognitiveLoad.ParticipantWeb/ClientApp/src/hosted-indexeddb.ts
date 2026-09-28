import {
    MAX_QUEUE_BYTES,
    MAX_QUEUE_EVENTS,
    MAX_QUEUE_SNAPSHOTS,
    MAX_SNAPSHOT_QUEUE_BYTES,
    type CapturedBrowserEvent,
    type CapturedDomFeatureSnapshot,
    type HostedBrowserItem,
    type HostedDomFeatureSnapshotItem,
    type HostedEpoch,
    type HostedOutboxMetadata,
    type StoredHostedBrowserItem,
    type StoredHostedDomFeatureSnapshotItem,
    type StoredHostedEpoch
} from "./hosted-model";

const DATABASE_NAME = "cognitive-load-hosted-telemetry";
const DATABASE_VERSION = 2;
const STREAMS = "streams";
const EVENTS = "events";
const EPOCHS = "epochs";
const SNAPSHOTS = "snapshots";
const encoder = new TextEncoder();

export interface HostedOutboxStore {
    initialize(sessionId: string, executionId: string): Promise<HostedOutboxMetadata>;
    adoptStream(producerStreamId: string): Promise<HostedOutboxMetadata>;
    reconcile(serverHighest: number, serverSnapshotHighest: number): Promise<HostedOutboxMetadata>;
    enqueue(captured: CapturedBrowserEvent): Promise<HostedOutboxMetadata>;
    getBatch(limit: number): Promise<HostedBrowserItem[]>;
    getEpoch(epochId: string): Promise<HostedEpoch | undefined>;
    acknowledge(batch: readonly HostedBrowserItem[], serverHighest: number): Promise<HostedOutboxMetadata>;
    enqueueSnapshot(captured: CapturedDomFeatureSnapshot, fingerprint: string): Promise<HostedOutboxMetadata>;
    getSnapshotBatch(limit: number): Promise<HostedDomFeatureSnapshotItem[]>;
    acknowledgeSnapshots(batch: readonly HostedDomFeatureSnapshotItem[], serverHighest: number): Promise<HostedOutboxMetadata>;
    setStopping(): Promise<HostedOutboxMetadata>;
    setSealed(): Promise<HostedOutboxMetadata>;
    recordFailure(failures: number, retryAt: number): Promise<HostedOutboxMetadata>;
    metadata(): Promise<HostedOutboxMetadata>;
}

export class HostedIndexedDbOutbox implements HostedOutboxStore {
    private databasePromise: Promise<IDBDatabase> | undefined;

    public constructor(
        private readonly executionId: string,
        private readonly sessionTaskExecutionId?: string) { }

    public async initialize(sessionId: string, executionId: string): Promise<HostedOutboxMetadata> {
        if (executionId !== this.executionId) throw new Error("Hosted outbox execution mismatch.");
        const database = await this.database();
        return transactionResult(database, [STREAMS], "readwrite", async transaction => {
            const store = transaction.objectStore(STREAMS);
            const existing = await request<HostedOutboxMetadata | undefined>(store.get(executionId));
            if (existing) {
                if (existing.sessionId !== sessionId) throw new Error("Hosted outbox Session mismatch.");
                const normalized = normalizeMetadata(existing);
                store.put(normalized);
                return normalized;
            }
            const created = createMetadata(sessionId, executionId);
            store.add(created);
            return created;
        });
    }

    public async adoptStream(producerStreamId: string): Promise<HostedOutboxMetadata> {
        return this.updateMetadata(metadata => {
            if (metadata.producerStreamId !== producerStreamId && metadata.queuedCount > 0)
                throw new Error("A different open Browser stream exists for this execution.");
            return { ...metadata, producerStreamId };
        });
    }

    public async reconcile(serverHighest: number, serverSnapshotHighest: number): Promise<HostedOutboxMetadata> {
        const highest = Math.max(0, Math.trunc(serverHighest));
        const snapshotHighest = Math.max(0, Math.trunc(serverSnapshotHighest));
        const database = await this.database();
        return transactionResult(database, [STREAMS, EVENTS, SNAPSHOTS], "readwrite", async transaction => {
            const metadata = normalizeMetadata(await requiredMetadata(transaction, this.executionId));
            const eventStore = transaction.objectStore(EVENTS);
            const events = await request<StoredHostedBrowserItem[]>(
                eventStore.index("by-execution").getAll(this.executionId));
            let queuedBytes = metadata.queuedBytes;
            let queuedCount = metadata.queuedCount;
            let localMaximum = 0;
            for (const event of events) {
                if (event.sequenceNumber <= highest) {
                    eventStore.delete(event.id);
                    queuedBytes = Math.max(0, queuedBytes - event.storageBytes);
                    queuedCount = Math.max(0, queuedCount - 1);
                } else {
                    localMaximum = Math.max(localMaximum, event.sequenceNumber);
                }
            }
            const snapshotStore = transaction.objectStore(SNAPSHOTS);
            const snapshots = await request<StoredHostedDomFeatureSnapshotItem[]>(
                snapshotStore.index("by-execution").getAll(this.executionId));
            let queuedSnapshotBytes = metadata.queuedSnapshotBytes;
            let queuedSnapshotCount = metadata.queuedSnapshotCount;
            let localSnapshotMaximum = 0;
            for (const snapshot of snapshots) {
                if (snapshot.sequenceNumber <= snapshotHighest) {
                    snapshotStore.delete(snapshot.id);
                    queuedSnapshotBytes = Math.max(0, queuedSnapshotBytes - snapshot.storageBytes);
                    queuedSnapshotCount = Math.max(0, queuedSnapshotCount - 1);
                } else {
                    localSnapshotMaximum = Math.max(localSnapshotMaximum, snapshot.sequenceNumber);
                }
            }
            const updated = {
                ...metadata,
                highestCommitted: highest,
                nextSequenceNumber: Math.max(metadata.nextSequenceNumber, highest + 1, localMaximum + 1),
                highestSnapshotCommitted: snapshotHighest,
                nextSnapshotSequenceNumber: Math.max(
                    metadata.nextSnapshotSequenceNumber,
                    snapshotHighest + 1,
                    localSnapshotMaximum + 1),
                queuedBytes,
                queuedCount,
                queuedSnapshotBytes,
                queuedSnapshotCount,
                failures: 0,
                retryAt: 0
            };
            transaction.objectStore(STREAMS).put(updated);
            return updated;
        });
    }

    public async enqueueSnapshot(
        captured: CapturedDomFeatureSnapshot,
        fingerprint: string): Promise<HostedOutboxMetadata> {
        const database = await this.database();
        return transactionResult(database, [STREAMS, SNAPSHOTS, EPOCHS], "readwrite", async transaction => {
            const metadata = normalizeMetadata(await requiredMetadata(transaction, this.executionId));
            if (metadata.stopping || metadata.sealed) return metadata;
            const item: HostedDomFeatureSnapshotItem = {
                id: crypto.randomUUID(),
                sequenceNumber: metadata.nextSnapshotSequenceNumber,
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
            const storageBytes = encoder.encode(JSON.stringify(item)).byteLength;
            const nextSnapshotSequenceNumber = metadata.nextSnapshotSequenceNumber + 1;
            if (metadata.queuedSnapshotCount >= MAX_QUEUE_SNAPSHOTS
                || metadata.queuedSnapshotBytes + storageBytes > MAX_SNAPSHOT_QUEUE_BYTES) {
                const dropped = {
                    ...metadata,
                    nextSnapshotSequenceNumber,
                    droppedSnapshots: metadata.droppedSnapshots + 1
                };
                transaction.objectStore(STREAMS).put(dropped);
                return dropped;
            }
            transaction.objectStore(SNAPSHOTS).add({
                ...item,
                executionId: this.executionId,
                storageBytes
            } satisfies StoredHostedDomFeatureSnapshotItem);
            const epochStore = transaction.objectStore(EPOCHS);
            if (!await request<StoredHostedEpoch | undefined>(epochStore.get(item.clockEpochId))) {
                epochStore.add({
                    id: item.clockEpochId,
                    executionId: this.executionId,
                    kind: "document",
                    clientWallClockAt: item.clientWallClockAt,
                    clientMonotonicMicroseconds: item.clientMonotonicMicroseconds,
                    timeOriginUnixMs: captured.clientTimestamp.timeOriginMs
                } satisfies StoredHostedEpoch);
            }
            const updated = {
                ...metadata,
                nextSnapshotSequenceNumber,
                queuedSnapshotCount: metadata.queuedSnapshotCount + 1,
                queuedSnapshotBytes: metadata.queuedSnapshotBytes + storageBytes
            };
            transaction.objectStore(STREAMS).put(updated);
            return updated;
        });
    }

    public async getSnapshotBatch(limit: number): Promise<HostedDomFeatureSnapshotItem[]> {
        const database = await this.database();
        const transaction = database.transaction(SNAPSHOTS, "readonly");
        const stored = await request<StoredHostedDomFeatureSnapshotItem[]>(
            transaction.objectStore(SNAPSHOTS).index("by-execution").getAll(this.executionId));
        return stored.sort((left, right) => left.sequenceNumber - right.sequenceNumber)
            .slice(0, limit)
            .map(({ executionId: _, storageBytes: __, ...item }) => item);
    }

    public async acknowledgeSnapshots(
        batch: readonly HostedDomFeatureSnapshotItem[],
        serverHighest: number): Promise<HostedOutboxMetadata> {
        const database = await this.database();
        return transactionResult(database, [STREAMS, SNAPSHOTS], "readwrite", async transaction => {
            const metadata = normalizeMetadata(await requiredMetadata(transaction, this.executionId));
            const snapshots = transaction.objectStore(SNAPSHOTS);
            let removedBytes = 0;
            let removedCount = 0;
            for (const item of batch) {
                const stored = await request<StoredHostedDomFeatureSnapshotItem | undefined>(snapshots.get(item.id));
                if (stored?.executionId === this.executionId) {
                    removedBytes += stored.storageBytes;
                    removedCount++;
                    snapshots.delete(item.id);
                }
            }
            const updated = {
                ...metadata,
                queuedSnapshotCount: Math.max(0, metadata.queuedSnapshotCount - removedCount),
                queuedSnapshotBytes: Math.max(0, metadata.queuedSnapshotBytes - removedBytes),
                highestSnapshotCommitted: Math.max(metadata.highestSnapshotCommitted, serverHighest),
                failures: 0,
                retryAt: 0,
                lastSnapshotBatch: [...batch]
            };
            transaction.objectStore(STREAMS).put(updated);
            return updated;
        });
    }

    public async enqueue(captured: CapturedBrowserEvent): Promise<HostedOutboxMetadata> {
        const database = await this.database();
        return transactionResult(database, [STREAMS, EVENTS, EPOCHS, SNAPSHOTS], "readwrite", async transaction => {
            const metadata = normalizeMetadata(await requiredMetadata(transaction, this.executionId));
            if (metadata.stopping || metadata.sealed) return metadata;
            const item: HostedBrowserItem = {
                id: crypto.randomUUID(),
                sequenceNumber: metadata.nextSequenceNumber,
                clockEpochId: captured.documentInstanceId,
                documentInstanceId: captured.documentInstanceId,
                clientWallClockAt: new Date(captured.clientTimestamp.unixTimeMs).toISOString(),
                clientMonotonicMicroseconds: Math.round(captured.clientTimestamp.monotonicOffsetMs * 1000),
                eventType: captured.eventType,
                schemaVersion: 1,
                payload: captured.payload,
                sessionTaskExecutionId: this.sessionTaskExecutionId
            };
            const storageBytes = encoder.encode(JSON.stringify(item)).byteLength;
            const nextSequenceNumber = metadata.nextSequenceNumber + 1;
            if (metadata.queuedCount >= MAX_QUEUE_EVENTS
                || metadata.queuedBytes + storageBytes > MAX_QUEUE_BYTES) {
                const dropped = { ...metadata, nextSequenceNumber, dropped: metadata.dropped + 1 };
                transaction.objectStore(STREAMS).put(dropped);
                return dropped;
            }
            const stored: StoredHostedBrowserItem = {
                ...item,
                executionId: this.executionId,
                storageBytes
            };
            transaction.objectStore(EVENTS).add(stored);
            const epochStore = transaction.objectStore(EPOCHS);
            if (!await request<StoredHostedEpoch | undefined>(epochStore.get(item.clockEpochId))) {
                epochStore.add({
                    id: item.clockEpochId,
                    executionId: this.executionId,
                    kind: "document",
                    clientWallClockAt: item.clientWallClockAt,
                    clientMonotonicMicroseconds: item.clientMonotonicMicroseconds,
                    timeOriginUnixMs: captured.clientTimestamp.timeOriginMs
                } satisfies StoredHostedEpoch);
            }
            const updated = {
                ...metadata,
                nextSequenceNumber,
                queuedCount: metadata.queuedCount + 1,
                queuedBytes: metadata.queuedBytes + storageBytes
            };
            transaction.objectStore(STREAMS).put(updated);
            return updated;
        });
    }

    public async getBatch(limit: number): Promise<HostedBrowserItem[]> {
        const database = await this.database();
        const transaction = database.transaction(EVENTS, "readonly");
        const stored = await request<StoredHostedBrowserItem[]>(
            transaction.objectStore(EVENTS).index("by-execution").getAll(this.executionId));
        return stored
            .sort((left, right) => left.sequenceNumber - right.sequenceNumber)
            .slice(0, limit)
            .map(({ executionId: _, storageBytes: __, ...item }) => item);
    }

    public async getEpoch(epochId: string): Promise<HostedEpoch | undefined> {
        const database = await this.database();
        const transaction = database.transaction(EPOCHS, "readonly");
        const stored = await request<StoredHostedEpoch | undefined>(
            transaction.objectStore(EPOCHS).get(epochId));
        if (!stored || stored.executionId !== this.executionId) return undefined;
        const { executionId: _, ...epoch } = stored;
        return epoch;
    }

    public async acknowledge(
        batch: readonly HostedBrowserItem[],
        serverHighest: number): Promise<HostedOutboxMetadata> {
        const database = await this.database();
        return transactionResult(database, [STREAMS, EVENTS], "readwrite", async transaction => {
            const metadata = normalizeMetadata(await requiredMetadata(transaction, this.executionId));
            const events = transaction.objectStore(EVENTS);
            let removedBytes = 0;
            let removedCount = 0;
            for (const item of batch) {
                const stored = await request<StoredHostedBrowserItem | undefined>(events.get(item.id));
                if (stored?.executionId === this.executionId) {
                    removedBytes += stored.storageBytes;
                    removedCount++;
                    events.delete(item.id);
                }
            }
            const updated = {
                ...metadata,
                queuedCount: Math.max(0, metadata.queuedCount - removedCount),
                queuedBytes: Math.max(0, metadata.queuedBytes - removedBytes),
                highestCommitted: Math.max(metadata.highestCommitted, serverHighest),
                failures: 0,
                retryAt: 0,
                lastBatch: [...batch]
            };
            transaction.objectStore(STREAMS).put(updated);
            return updated;
        });
    }

    public setStopping(): Promise<HostedOutboxMetadata> {
        return this.updateMetadata(metadata => ({ ...metadata, stopping: true }));
    }

    public async setSealed(): Promise<HostedOutboxMetadata> {
        const database = await this.database();
        return transactionResult(database, [STREAMS, EVENTS, EPOCHS, SNAPSHOTS], "readwrite", async transaction => {
            const metadata = normalizeMetadata(await requiredMetadata(transaction, this.executionId));
            const events = await request<StoredHostedBrowserItem[]>(
                transaction.objectStore(EVENTS).index("by-execution").getAll(this.executionId));
            for (const item of events) transaction.objectStore(EVENTS).delete(item.id);
            const epochs = await request<StoredHostedEpoch[]>(
                transaction.objectStore(EPOCHS).index("by-execution").getAll(this.executionId));
            for (const epoch of epochs) transaction.objectStore(EPOCHS).delete(epoch.id);
            const snapshots = await request<StoredHostedDomFeatureSnapshotItem[]>(
                transaction.objectStore(SNAPSHOTS).index("by-execution").getAll(this.executionId));
            for (const snapshot of snapshots) transaction.objectStore(SNAPSHOTS).delete(snapshot.id);
            const updated = {
                ...normalizeMetadata(metadata),
                sealed: true,
                queuedCount: 0,
                queuedBytes: 0,
                queuedSnapshotCount: 0,
                queuedSnapshotBytes: 0
            };
            transaction.objectStore(STREAMS).put(updated);
            return updated;
        });
    }

    public recordFailure(failures: number, retryAt: number): Promise<HostedOutboxMetadata> {
        return this.updateMetadata(metadata => ({ ...metadata, failures, retryAt }));
    }

    public async metadata(): Promise<HostedOutboxMetadata> {
        const database = await this.database();
        const transaction = database.transaction(STREAMS, "readonly");
        return normalizeMetadata(await requiredMetadata(transaction, this.executionId));
    }

    private async updateMetadata(
        update: (metadata: HostedOutboxMetadata) => HostedOutboxMetadata): Promise<HostedOutboxMetadata> {
        const database = await this.database();
        return transactionResult(database, [STREAMS], "readwrite", async transaction => {
            const updated = update(normalizeMetadata(await requiredMetadata(transaction, this.executionId)));
            transaction.objectStore(STREAMS).put(updated);
            return updated;
        });
    }

    private database(): Promise<IDBDatabase> {
        this.databasePromise ??= new Promise((resolve, reject) => {
            const open = indexedDB.open(DATABASE_NAME, DATABASE_VERSION);
            open.onupgradeneeded = () => {
                const database = open.result;
                if (!database.objectStoreNames.contains(STREAMS)) {
                    const streams = database.createObjectStore(STREAMS, { keyPath: "executionId" });
                    streams.createIndex("by-session", "sessionId");
                }
                if (!database.objectStoreNames.contains(EVENTS)) {
                    const events = database.createObjectStore(EVENTS, { keyPath: "id" });
                    events.createIndex("by-execution", "executionId");
                    events.createIndex("by-execution-sequence", ["executionId", "sequenceNumber"], { unique: true });
                }
                if (!database.objectStoreNames.contains(EPOCHS)) {
                    const epochs = database.createObjectStore(EPOCHS, { keyPath: "id" });
                    epochs.createIndex("by-execution", "executionId");
                }
                if (!database.objectStoreNames.contains(SNAPSHOTS)) {
                    const snapshots = database.createObjectStore(SNAPSHOTS, { keyPath: "id" });
                    snapshots.createIndex("by-execution", "executionId");
                    snapshots.createIndex("by-execution-sequence", ["executionId", "sequenceNumber"], { unique: true });
                }
            };
            open.onsuccess = () => resolve(open.result);
            open.onerror = () => reject(open.error ?? new Error("IndexedDB could not be opened."));
        });
        return this.databasePromise;
    }
}

function createMetadata(sessionId: string, executionId: string): HostedOutboxMetadata {
    return {
        version: 3,
        sessionId,
        executionId,
        producerStreamId: crypto.randomUUID(),
        nextSequenceNumber: 1,
        highestCommitted: 0,
        nextSnapshotSequenceNumber: 1,
        highestSnapshotCommitted: 0,
        queuedCount: 0,
        queuedBytes: 0,
        dropped: 0,
        queuedSnapshotCount: 0,
        queuedSnapshotBytes: 0,
        droppedSnapshots: 0,
        stopping: false,
        sealed: false,
        failures: 0,
        retryAt: 0,
        lastBatch: [],
        lastSnapshotBatch: []
    };
}

function normalizeMetadata(metadata: HostedOutboxMetadata): HostedOutboxMetadata {
    return {
        ...metadata,
        version: 3,
        nextSnapshotSequenceNumber: metadata.nextSnapshotSequenceNumber ?? 1,
        highestSnapshotCommitted: metadata.highestSnapshotCommitted ?? 0,
        queuedSnapshotCount: metadata.queuedSnapshotCount ?? 0,
        queuedSnapshotBytes: metadata.queuedSnapshotBytes ?? 0,
        droppedSnapshots: metadata.droppedSnapshots ?? 0,
        lastSnapshotBatch: metadata.lastSnapshotBatch ?? []
    };
}

async function requiredMetadata(
    transaction: IDBTransaction,
    executionId: string): Promise<HostedOutboxMetadata> {
    const store = transaction.objectStore(STREAMS);
    const metadata = await request<HostedOutboxMetadata | undefined>(store.get(executionId));
    if (!metadata) throw new Error("Hosted outbox has not been initialized.");
    return metadata;
}

function request<T>(operation: IDBRequest<T>): Promise<T> {
    return new Promise((resolve, reject) => {
        operation.onsuccess = () => resolve(operation.result);
        operation.onerror = () => reject(operation.error ?? new Error("IndexedDB request failed."));
    });
}

async function transactionResult<T>(
    database: IDBDatabase,
    stores: string[],
    mode: IDBTransactionMode,
    operation: (transaction: IDBTransaction) => Promise<T>): Promise<T> {
    const transaction = database.transaction(stores, mode);
    const completion = new Promise<void>((resolve, reject) => {
        transaction.oncomplete = () => resolve();
        transaction.onabort = () => reject(transaction.error ?? new Error("IndexedDB transaction aborted."));
        transaction.onerror = () => reject(transaction.error ?? new Error("IndexedDB transaction failed."));
    });
    try {
        const result = await operation(transaction);
        await completion;
        return result;
    } catch (error) {
        transaction.abort();
        await completion.catch(() => undefined);
        throw error;
    }
}
