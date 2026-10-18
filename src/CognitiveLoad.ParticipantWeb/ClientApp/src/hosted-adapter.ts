import {
    BrowserTracker,
    createDomFeatureFingerprint,
    type BrowserTrackerCallbacks,
    type CapturedBrowserEvent,
    type CapturedDomFeatureSnapshot
} from "@cognitive-load/browser-tracking-core";
import type { HostedTransport } from "./hosted-api";
import type { HostedOutboxStore } from "./hosted-indexeddb";
import {
    BATCH_SIZE,
    type HostedOutboxMetadata,
    type HostedRunnerCallbacks,
    type ProducerConnection,
    type SessionCredential,
    type SessionInterface
} from "./hosted-model";
import { retryDelay } from "./hosted-outbox";

class SerializedExecutor {
    private tail: Promise<void> = Promise.resolve();

    public run<T>(operation: () => Promise<T> | T): Promise<T> {
        const result = this.tail.then(operation, operation);
        this.tail = result.then(() => undefined, () => undefined);
        return result;
    }
}

export class HostedTelemetryAdapter {
    private readonly executor = new SerializedExecutor();
    private state: HostedOutboxMetadata | undefined;
    private connection: ProducerConnection | undefined;
    private tracker: TrackerHandle | undefined;
    private pumpPromise: Promise<void> | undefined;
    private pumpTimer: ReturnType<typeof globalThis.setInterval> | undefined;
    private retryTimer: ReturnType<typeof globalThis.setTimeout> | undefined;
    private lastDocumentInstanceId: string | undefined;
    private lastPageContext: { origin: string; pageKey: string } | undefined;

    public constructor(
        private readonly credential: SessionCredential,
        private readonly execution: SessionInterface,
        private readonly interactionRoot: Element,
        private readonly featureRoot: Element,
        private readonly outbox: HostedOutboxStore,
        private readonly transport: HostedTransport,
        private readonly callbacks: HostedRunnerCallbacks,
        private readonly trackerFactory: TrackerFactory = createBrowserTracker) { }

    public get currentState(): Readonly<HostedOutboxMetadata> | undefined {
        return this.state;
    }

    public async start(): Promise<void> {
        this.state = await this.outbox.initialize(this.credential.sessionId, this.execution.executionId);
        if (this.state.sealed)
            throw new Error("This Hosted telemetry stream is already sealed.");
        if (this.state.stopping)
            throw new Error("This Hosted run was interrupted while stopping and cannot resume automatically.");

        this.notify("preparing");
        const streams = await this.transport.listStreams(this.credential);
        const open = streams.find(stream => stream.sessionInterfaceExecutionId === this.execution.executionId
            && stream.producerType === "Browser" && !["Sealed", "Revoked"].includes(stream.status));
        if (open) {
            this.state = await this.outbox.adoptStream(open.producerStreamId);
            this.connection = await this.transport.rotateStream(this.credential, open.producerStreamId);
            this.state = await this.outbox.reconcile(
                open.highestAcceptedSequence,
                open.highestAcceptedDomSnapshotSequence ?? 0);
        } else {
            this.connection = await this.transport.registerStream(
                this.credential,
                this.execution.executionId,
                this.state.producerStreamId);
        }

        if (this.execution.status === 1)
            await this.transport.startExecution(this.credential, this.execution.executionId);
        else if (this.execution.status !== 2)
            throw new Error("Interface execution is not available for Hosted capture.");

        const tracker = await this.trackerFactory({
            onBrowserEvent: captured => this.capture(captured),
            onDomFeatureSnapshot: snapshot => this.captureSnapshot(snapshot)
        }, this.interactionRoot, this.featureRoot);
        this.tracker = tracker;
        tracker.start("execution-start");
        this.pumpTimer = globalThis.setInterval(() => void this.pump(), 1000);
        this.notify("capturing");
    }

