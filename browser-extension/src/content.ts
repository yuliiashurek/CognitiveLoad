import {
    BrowserTracker,
    type CapturedBrowserEvent,
    type CapturedDomFeatureSnapshot,
    type DomFeatureTrigger
} from "@cognitive-load/browser-tracking-core";

let tracker: BrowserTracker | undefined;
let clockProbeTimeout: number | undefined;
let clockProbeInterval: number | undefined;

chrome.runtime.onMessage.addListener(message => {
    if (message?.type === "STOP_CAPTURE") stopCapture();
});

void initialize();

async function initialize(): Promise<void> {
    tracker = await BrowserTracker.create({
        onBrowserEvent: publishBrowserEvent,
        onDomFeatureSnapshot: publishDomFeatureSnapshot
    });

    const attachResponse = await sendMessage({
        type: "CONTENT_ATTACH",
        documentInstanceId: tracker.documentInstanceId
    });
    if (attachResponse?.accepted !== true) {
        tracker = undefined;
        return;
    }

    const initialSnapshotTrigger: DomFeatureTrigger = attachResponse.initialDomFeatureTrigger === "execution-start"
        ? "execution-start"
        : "document-ready";
    tracker.start(initialSnapshotTrigger);
    clockProbeTimeout = window.setTimeout(() => void probeClock(), 1500);
    clockProbeInterval = window.setInterval(() => void probeClock(), 30000);
}

function publishBrowserEvent(event: CapturedBrowserEvent): void {
    void sendMessage({ type: "CAPTURE_EVENT", ...event });
}

function publishDomFeatureSnapshot(snapshot: CapturedDomFeatureSnapshot): void {
    void sendMessage({ type: "DOM_FEATURE_SNAPSHOT", snapshot });
}

async function probeClock(): Promise<void> {
    if (!tracker) return;
    try {
        const id = crypto.randomUUID();
        const documentInstanceId = tracker.documentInstanceId;
        const response = await sendMessage({
            type: "CLOCK_PROBE",
            id,
            documentInstanceId,
            clientSentAt: new Date().toISOString(),
            clientSentMonotonicUs: Math.round(performance.now() * 1000)
        });
        const clientReceivedAt = new Date().toISOString();
        const clientReceivedMonotonicUs = Math.round(performance.now() * 1000);
        if (response?.ok) {
            await sendMessage({
                type: "CLOCK_ACK",
                id,
                documentInstanceId,
                clientReceivedAt,
                clientReceivedMonotonicUs
            });
        }
    } catch {
        // A lost probe remains explicitly unacknowledged; no fabricated clock offset.
    }
}

function stopCapture(): void {
    tracker?.stop();
    tracker = undefined;
    if (clockProbeTimeout !== undefined) window.clearTimeout(clockProbeTimeout);
    if (clockProbeInterval !== undefined) window.clearInterval(clockProbeInterval);
    clockProbeTimeout = undefined;
    clockProbeInterval = undefined;
}

async function sendMessage(message: unknown): Promise<Record<string, unknown> | null> {
    try {
        return await chrome.runtime.sendMessage(message) as Record<string, unknown>;
    } catch {
        return null;
    }
}
