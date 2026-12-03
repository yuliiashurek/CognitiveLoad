"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.captureQuality = captureQuality;
function captureQuality(samples) {
    const times = samples.map(x => x.capturedAtEpochMs).filter((x) => Number.isFinite(x));
    const gaps = times.slice(1).map((x, i) => x - times[i]).sort((a, b) => a - b);
    const medianMs = gaps.length ? gaps[Math.floor(gaps.length / 2)] : null;
    const p90Ms = gaps.length ? gaps[Math.ceil(gaps.length * .9) - 1] : null;
    const validFraction = samples.length ? samples.filter(x => x.valid).length / samples.length : 0;
    return {
        sampleCount: samples.length,
        medianMs,
        p90Ms,
        validFraction,
        accepted: samples.length >= 30 && times.length === samples.length && gaps.every(x => x > 0)
            && medianMs !== null && medianMs <= 200 && p90Ms !== null && p90Ms <= 250 && validFraction >= .8
    };
}
