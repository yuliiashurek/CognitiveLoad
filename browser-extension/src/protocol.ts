import type { ProducerConnection } from "./outbox";
export const PROTOCOL_VERSION = 2;
export const EXTENSION_VERSION = "0.4.0";

export interface BrowserSessionContext {
    sessionId: string;
    sessionInterfaceExecutionId: string;
    experimentInterfaceId: string;
    targetUrl: string;
    targetOrigin: string;
}

export type ExternalRequest =
    | { type: "CONNECT_PRODUCER"; requestId: string; protocolVersion: number; connection: ProducerConnection; highestAcceptedSequence?: number; highestAcceptedDomSnapshotSequence?: number }
    | { type: "STOP_TELEMETRY" | "REPLAY_LAST_BATCH" | "REPLAY_LAST_DOM_FEATURE_BATCH"; requestId: string; protocolVersion: number }
    | { type: "HELLO"; requestId: string; supportedProtocolVersions: number[] }
    | { type: "PREPARE_SESSION_CONTEXT"; requestId: string; protocolVersion: number; context: BrowserSessionContext }
    | { type: "OPEN_PERMISSION_UI"; requestId: string; protocolVersion: number }
    | { type: "GET_STATE"; requestId: string; protocolVersion: number }
    | { type: "ACTIVATE_AND_OPEN"; requestId: string; protocolVersion: number }
    | { type: "GET_RECENT_EVENTS"; requestId: string; protocolVersion: number; afterSequenceNumber?: number }
    | { type: "GET_DOM_FEATURE_SNAPSHOTS"; requestId: string; protocolVersion: number; afterSnapshotSequenceNumber?: number };

const uuidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[1-8][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i;
const extensionIdPattern = /^[a-p]{32}$/;

export function isUuid(value: unknown): value is string {
    return typeof value === "string" && uuidPattern.test(value);
}

export function isExtensionId(value: unknown): value is string {
    return typeof value === "string" && extensionIdPattern.test(value);
}

export function negotiateProtocolVersion(supported: readonly number[]): number | null {
    return supported.includes(PROTOCOL_VERSION) ? PROTOCOL_VERSION : null;
}

export function isBrowserSessionContext(value: unknown): value is BrowserSessionContext {
    if (!isRecord(value)
        || !isUuid(value.sessionId)
        || !isUuid(value.sessionInterfaceExecutionId)
        || !isUuid(value.experimentInterfaceId)
        || typeof value.targetUrl !== "string"
        || typeof value.targetOrigin !== "string") {
        return false;
    }

    try {
        const targetUrl = new URL(value.targetUrl);
        return targetUrl.protocol === "https:"
            && targetUrl.origin === value.targetOrigin
            && new URL(value.targetOrigin).origin === value.targetOrigin;
    } catch {
        return false;
    }
}

export function parseExternalRequest(value: unknown): ExternalRequest | null {
    if (!isRecord(value) || typeof value.type !== "string" || !isUuid(value.requestId)) {
        return null;
    }

    if (value.type === "HELLO") {
        return Array.isArray(value.supportedProtocolVersions)
            && value.supportedProtocolVersions.every(item => Number.isInteger(item))
            ? value as unknown as ExternalRequest
            : null;
    }

    if (value.protocolVersion !== PROTOCOL_VERSION) {
        return null;
    }

    switch (value.type) {
        case "CONNECT_PRODUCER":
            return isRecord(value.connection) && isUuid(value.connection.producerStreamId)
                && isUuid(value.connection.sessionId) && isUuid(value.connection.sessionInterfaceExecutionId)
                && value.connection.producerType === "Browser" && typeof value.connection.rawToken === "string"
                && /^[A-Za-z0-9_-]{43}$/.test(value.connection.rawToken) && typeof value.connection.expiresAt === "string"
                && (value.highestAcceptedSequence === undefined || (Number.isSafeInteger(value.highestAcceptedSequence) && Number(value.highestAcceptedSequence) >= 0))
                && (value.highestAcceptedDomSnapshotSequence === undefined || (Number.isSafeInteger(value.highestAcceptedDomSnapshotSequence) && Number(value.highestAcceptedDomSnapshotSequence) >= 0))
                ? value as unknown as ExternalRequest : null;
        case "STOP_TELEMETRY":
        case "REPLAY_LAST_BATCH":
        case "REPLAY_LAST_DOM_FEATURE_BATCH":
            return value as unknown as ExternalRequest;
        case "PREPARE_SESSION_CONTEXT":
            return isBrowserSessionContext(value.context)
                ? value as unknown as ExternalRequest
                : null;
        case "OPEN_PERMISSION_UI":
        case "GET_STATE":
        case "ACTIVATE_AND_OPEN":
            return value as unknown as ExternalRequest;
        case "GET_RECENT_EVENTS":
            return value.afterSequenceNumber === undefined
                || (Number.isSafeInteger(value.afterSequenceNumber) && Number(value.afterSequenceNumber) >= 0)
                ? value as unknown as ExternalRequest
                : null;
        case "GET_DOM_FEATURE_SNAPSHOTS":
            return value.afterSnapshotSequenceNumber === undefined
                || (Number.isSafeInteger(value.afterSnapshotSequenceNumber) && Number(value.afterSnapshotSequenceNumber) >= 0)
                ? value as unknown as ExternalRequest
                : null;
        default:
            return null;
    }
}

export function isRecord(value: unknown): value is Record<string, unknown> {
    return typeof value === "object" && value !== null && !Array.isArray(value);
}
