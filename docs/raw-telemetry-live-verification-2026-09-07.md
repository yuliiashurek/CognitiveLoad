# Raw telemetry live verification — 2026-09-07

## Outcome

A real end-to-end run completed against local PostgreSQL with simultaneous browser and webcam gaze telemetry. Both streams were flushed and sealed before the interface execution and Session completed.

- Target: `https://developer.mozilla.org/en-US/docs/Web/API/MouseEvent`
- Session: `a93ab294-dfd9-4711-b0ff-23f6494a1dee`
- SessionInterfaceExecution: `80326696-007d-4dbd-9f0a-868e99856e6c`
- Execution status: Completed (`3`) at `2026-09-07 18:08:43.850 UTC`
- Session status: Completed (`2`) at `2026-09-07 18:08:43.884 UTC`
- CalibrationRun rows for the Session: 1
- Cross-Session calibration references: 0

## PostgreSQL evidence

| Producer | Stream | Rows | Sequence | Gaps | Duplicate IDs | Duplicate sequences | Incomplete |
|---|---|---:|---:|---:|---:|---:|---|
| Browser | `1452f6d6-76dd-426f-9389-b87d12cbbc9b` | 215 | 1–215 | 0 | 0 | 0 | false |
| EyeTracking | `0cdd7a2a-aa6f-4465-b88c-19c956a5e3fd` | 8,803 | 1–8,803 | 0 | 0 | 0 | true |

Both streams have status Sealed (`4`), and `HighestAcceptedSequence == FinalSequenceNumber` (215 and 8,803 respectively).

Timestamp ranges:

| Producer | Client wall-clock UTC | Server received UTC |
|---|---|---|
| Browser | `17:41:01.387` – `17:56:50.813` | `17:41:01.702` – `17:57:38.786` |
| EyeTracking | `17:46:20.142` – `17:57:31.408` | `17:46:20.913` – `18:07:48.897` |

For each stream, rows received after its `SealedAt`: 0. Rows received after execution completion: 0. There are 42 clock probes, 41 acknowledged; an unacknowledged probe remains explicit rather than being fabricated.

## Retry and recovery

- Browser committed-batch replay returned `duplicateCount = 27`; PostgreSQL retained one row per ID/sequence.
- Agent's deliberate gaze replay returned duplicates and no additional rows.
- During the final Agent flush, a Windows file move failed with `UnauthorizedAccessException`. The numeric outbox remained on disk and the credential was not stored with it.
- The Agent was hardened with retry-safe atomic artifact replacement, batch-file compaction and recovery of the saved immutable calibration artifact. After a fresh in-memory credential was supplied, it resumed the existing stream, flushed through sequence 8,803 and sealed it.
- The EyeTracking stream is conservatively marked `IsIncomplete = true`: after a process failure, the final interval between capture and durable numeric spooling cannot be proven complete, even though every persisted sequence 1–8,803 reached PostgreSQL without a gap.

## Final automated checks

- `dotnet build CognitiveLoad.sln --no-restore`: succeeded, 0 warnings, 0 errors.
- .NET tests: 50 passed, 0 failed (18 integration, 15 architecture/domain, 17 Tracking Agent).
- Browser extension tests: 13 passed, 0 failed.
- Browser extension production build: succeeded.

No Git commit was created pending review.
