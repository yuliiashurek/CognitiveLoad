import type {
    HostedBrowserItem,
    HostedDomFeatureSnapshotItem,
    HostedEpoch,
    ProducerConnection,
    SessionCredential,
    SessionPlan,
    TelemetryStreamView
} from "./hosted-model";

export interface BatchAcknowledgement {
    acceptedCount: number;
    duplicateCount: number;
    highestAcceptedSequence: number;
    directive: string;
}

export interface DomFeatureBatchAcknowledgement {
    acceptedCount: number;
    duplicateCount: number;
    highestAcceptedSnapshotSequence: number;
    directive: string;
}

export interface HostedTransport {
    getPlan(credential: SessionCredential): Promise<SessionPlan>;
    listStreams(credential: SessionCredential): Promise<TelemetryStreamView[]>;
    registerStream(credential: SessionCredential, executionId: string, producerStreamId: string, producerType?: "Browser" | "EyeTracking", producerVersion?: string): Promise<ProducerConnection>;
    rotateStream(credential: SessionCredential, producerStreamId: string): Promise<ProducerConnection>;
    startExecution(credential: SessionCredential, executionId: string): Promise<SessionPlan>;
    transitionTask(credential: SessionCredential, executionId: string, taskId: string, transition: "start" | "complete" | "fail", finalState?: unknown): Promise<SessionPlan>;
    requestStop(credential: SessionCredential, executionId: string): Promise<void>;
    registerEpoch(connection: ProducerConnection, epoch: HostedEpoch): Promise<void>;
    sendBrowserBatch(connection: ProducerConnection, items: readonly HostedBrowserItem[]): Promise<BatchAcknowledgement>;
    sendDomFeatureBatch(connection: ProducerConnection, items: readonly HostedDomFeatureSnapshotItem[]): Promise<DomFeatureBatchAcknowledgement>;
    registerCalibration?(connection: ProducerConnection, artifact: unknown): Promise<void>;
    sendGazeBatch?(connection: ProducerConnection, items: readonly unknown[]): Promise<BatchAcknowledgement>;
    seal(
        connection: ProducerConnection,
        finalSequenceNumber: number,
        incomplete: boolean,
        finalDomSnapshotSequenceNumber: number | null,
        domSnapshotsIncomplete: boolean): Promise<void>;
    completeExecution(credential: SessionCredential, executionId: string): Promise<SessionPlan>;
    completeSession(credential: SessionCredential): Promise<SessionPlan>;
}

export class FetchHostedTransport implements HostedTransport {
    public constructor(private readonly apiBaseUrl: string) { }

    public getPlan(credential: SessionCredential): Promise<SessionPlan> {
        return this.sessionRequest(credential, "", { method: "GET" });
    }

    public listStreams(credential: SessionCredential): Promise<TelemetryStreamView[]> {
        return this.sessionRequest(credential, "/telemetry-streams", { method: "GET" });
    }

    public registerStream(credential: SessionCredential, executionId: string, producerStreamId: string, producerType: "Browser" | "EyeTracking" = "Browser", producerVersion = "participant-web-hosted-v1/1.0.0"): Promise<ProducerConnection> {
        return this.sessionRequest(credential, `/interfaces/${executionId}/telemetry-streams`, {
            method: "POST",
            body: JSON.stringify({ producerStreamId, producerType, producerVersion })
        });
    }

    public rotateStream(credential: SessionCredential, producerStreamId: string): Promise<ProducerConnection> {
        return this.sessionRequest(credential, `/telemetry-streams/${producerStreamId}/credentials`, { method: "POST" });
    }

    public startExecution(credential: SessionCredential, executionId: string): Promise<SessionPlan> {
        return this.sessionRequest(credential, `/interfaces/${executionId}/start`, { method: "POST" });
    }

    public transitionTask(
        credential: SessionCredential,
        executionId: string,
        taskId: string,
        transition: "start" | "complete" | "fail", finalState?: unknown): Promise<SessionPlan> {
        return this.sessionRequest(credential, `/interfaces/${executionId}/tasks/${taskId}/${transition}`, {
            method: "POST", ...(finalState === undefined ? {} : { body: JSON.stringify({ finalState }) })
        });
    }

    public async requestStop(credential: SessionCredential, executionId: string): Promise<void> {
        await this.sessionRequest(credential, `/interfaces/${executionId}/telemetry-stop`, { method: "POST" });
    }

    public async registerEpoch(connection: ProducerConnection, epoch: HostedEpoch): Promise<void> {
        await this.producerRequest(connection, "/epochs", { items: undefined, body: epoch });
    }

    public sendBrowserBatch(connection: ProducerConnection, items: readonly HostedBrowserItem[]): Promise<BatchAcknowledgement> {
        return this.producerRequest(connection, "/browser-batches", { items });
    }

    public sendDomFeatureBatch(
        connection: ProducerConnection,
        items: readonly HostedDomFeatureSnapshotItem[]): Promise<DomFeatureBatchAcknowledgement> {
        return this.producerRequest(connection, "/dom-feature-batches", { items });
    }

    public async registerCalibration(connection: ProducerConnection, artifact: unknown): Promise<void> {
        await this.producerRequest(connection, "/calibration-runs", { body: artifact });
    }

    public sendGazeBatch(connection: ProducerConnection, items: readonly unknown[]): Promise<BatchAcknowledgement> {
        return this.producerRequest(connection, "/gaze-batches", { items });
    }

    public async seal(
        connection: ProducerConnection,
        finalSequenceNumber: number,
        incomplete: boolean,
        finalDomSnapshotSequenceNumber: number | null,
        domSnapshotsIncomplete: boolean): Promise<void> {
        await this.producerRequest(connection, "/seal", {
            items: undefined,
            body: {
                finalSequenceNumber,
                isIncomplete: incomplete,
                finalDomSnapshotSequenceNumber,
                domSnapshotsIncomplete
            }
        });
    }

    public completeExecution(credential: SessionCredential, executionId: string): Promise<SessionPlan> {
        return this.sessionRequest(credential, `/interfaces/${executionId}/complete`, { method: "POST" });
    }
    public completeSession(credential: SessionCredential): Promise<SessionPlan> {
        return this.sessionRequest(credential, "/complete", { method: "POST" });
    }

    private sessionRequest<T>(credential: SessionCredential, suffix: string, init: RequestInit): Promise<T> {
        return this.request<T>(`${this.apiBaseUrl}/api/public/sessions/${credential.sessionId}${suffix}`, {
            ...init,
            headers: { "Content-Type": "application/json", Authorization: `Bearer ${credential.token}` }
        });
    }

    private producerRequest<T>(
        connection: ProducerConnection,
        suffix: string,
        content: { items?: readonly unknown[]; body?: unknown }): Promise<T> {
        return this.request<T>(`${this.apiBaseUrl}/api/telemetry/streams/${connection.producerStreamId}${suffix}`, {
            method: "POST",
            headers: { "Content-Type": "application/json", Authorization: `Bearer ${connection.rawToken}` },
            body: JSON.stringify(content.body ?? { items: content.items })
        });
    }

    private async request<T>(url: string, init: RequestInit): Promise<T> {
        const response = await fetch(url, {
            ...init,
            credentials: "omit",
            redirect: "error",
            cache: "no-store",
            signal: AbortSignal.timeout(10000)
        });
        if (!response.ok) {
            const problem = await response.json().catch(() => null) as { detail?: string } | null;
            throw new Error(problem?.detail ?? `HTTP ${response.status}`);
        }
        return response.status === 204 ? undefined as T : response.json() as Promise<T>;
    }
}
