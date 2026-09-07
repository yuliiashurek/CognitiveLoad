import type { BrowserEventEnvelope } from "./telemetry-model";

export const API_ORIGIN = "https://localhost:7234";
export const MAX_QUEUE_EVENTS = 2000;
export const MAX_QUEUE_BYTES = 2 * 1024 * 1024;
export const BATCH_SIZE = 50;
export interface ProducerConnection {
    sessionId: string; sessionInterfaceExecutionId: string; producerStreamId: string;
    producerType: "Browser"; rawToken: string; expiresAt: string;
}
export interface BrowserItem {
    id: string; sequenceNumber: number; clockEpochId: string; documentInstanceId: string;
    clientWallClockAt: string; clientMonotonicMicroseconds: number;
    eventType: string; schemaVersion: number; payload: Record<string, unknown>;
}
export interface Epoch {
    id: string; kind: string; clientWallClockAt: string;
    clientMonotonicMicroseconds: number; timeOriginUnixMs: number;
}
export interface Outbox {
    items: BrowserItem[]; epochs: Record<string, Epoch>; dropped: number;
    stopping: boolean; sealed: boolean; highestCommitted: number;
    retryAt: number; failures: number; error?: string; lastBatch: BrowserItem[];
}
export function emptyOutbox(): Outbox {
    return { items: [], epochs: {}, dropped: 0, stopping: false, sealed: false,
        highestCommitted: 0, retryAt: 0, failures: 0, lastBatch: [] };
}
export function enqueue(box: Outbox, event: BrowserEventEnvelope): Outbox {
    const item: BrowserItem = {
        id: event.eventId, sequenceNumber: event.sequenceNumber, clockEpochId: event.documentInstanceId,
        documentInstanceId: event.documentInstanceId,
        clientWallClockAt: new Date(event.clientTimestamp.unixTimeMs).toISOString(),
        clientMonotonicMicroseconds: Math.round(event.clientTimestamp.monotonicOffsetMs * 1000),
        eventType: event.eventType, schemaVersion: event.schemaVersion, payload: event.payload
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
export function acknowledge(box: Outbox, batch: BrowserItem[], highest: number): Outbox {
    const ids = new Set(batch.map(x => x.id));
    const items = box.items.filter(x => !ids.has(x.id));
    return { ...box, items,
        highestCommitted: highest, lastBatch: batch, retryAt: 0, failures: 0, error: undefined };
}
export function retryDelay(failures: number, random = Math.random()): number {
    return Math.min(30000, 1000 * 2 ** Math.min(failures, 5)) * (0.75 + random * 0.5);
}
export class TransportError extends Error {
    constructor(public readonly status: number) { super("Telemetry HTTP " + status); }
}
export async function post(connection: ProducerConnection, path: string, body: unknown): Promise<any> {
    const response = await fetch(API_ORIGIN + "/api/telemetry/streams/" + connection.producerStreamId + "/" + path, {
        method: "POST", headers: { "Content-Type": "application/json", Authorization: "Bearer " + connection.rawToken },
        body: JSON.stringify(body), credentials: "omit", redirect: "error", cache: "no-store",
        signal: AbortSignal.timeout(10000)
    });
    if (!response.ok) throw new TransportError(response.status);
    return response.json();
}
