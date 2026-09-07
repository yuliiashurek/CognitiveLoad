export const POINTER_SAMPLE_INTERVAL_MS = 100;
export const NAVIGATION_CHECK_INTERVAL_MS = 500;

export class IntervalSampler {
    private lastSampleAt = Number.NEGATIVE_INFINITY;

    public constructor(private readonly intervalMs: number) {
        if (!Number.isFinite(intervalMs) || intervalMs <= 0) {
            throw new Error("Sampling interval must be greater than zero.");
        }
    }

    public shouldSample(timestamp: number): boolean {
        if (!Number.isFinite(timestamp) || timestamp - this.lastSampleAt < this.intervalMs) {
            return false;
        }

        this.lastSampleAt = timestamp;
        return true;
    }
}
