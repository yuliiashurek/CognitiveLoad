import type { CalibratedPoint, RawGazeObservation, RuntimeStats } from "@cognitive-load/browser-gaze-core";
import type { CapturedBrowserEvent, CapturedDomFeatureSnapshot, HostedStatus } from "./hosted-model";

const SECRET_PATTERN = /\b(accessToken|sessionAccessToken|rawToken|producerCredential|credential|token)\b\s*[:=]\s*([^\s,;]+)/gi;

export function sanitizeDiagnosticText(value: unknown): string {
    return String(value).replace(SECRET_PATTERN, (_match, key: string) => `${key}=[redacted]`).slice(0, 800);
}

export class HostedDiagnostics {
    private readonly eventCounts = { click: 0, pointer: 0, scroll: 0 };
    private eventTotal = 0;
    private lastGazeAt = 0;
    private gazeFrames = 0;
    private eyeSequence = 0;
    private gazePosition: CalibratedPoint | null = null;
    private cameraValue = "";

    public constructor(private readonly root: HTMLElement, private readonly gazeDot: HTMLElement, private readonly overlay: HTMLElement) {
        this.required<HTMLInputElement>("#toggle-gaze-dot").addEventListener("change", event => {
            this.gazeDot.hidden = !(event.currentTarget as HTMLInputElement).checked || !this.gazePosition;
            this.log(`Gaze point ${this.gazeDot.hidden ? "hidden" : "visible"}`);
        });
        this.required<HTMLInputElement>("#toggle-debug-overlay").addEventListener("change", event => {
            this.overlay.hidden = !(event.currentTarget as HTMLInputElement).checked;
        });
    }

    public session(sessionId: string, executionId: string): void { this.set("session-id", sessionId); this.set("execution-id", executionId); }
    public lifecycle(value: string): void { this.set("lifecycle", value); this.log(`Lifecycle → ${value}`); }
    public camera(value: string): void { this.set("camera", value); if(value!==this.cameraValue){this.cameraValue=value;this.log(`Camera ${value}`);} }
    public calibration(value: string): void { this.set("calibration", value); this.log(value); }

    public browserStatus(value: HostedStatus): void {
        this.set("lifecycle", value.state); this.set("browser-stream", value.producerStreamId ?? "—");
        this.set("browser-outbox", `${value.queued} / ${value.retries}`);
        this.set("final-sequences", value.state === "sealed" ? `browser ${value.highestCommitted}; DOM ${value.highestSnapshotCommitted}` : "—");
        if (value.message) this.log(`Browser transport: ${value.message}`);
    }

    public browserEvent(value: CapturedBrowserEvent, sequence: number): void {
        this.eventTotal++; if (value.eventType in this.eventCounts) this.eventCounts[value.eventType as keyof typeof this.eventCounts]++;
        this.set("browser-events", `${this.eventTotal} / ${sequence}`);
        this.set("event-counts", `${this.eventCounts.click} · ${this.eventCounts.pointer} · ${this.eventCounts.scroll}`);
        this.set("last-event", value.eventType);
        if (value.eventType !== "pointer" || this.eventTotal % 10 === 0) this.log(`${value.eventType} event #${sequence}`);
    }

    public snapshot(value: CapturedDomFeatureSnapshot, sequence: number): void {
        this.set("snapshot-sequence", String(sequence)); this.set("snapshot-trigger", value.trigger); this.set("page-key", value.pageKey);
        this.set("extraction-duration", `${value.extractionDurationMs.toFixed(2)} ms`);
        this.log(`DOM snapshot #${sequence}: ${value.trigger}`);
    }

    public gazeStream(state: string, streamId?: string): void { if (streamId) this.set("eye-stream", streamId); this.log(`Eye stream ${state}`); }
    public gazeSample(sample: RawGazeObservation, calibrated: CalibratedPoint | null, sequence: number, stats: Readonly<RuntimeStats>): void {
        this.eyeSequence = sequence; this.gazeFrames++; this.set("eye-sequence", String(sequence));
        this.set("face", sample.valid ? `detected (${(sample.faceConfidence ?? 0).toFixed(2)})` : sample.invalidReason ?? "not detected");
        this.set("inference", `${sample.inferenceLatencyMs.toFixed(1)} ms`);
        this.set("yaw-pitch", sample.valid ? `${sample.yawRadians!.toFixed(3)} / ${sample.pitchRadians!.toFixed(3)}` : "—");
        this.gazePosition = calibrated;
        this.set("gaze-position", calibrated ? `${calibrated.x.toFixed(3)} / ${calibrated.y.toFixed(3)} · ${calibrated.zone3x3}` : "invalid");
        const elapsed = Math.max(1, performance.now() - stats.startedAt); const fps = stats.attempts * 1000 / elapsed;
        this.set("gaze-fps", `${fps.toFixed(1)} / ${stats.skipped}`);
        this.overlay.textContent = `face: ${sample.valid ? "yes" : "no"} · fps: ${fps.toFixed(1)} · x/y: ${calibrated ? `${calibrated.x.toFixed(2)}/${calibrated.y.toFixed(2)}` : "—"}`;
        if (calibrated) {
            this.gazeDot.style.left = `${calibrated.x * 100}%`; this.gazeDot.style.top = `${calibrated.y * 100}%`;
            this.gazeDot.hidden = !this.required<HTMLInputElement>("#toggle-gaze-dot").checked;
        }
        if (!this.lastGazeAt || performance.now() - this.lastGazeAt > 3000) { this.log(`Gaze #${sequence}: ${sample.valid ? calibrated?.zone3x3 ?? "raw" : sample.invalidReason}`); this.lastGazeAt = performance.now(); }
    }

    public batch(kind: string, accepted: number, duplicates: number): void {
        this.set("last-batch", `${kind}: ${accepted} accepted, ${duplicates} duplicate`); this.set("transport", "HTTP 200 / 0");
        this.log(`${kind} batch accepted: ${accepted}; duplicates: ${duplicates}`);
    }

    public log(message: unknown): void {
        const item = document.createElement("li"); item.textContent = `${new Date().toLocaleTimeString()} ${sanitizeDiagnosticText(message)}`;
        const list = this.required<HTMLOListElement>("#diagnostic-log"); list.append(item);
        while (list.children.length > 160) list.firstElementChild?.remove(); list.scrollTop = list.scrollHeight;
    }

    public get finalEyeSequence(): number { return this.eyeSequence; }
    private set(name: string, value: string): void { const element = this.root.querySelector<HTMLElement>(`[data-diagnostic="${name}"]`); if (element) element.textContent = sanitizeDiagnosticText(value); }
    private required<T extends Element>(selector: string): T { const value = this.root.querySelector<T>(selector); if (!value) throw new Error(`Missing diagnostics element: ${selector}`); return value; }
}
