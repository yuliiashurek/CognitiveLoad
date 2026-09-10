import type { DomFeatureTrigger } from "./dom-feature-model";

export const SNAPSHOT_DEBOUNCE_MS = 750;
export const SNAPSHOT_MAXIMUM_WAIT_MS = 3000;

const triggerPriority: Record<DomFeatureTrigger, number> = {
    "dom-mutation": 0,
    "viewport-change": 1,
    "document-ready": 2,
    "execution-start": 3,
    "spa-navigation": 4
};

export function selectHigherPriorityTrigger(
    current: DomFeatureTrigger | undefined,
    candidate: DomFeatureTrigger): DomFeatureTrigger {
    return current && triggerPriority[current] >= triggerPriority[candidate] ? current : candidate;
}

export class SnapshotScheduler {
    private debounceTimer: number | undefined;
    private maximumWaitTimer: number | undefined;
    private pendingTrigger: DomFeatureTrigger | undefined;
    private pendingForced = false;

    public constructor(
        private readonly capture: (trigger: DomFeatureTrigger, forced: boolean) => void | Promise<void>,
        private readonly debounceMilliseconds = SNAPSHOT_DEBOUNCE_MS,
        private readonly maximumWaitMilliseconds = SNAPSHOT_MAXIMUM_WAIT_MS) {
    }

    public schedule(trigger: DomFeatureTrigger, forced: boolean): void {
        this.pendingTrigger = selectHigherPriorityTrigger(this.pendingTrigger, trigger);
        this.pendingForced ||= forced;
        if (this.debounceTimer !== undefined) window.clearTimeout(this.debounceTimer);
        this.debounceTimer = window.setTimeout(() => void this.flush(), this.debounceMilliseconds);
        this.maximumWaitTimer ??= window.setTimeout(() => void this.flush(), this.maximumWaitMilliseconds);
    }

    public clear(): void {
        if (this.debounceTimer !== undefined) window.clearTimeout(this.debounceTimer);
        if (this.maximumWaitTimer !== undefined) window.clearTimeout(this.maximumWaitTimer);
        this.debounceTimer = undefined;
        this.maximumWaitTimer = undefined;
        this.pendingTrigger = undefined;
        this.pendingForced = false;
    }

    private async flush(): Promise<void> {
        if (!this.pendingTrigger) return;
        const trigger = this.pendingTrigger;
        const forced = this.pendingForced;
        this.pendingTrigger = undefined;
        this.pendingForced = false;
        if (this.debounceTimer !== undefined) window.clearTimeout(this.debounceTimer);
        if (this.maximumWaitTimer !== undefined) window.clearTimeout(this.maximumWaitTimer);
        this.debounceTimer = undefined;
        this.maximumWaitTimer = undefined;
        await this.capture(trigger, forced);
    }
}