    public capture(captured: CapturedBrowserEvent): Promise<void> {
        return this.executor.run(async () => {
            if (!this.state || this.state.stopping || this.state.sealed) return;
            this.lastDocumentInstanceId = captured.documentInstanceId;
            if (typeof captured.payload.origin === "string" && typeof captured.payload.pageKey === "string")
                this.lastPageContext = { origin: captured.payload.origin, pageKey: captured.payload.pageKey };
            const logicalStateId = typeof this.interactionRoot.getAttribute === "function"
                ? this.interactionRoot.getAttribute("data-logical-state-id") : null;
            const scoped = logicalStateId
                ? { ...captured, payload: { ...captured.payload, logicalStateId } }
                : captured;
            this.state = await this.outbox.enqueue(scoped);
            this.callbacks.onBrowserEvent?.(scoped, this.state.nextSequenceNumber - 1);
            this.notify("capturing");
            void this.pump();
        });
    }

    public captureSemantic(eventType: CapturedBrowserEvent["eventType"], payload: Record<string, unknown> = {}): Promise<void> {
        if (!this.lastDocumentInstanceId || !this.lastPageContext) return Promise.resolve();
        return this.capture({
            eventType,
            documentInstanceId: this.lastDocumentInstanceId,
            clientTimestamp: {
                unixTimeMs: Date.now(),
                timeOriginMs: performance.timeOrigin,
                monotonicOffsetMs: performance.now()
            },
            payload: { ...this.lastPageContext, ...payload }
        });
    }

    public captureSnapshot(captured: CapturedDomFeatureSnapshot): Promise<void> {
        return this.executor.run(async () => {
            if (!this.state || this.state.stopping || this.state.sealed) return;
            const fingerprint = await createDomFeatureFingerprint(captured);
            this.state = await this.outbox.enqueueSnapshot(captured, fingerprint);
            this.callbacks.onDomFeatureSnapshot(
                captured,
                this.state.nextSnapshotSequenceNumber - 1);
            this.notify("capturing");
            void this.pump();
        });
    }

    public async replayLastBatch(): Promise<number> {
        if (!this.connection || !this.state || this.state.lastBatch.length === 0)
            throw new Error("No committed batch is available for replay.");
        const acknowledgement = await this.transport.sendBrowserBatch(
            this.connection,
            this.state.lastBatch);
        return acknowledgement.duplicateCount;
    }

    public async replayLastSnapshotBatch(): Promise<number> {
        if (!this.connection || !this.state || this.state.lastSnapshotBatch.length === 0)
            throw new Error("No committed DOM snapshot batch is available for replay.");
        const acknowledgement = await this.transport.sendDomFeatureBatch(
            this.connection,
            this.state.lastSnapshotBatch);
        return acknowledgement.duplicateCount;
    }

    public async stopFlushSealAndComplete(): Promise<void> {
        await this.stopFlushSeal();
        await this.completeExecution();
    }

    public async stopFlushSeal(): Promise<void> {
        if (!this.connection || !this.tracker || !this.state)
            throw new Error("Hosted capture has not started.");
        await this.transport.requestStop(this.credential, this.execution.executionId);
        this.tracker.stop();
        this.tracker = undefined;
        await this.executor.run(async () => {
            this.state = await this.outbox.setStopping();
        });
        this.clearTimers();
        this.notify("stopping");
        await this.flush();
        await this.transport.seal(
            this.connection,
            this.state.highestCommitted,
            this.state.dropped > 0,
            this.state.highestSnapshotCommitted,
            this.state.droppedSnapshots > 0);
        this.state = await this.outbox.setSealed();
        this.connection = undefined;
        this.notify("sealed");
    }

    public completeExecution(): Promise<import("./hosted-model").SessionPlan> {
        return this.transport.completeExecution(this.credential, this.execution.executionId);
    }

    public async flush(): Promise<void> {
        let consecutiveFailures = 0;
        while (this.state && (this.state.queuedCount > 0 || this.state.queuedSnapshotCount > 0)) {
            try {
                await this.pump(true);
                consecutiveFailures = 0;
            } catch {
                consecutiveFailures++;
                if (consecutiveFailures >= 5)
                    throw new Error("Hosted telemetry flush failed after five attempts.");
                const wait = Math.max(0, this.state.retryAt - Date.now());
                await new Promise(resolve => globalThis.setTimeout(resolve, Math.min(wait, 1000)));
            }
        }
    }

