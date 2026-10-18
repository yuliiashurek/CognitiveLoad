import type { BrowserSessionContext } from "./protocol";
import { emptyOutbox, type Outbox, type ProducerConnection } from "./outbox";
import type { BrowserEventEnvelope, CapturedBrowserEvent } from "./telemetry-model";
import type { CapturedDomFeatureSnapshot, DomFeatureSnapshot } from "./dom-feature-model";

export const SESSION_STATE_KEY = "activeBrowserTelemetrySession";
export const MAX_PREVIEW_EVENTS = 200;
export const MAX_DOM_FEATURE_SNAPSHOTS = 100;

export interface TaskStepProgress {
    sessionTaskExecutionId: string;
    currentStepIndex: number;
    currentPathIndex: number;
    automaticBaseline?: import("./result-verification").VerificationState;
    automaticActions?: string[];
}

export interface ExtensionSessionState {
    connection?: ProducerConnection;
    outbox: Outbox;
    context: BrowserSessionContext;
    producerStreamId: string;
    nextSequenceNumber: number;
    nextDomFeatureSnapshotSequence: number;
    permissionGranted: boolean;
    activated: boolean;
    observing: boolean;
    targetTabId?: number;
    participantTabId?: number;
    currentDocumentInstanceId?: string;
    recentEvents: BrowserEventEnvelope[];
    domFeatureSnapshots: DomFeatureSnapshot[];
    domFeatureSnapshotsDropped: number;
    taskStepProgress?: TaskStepProgress;
    completionSignal?: { rule: string; clientTimestamp: string; url: string; completedStepIds?: string[] };
}

export function createPreparedState(
    context: BrowserSessionContext,
    existing?: ExtensionSessionState): ExtensionSessionState {
    if (existing?.context.sessionInterfaceExecutionId === context.sessionInterfaceExecutionId) {
        return {
            ...existing,
            context,
            taskStepProgress: existing.context.sessionTaskExecutionId === context.sessionTaskExecutionId
                ? existing.taskStepProgress
                : undefined
        };
    }

    return {
        outbox: emptyOutbox(),
        context,
        producerStreamId: crypto.randomUUID(),
        nextSequenceNumber: 1,
        nextDomFeatureSnapshotSequence: 1,
        permissionGranted: false,
        activated: false,
        observing: false,
        recentEvents: [],
        domFeatureSnapshots: [],
        domFeatureSnapshotsDropped: 0
    };
}

export function appendDomFeatureSnapshot(
    state: ExtensionSessionState,
    captured: CapturedDomFeatureSnapshot): ExtensionSessionState {
    const snapshot: DomFeatureSnapshot = {
        ...captured,
        snapshotId: crypto.randomUUID(),
        snapshotSequenceNumber: state.nextDomFeatureSnapshotSequence,
        sessionId: state.context.sessionId,
        sessionInterfaceExecutionId: state.context.sessionInterfaceExecutionId,
        sessionTaskExecutionId: state.context.sessionTaskExecutionId,
        producerStreamId: state.producerStreamId
    };
    return {
        ...state,
        nextDomFeatureSnapshotSequence: state.nextDomFeatureSnapshotSequence + 1,
        domFeatureSnapshots: [...state.domFeatureSnapshots, snapshot].slice(-MAX_DOM_FEATURE_SNAPSHOTS),
        domFeatureSnapshotsDropped: state.domFeatureSnapshotsDropped
            + (state.domFeatureSnapshots.length >= MAX_DOM_FEATURE_SNAPSHOTS ? 1 : 0)
    };
}

export function normalizeExtensionState(state: ExtensionSessionState): ExtensionSessionState {
    return {
        ...state,
        outbox: {
            ...state.outbox,
            snapshots: state.outbox.snapshots ?? [],
            snapshotDropped: state.outbox.snapshotDropped ?? 0,
            highestSnapshotCommitted: state.outbox.highestSnapshotCommitted ?? 0,
            lastSnapshotBatch: state.outbox.lastSnapshotBatch ?? []
        },
        nextDomFeatureSnapshotSequence: state.nextDomFeatureSnapshotSequence ?? 1,
        domFeatureSnapshots: state.domFeatureSnapshots ?? [],
        domFeatureSnapshotsDropped: state.domFeatureSnapshotsDropped ?? 0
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
        sessionTaskExecutionId: state.context.sessionTaskExecutionId,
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
