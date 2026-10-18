import type { CapturedBrowserEvent, CapturedDomFeatureSnapshot } from "@cognitive-load/browser-tracking-core";

export const HOSTED_PRODUCER_VERSION = "participant-web-hosted-v1/1.0.0";
export const SESSION_CREDENTIAL_KEY = "cognitive-load.session-credential";
export const MAX_QUEUE_EVENTS = 2000;
export const MAX_QUEUE_BYTES = 2 * 1024 * 1024;
export const BATCH_SIZE = 50;
export const MAX_QUEUE_SNAPSHOTS = 500;
export const MAX_SNAPSHOT_QUEUE_BYTES = 4 * 1024 * 1024;

export interface SessionCredential {
    sessionId: string;
    token: string;
    expiresAt?: string;
}

export interface SessionTask {
    executionId: string;
    title: string;
    instructions?: string;
    status: number;
}

export interface SessionInterface {
    executionId: string;
    name: string;
    deliveryMode: "External" | "Hosted";
    externalStartUrl: string | null;
    hostedRunPath: string | null;
    hostedTemplateKey: string | null;
    status: number;
    tasks: SessionTask[];
}

export interface SessionPlan {
    sessionId: string;
    gazeTrackingPolicy: "Disabled" | "Optional" | "Required";
    status: number;
    interfaces: SessionInterface[];
    requiresPostTaskAssessment?: boolean;
}

export interface TelemetryStreamView {
    producerStreamId: string;
    sessionInterfaceExecutionId: string;
    producerType: string;
    status: string;
    highestAcceptedSequence: number;
    highestAcceptedDomSnapshotSequence: number;
    domSnapshotsIncomplete: boolean;
}

export interface ProducerConnection {
    sessionId: string;
    sessionInterfaceExecutionId: string;
    producerStreamId: string;
    producerType: "Browser" | "EyeTracking";
    rawToken: string;
    expiresAt: string;
}

export interface HostedBrowserItem {
    id: string;
    sequenceNumber: number;
    clockEpochId: string;
    documentInstanceId: string;
    clientWallClockAt: string;
    clientMonotonicMicroseconds: number;
    eventType: string;
    schemaVersion: 1;
    payload: Record<string, unknown>;
    sessionTaskExecutionId?: string;
}

export interface HostedEpoch {
    id: string;
    kind: "document" | "agent-process";
    clientWallClockAt: string;
    clientMonotonicMicroseconds: number;
    timeOriginUnixMs: number;
}

export interface HostedOutboxMetadata {
    version: 3;
    sessionId: string;
    executionId: string;
    producerStreamId: string;
    nextSequenceNumber: number;
    highestCommitted: number;
    nextSnapshotSequenceNumber: number;
    highestSnapshotCommitted: number;
    queuedCount: number;
    queuedBytes: number;
    dropped: number;
    queuedSnapshotCount: number;
    queuedSnapshotBytes: number;
    droppedSnapshots: number;
    stopping: boolean;
    sealed: boolean;
    failures: number;
    retryAt: number;
    lastBatch: HostedBrowserItem[];
    lastSnapshotBatch: HostedDomFeatureSnapshotItem[];
}

export interface StoredHostedBrowserItem extends HostedBrowserItem {
    executionId: string;
    storageBytes: number;
}

export interface StoredHostedEpoch extends HostedEpoch {
    executionId: string;
}

export interface HostedDomFeatureSnapshotItem {
    id: string;
    sequenceNumber: number;
    clockEpochId: string;
    documentInstanceId: string;
    clientWallClockAt: string;
    clientMonotonicMicroseconds: number;
    origin: string;
    pageKey: string;
    trigger: CapturedDomFeatureSnapshot["trigger"];
    schemaVersion: number;
    extractorVersion: string;
    fingerprint: string;
    devicePixelRatio: number;
    extractionDurationMs: number;
    coverage: CapturedDomFeatureSnapshot["coverage"];
    features: CapturedDomFeatureSnapshot["features"];
}

export interface StoredHostedDomFeatureSnapshotItem extends HostedDomFeatureSnapshotItem {
    executionId: string;
    storageBytes: number;
}

export interface HostedStatus {
    state: "preparing" | "capturing" | "stopping" | "sealed" | "error";
    queued: number;
    highestCommitted: number;
    dropped: number;
    queuedSnapshots: number;
    highestSnapshotCommitted: number;
    droppedSnapshots: number;
    producerStreamId?: string;
    retries: number;
    message?: string;
}

export interface HostedRunnerCallbacks {
    onStatus(status: HostedStatus): void;
    onDomFeatureSnapshot(snapshot: CapturedDomFeatureSnapshot, sequenceNumber: number): void;
    onBrowserEvent?(event: CapturedBrowserEvent, sequenceNumber: number): void;
    onBatch?(kind: "browser" | "dom", accepted: number, duplicates: number): void;
}

export type { CapturedBrowserEvent, CapturedDomFeatureSnapshot };