    private pump(force = false): Promise<void> {
        if (this.pumpPromise) return this.pumpPromise;
        this.pumpPromise = this.pumpCore(force).finally(() => { this.pumpPromise = undefined; });
        return this.pumpPromise;
    }

    private async pumpCore(force: boolean): Promise<void> {
        if (!this.connection || !this.state || this.state.sealed
            || (this.state.queuedCount === 0 && this.state.queuedSnapshotCount === 0)) return;
        if (!force && Date.now() < this.state.retryAt) return;
        const batch = await this.outbox.getBatch(BATCH_SIZE);
        const snapshotBatch = await this.outbox.getSnapshotBatch(BATCH_SIZE);
        if (batch.length === 0 && snapshotBatch.length === 0) return;
        try {
            for (const epochId of new Set([
                ...batch.map(item => item.clockEpochId),
                ...snapshotBatch.map(item => item.clockEpochId)
            ])) {
                const epoch = await this.outbox.getEpoch(epochId);
                if (epoch) await this.transport.registerEpoch(this.connection, epoch);
            }
            if (batch.length > 0) {
                const acknowledgement = await this.transport.sendBrowserBatch(this.connection, batch);
                this.callbacks.onBatch?.("browser", acknowledgement.acceptedCount, acknowledgement.duplicateCount);
                this.state = await this.outbox.acknowledge(
                    batch,
                    acknowledgement.highestAcceptedSequence);
            }
            if (snapshotBatch.length > 0) {
                const acknowledgement = await this.transport.sendDomFeatureBatch(this.connection, snapshotBatch);
                this.callbacks.onBatch?.("dom", acknowledgement.acceptedCount, acknowledgement.duplicateCount);
                this.state = await this.outbox.acknowledgeSnapshots(
                    snapshotBatch,
                    acknowledgement.highestAcceptedSnapshotSequence);
            }
            this.notify(this.state.stopping ? "stopping" : "capturing");
            if (this.state.queuedCount > 0 || this.state.queuedSnapshotCount > 0) void this.pump();
        } catch (error) {
            const failures = this.state.failures + 1;
            const delay = retryDelay(failures);
            this.state = await this.outbox.recordFailure(failures, Date.now() + delay);
            this.notify("error", error instanceof Error ? error.message : "Telemetry transport failed.");
            if (force) throw error;
            if (this.retryTimer !== undefined) globalThis.clearTimeout(this.retryTimer);
            this.retryTimer = globalThis.setTimeout(() => void this.pump(), delay);
        }
    }

    private notify(state: "preparing" | "capturing" | "stopping" | "sealed" | "error", message?: string): void {
        const current = this.state;
        this.callbacks.onStatus({
            state,
            queued: current?.queuedCount ?? 0,
            highestCommitted: current?.highestCommitted ?? 0,
            dropped: current?.dropped ?? 0,
            queuedSnapshots: current?.queuedSnapshotCount ?? 0,
            highestSnapshotCommitted: current?.highestSnapshotCommitted ?? 0,
            droppedSnapshots: current?.droppedSnapshots ?? 0,
            producerStreamId: current?.producerStreamId,
            retries: current?.failures ?? 0,
            message
        });
    }

    private clearTimers(): void {
        if (this.pumpTimer !== undefined) globalThis.clearInterval(this.pumpTimer);
        if (this.retryTimer !== undefined) globalThis.clearTimeout(this.retryTimer);
        this.pumpTimer = undefined;
        this.retryTimer = undefined;
    }
}

export interface TrackerHandle {
    start(initialSnapshotTrigger?: "document-ready" | "execution-start"): void;
    stop(): void;
}

export type TrackerFactory = (
    callbacks: BrowserTrackerCallbacks,
    interactionRoot: Element,
    featureRoot: Element) => Promise<TrackerHandle>;

async function createBrowserTracker(
    callbacks: BrowserTrackerCallbacks,
    interactionRoot: Element,
    featureRoot: Element): Promise<TrackerHandle> {
    return BrowserTracker.create(callbacks, { interactionRoot, featureRoot });
}
