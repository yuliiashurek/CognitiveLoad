import type { BrowserEventEnvelope } from "./telemetry-model";
import type { CapturedDomFeatureSnapshot, DomFeatureSnapshot } from "./dom-feature-model";

declare const __PARTICIPANT_WEB_ORIGIN__: string;
export const WEB_GATEWAY_ORIGIN = typeof __PARTICIPANT_WEB_ORIGIN__ === "undefined"
    ? "https://localhost:7016" : __PARTICIPANT_WEB_ORIGIN__;
export const MAX_QUEUE_EVENTS = 2000;
export const MAX_QUEUE_BYTES = 2 * 1024 * 1024;
export const BATCH_SIZE = 50;
export const MAX_QUEUE_SNAPSHOTS = 500;
export const MAX_SNAPSHOT_QUEUE_BYTES = 4 * 1024 * 1024;
export interface ProducerConnection {
    sessionId: string; sessionInterfaceExecutionId: string; producerStreamId: string;
    producerType: "Browser"; rawToken: string; expiresAt: string;
}
export interface BrowserItem {
    id: string; sequenceNumber: number; clockEpochId: string; documentInstanceId: string;
    clientWallClockAt: string; clientMonotonicMicroseconds: number;
    eventType: string; schemaVersion: number; payload: Record<string, unknown>;
    sessionTaskExecutionId: string;
}
export interface Epoch {
    id: string; kind: string; clientWallClockAt: string;
    clientMonotonicMicroseconds: number; timeOriginUnixMs: number;
}
export interface DomFeatureItem {
    id: string; sequenceNumber: number; clockEpochId: string; documentInstanceId: string;
    clientWallClockAt: string; clientMonotonicMicroseconds: number;
    origin: string; pageKey: string; trigger: CapturedDomFeatureSnapshot["trigger"];
    schemaVersion: number; extractorVersion: string; fingerprint: string;
    devicePixelRatio: number; extractionDurationMs: number;
    coverage: CapturedDomFeatureSnapshot["coverage"];
    features: CapturedDomFeatureSnapshot["features"];
}
export interface Outbox {
    items: BrowserItem[]; epochs: Record<string, Epoch>; dropped: number;
    snapshots: DomFeatureItem[]; snapshotDropped: number; highestSnapshotCommitted: number;
    stopping: boolean; sealed: boolean; highestCommitted: number;
    retryAt: number; failures: number; error?: string; lastBatch: BrowserItem[];
    lastSnapshotBatch: DomFeatureItem[];
}
export function emptyOutbox(): Outbox {
    return { items: [], epochs: {}, dropped: 0, stopping: false, sealed: false,
        highestCommitted: 0, snapshots: [], snapshotDropped: 0, highestSnapshotCommitted: 0,
        retryAt: 0, failures: 0, lastBatch: [], lastSnapshotBatch: [] };
}
export function enqueue(box: Outbox, event: BrowserEventEnvelope): Outbox {
    const item: BrowserItem = {
        id: event.eventId, sequenceNumber: event.sequenceNumber, clockEpochId: event.documentInstanceId,
        documentInstanceId: event.documentInstanceId,
        clientWallClockAt: new Date(event.clientTimestamp.unixTimeMs).toISOString(),
        clientMonotonicMicroseconds: Math.round(event.clientTimestamp.monotonicOffsetMs * 1000),
        eventType: event.eventType, schemaVersion: event.schemaVersion, payload: event.payload,
        sessionTaskExecutionId: event.sessionTaskExecutionId
    };
    if (box.items.length >= MAX_QUEUE_EVENTS || (!box.epochs[item.clockEpochId] && Object.keys(box.epochs).length >= 1000) ||
        new TextEncoder().encode(JSON.stringify(box.items)).byteLength + new TextEncoder().encode(JSON.stringify(item)).byteLength > MAX_QUEUE_BYTES)
        return { ...box, dropped: box.dropped + 1 };
    const epoch = box.epochs[item.clockEpochId] ?? {
        id: item.clockEpochId, kind: "document", clientWallClockAt: item.clientWallClockAt,
        clientMonotonicMicroseconds: item.clientMonotonicMicroseconds, timeOriginUnixMs: event.clientTimestamp.timeOriginMs
    };
    return { ...box, items: [...box.items, item], epochs: { ...box.epochs, [epoch.id]: epoch } };
}
export function enqueueDomFeatureSnapshot(
    box: Outbox,
    snapshot: DomFeatureSnapshot,
    fingerprint: string): Outbox {
    const item: DomFeatureItem = {
        id: snapshot.snapshotId,
        sequenceNumber: snapshot.snapshotSequenceNumber,
        clockEpochId: snapshot.documentInstanceId,
        documentInstanceId: snapshot.documentInstanceId,
        clientWallClockAt: new Date(snapshot.clientTimestamp.unixTimeMs).toISOString(),
        clientMonotonicMicroseconds: Math.round(snapshot.clientTimestamp.monotonicOffsetMs * 1000),
        origin: snapshot.origin,
        pageKey: snapshot.pageKey,
        trigger: snapshot.trigger,
        schemaVersion: snapshot.schemaVersion,
        extractorVersion: snapshot.extractorVersion,
        fingerprint,
        devicePixelRatio: snapshot.devicePixelRatio,
        extractionDurationMs: snapshot.extractionDurationMs,
        coverage: snapshot.coverage,
        features: snapshot.features
    };
    const queuedBytes = new TextEncoder().encode(JSON.stringify(box.snapshots)).byteLength;
    const itemBytes = new TextEncoder().encode(JSON.stringify(item)).byteLength;
    if (box.snapshots.length >= MAX_QUEUE_SNAPSHOTS
        || queuedBytes + itemBytes > MAX_SNAPSHOT_QUEUE_BYTES)
        return { ...box, snapshotDropped: box.snapshotDropped + 1 };
    const epoch = box.epochs[item.clockEpochId] ?? {
        id: item.clockEpochId,
        kind: "document",
        clientWallClockAt: item.clientWallClockAt,
        clientMonotonicMicroseconds: item.clientMonotonicMicroseconds,
        timeOriginUnixMs: snapshot.clientTimestamp.timeOriginMs
    };
    return {
        ...box,
        snapshots: [...box.snapshots, item],
        epochs: { ...box.epochs, [epoch.id]: epoch }
    };
}
export function acknowledge(box: Outbox, batch: BrowserItem[], highest: number): Outbox {
    const ids = new Set(batch.map(x => x.id));
    const items = box.items.filter(x => !ids.has(x.id));
    return { ...box, items,
        highestCommitted: highest, lastBatch: batch, retryAt: 0, failures: 0, error: undefined };
}
export function acknowledgeDomFeatureSnapshots(
    box: Outbox,
    batch: DomFeatureItem[],
    highest: number): Outbox {
    const ids = new Set(batch.map(item => item.id));
    return {
        ...box,
        snapshots: box.snapshots.filter(item => !ids.has(item.id)),
        highestSnapshotCommitted: highest,
        lastSnapshotBatch: batch,
        retryAt: 0,
        failures: 0,
        error: undefined
    };
}

