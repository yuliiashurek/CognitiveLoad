import type { ProducerConnection } from "./outbox";
import type { ExternalTaskStepContext } from "./external-step-tracking";
export const PROTOCOL_VERSION = 2;
export const EXTENSION_VERSION = "0.13.0";

export interface BrowserSessionContext {
    sessionId: string;
    sessionInterfaceExecutionId: string;
    sessionTaskExecutionId: string;
    experimentId: string;
    experimentInterfaceId: string;
    experimentTaskId: string;
    conditionVariant: string | null;
    trackingMode: "participant" | "verification" | "researcher" | "reference";
    completionRule: { type: "Manual" | "Url" | "ElementClick" | "ElementVisible"; configuration: Record<string, unknown> };
    significantActions: Array<{ selector: string; action: string; logicalStateId?: string }>;
    errorDefinitions: Array<{ selector: string; severity: "Minor" | "Major" | "Critical"; description?: string }>;
    instructionMode?: "FullTask" | "StepByStep";
    taskTitle?: string;
    experimentTitle?: string;
    taskInstruction?: string;
    taskSteps?: ExternalTaskStepContext[];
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
    | { type: "UPDATE_GAZE_POINT"; requestId: string; protocolVersion: number; x: number; y: number; visible: boolean }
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
        || !isUuid(value.sessionTaskExecutionId)
        || !isUuid(value.experimentId)
        || !isUuid(value.experimentInterfaceId)
        || !isUuid(value.experimentTaskId)
        || !(value.conditionVariant === null || typeof value.conditionVariant === "string")
        || !["participant", "verification", "researcher", "reference"].includes(String(value.trackingMode))
        || !isCompletionRule(value.completionRule)
        || !Array.isArray(value.significantActions)
        || !Array.isArray(value.errorDefinitions)
        || !(value.taskSteps === undefined || (Array.isArray(value.taskSteps) && value.taskSteps.every(isTaskStep)))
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

function isTaskStep(value: unknown): boolean {
    return isRecord(value) && isUuid(value.id) && Number.isInteger(value.order) && Number(value.order) > 0
        && typeof value.instruction === "string" && value.instruction.length > 0 && value.instruction.length <= 2000
        && typeof value.isRequired === "boolean"
        && (value.completionSignatureJson === undefined || value.completionSignatureJson === null || typeof value.completionSignatureJson === "string");
}

function isCompletionRule(value: unknown): boolean {
    return isRecord(value)
        && ["Manual", "Url", "ElementClick", "ElementVisible"].includes(String(value.type))
        && isRecord(value.configuration);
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
        case "UPDATE_GAZE_POINT":
            return typeof value.x === "number" && Number.isFinite(value.x)
                && typeof value.y === "number" && Number.isFinite(value.y)
                && typeof value.visible === "boolean"
                ? value as unknown as ExternalRequest : null;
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
