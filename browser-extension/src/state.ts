import type { BrowserSessionContext } from "./protocol";
import { emptyOutbox, type Outbox, type ProducerConnection } from "./outbox";
import type { BrowserEventEnvelope, CapturedBrowserEvent } from "./telemetry-model";

export const SESSION_STATE_KEY = "activeBrowserTelemetrySession";
export const MAX_PREVIEW_EVENTS = 200;

export interface ExtensionSessionState {
    connection?: ProducerConnection;
    outbox: Outbox;
    context: BrowserSessionContext;
    producerStreamId: string;
    nextSequenceNumber: number;
    permissionGranted: boolean;
    activated: boolean;
    observing: boolean;
    targetTabId?: number;
    currentDocumentInstanceId?: string;
    recentEvents: BrowserEventEnvelope[];
}

export function createPreparedState(
    context: BrowserSessionContext,
    existing?: ExtensionSessionState): ExtensionSessionState {
    if (existing?.context.sessionInterfaceExecutionId === context.sessionInterfaceExecutionId) {
        return { ...existing, context };
    }

    return {
        outbox: emptyOutbox(),
        context,
        producerStreamId: crypto.randomUUID(),
        nextSequenceNumber: 1,
        permissionGranted: false,
        activated: false,
        observing: false,
        recentEvents: []
    };
}

export function appendCapturedEvent(
    state: ExtensionSessionState,
    captured: CapturedBrowserEvent,
    extensionVersion: string): { state: ExtensionSessionState; envelope: BrowserEventEnvelope } {
    const envelope: BrowserEventEnvelope = {
        schemaVersion: 1,
        eventId: crypto.randomUUID(),
        sessionId: state.context.sessionId,
        sessionInterfaceExecutionId: state.context.sessionInterfaceExecutionId,
        producerStreamId: state.producerStreamId,
        documentInstanceId: captured.documentInstanceId,
        sequenceNumber: state.nextSequenceNumber,
        clientTimestamp: captured.clientTimestamp,
        eventType: captured.eventType,
        payload: captured.payload,
        extensionVersion
    };

    return {
        envelope,
        state: {
            ...state,
            nextSequenceNumber: state.nextSequenceNumber + 1,
            recentEvents: [...state.recentEvents, envelope].slice(-MAX_PREVIEW_EVENTS)
        }
    };
}

export class SerializedExecutor {
    private tail: Promise<void> = Promise.resolve();

    public run<T>(operation: () => Promise<T>): Promise<T> {
        const result = this.tail.then(operation, operation);
        this.tail = result.then(() => undefined, () => undefined);
        return result;
    }
}
