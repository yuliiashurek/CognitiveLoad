"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.pumpFrames = pumpFrames;
// Frame timestamps, not background window timers, determine acquisition cadence.
// The reader is configured with maxBufferSize=1; no stale backlog is interpolated.
async function pumpFrames(reader, active, intervalMs, observe) {
    let previous = -Infinity;
    try {
        for (;;) {
            const { value: frame, done } = await reader.read();
            if (done) {
                break;
            }
            try {
                if (!active()) {
                    previous = -Infinity;
                    continue;
                }
                if (frame.timestamp - previous < intervalMs * 1000) {
                    continue;
                }
                previous = frame.timestamp;
                await observe(frame);
            }
            finally {
                frame.close();
            }
        }
    }
    finally {
        reader.releaseLock();
    }
}