export function reconcileOutbox(box: Outbox, eventHighest: number, snapshotHighest: number): Outbox {
    return {
        ...box,
        items: box.items.filter(item => item.sequenceNumber > eventHighest),
        snapshots: box.snapshots.filter(item => item.sequenceNumber > snapshotHighest),
        highestCommitted: Math.max(box.highestCommitted, eventHighest),
        highestSnapshotCommitted: Math.max(box.highestSnapshotCommitted, snapshotHighest),
        retryAt: 0,
        failures: 0,
        error: undefined
    };
}
export function retryDelay(failures: number, random = Math.random()): number {
    return Math.min(30000, 1000 * 2 ** Math.min(failures, 5)) * (0.75 + random * 0.5);
}
export class TransportError extends Error {
    constructor(public readonly status: number, detail?: string) {
        super("Telemetry HTTP " + status + (detail ? ": " + detail.slice(0, 300) : ""));
    }
}
export async function post(connection: ProducerConnection, path: string, body: unknown): Promise<any> {
    const response = await fetch(WEB_GATEWAY_ORIGIN + "/api/telemetry/streams/" + connection.producerStreamId + "/" + path, {
        method: "POST", headers: { "Content-Type": "application/json", Authorization: "Bearer " + connection.rawToken },
        body: JSON.stringify(body), credentials: "omit", redirect: "error", cache: "no-store",
        signal: AbortSignal.timeout(10000)
    });
    if (!response.ok) {
        const problem = await response.json().catch(() => null);
        throw new TransportError(response.status, typeof problem?.detail === "string" ? problem.detail : undefined);
    }
    return response.json();
}
