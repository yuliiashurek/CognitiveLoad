> Historical report (2026-09-02). The direct API transport described below was replaced by the web gateway; current routing and configuration are documented in [web-gateway-architecture.md](web-gateway-architecture.md).

# Raw telemetry ingestion checkpoint — 2026-09-02

## Status

Implementation, automated verification and one real simultaneous browser + webcam run are complete. Exact evidence from the local PostgreSQL is recorded in the [live verification report](raw-telemetry-live-verification-2026-09-07.md).

- Migration applied to real local PostgreSQL: `20260902182726_RawTelemetryIngestion`.
- PostgreSQL 18 Compose container healthy; HTTPS API `/health/ready` returned 200 with TLS validation enabled.
- Verified build: 0 warnings, 0 errors.
- Automated checks after recovery hardening: 50 .NET tests (18 PostgreSQL/Testcontainers integration, 15 architecture/domain, 17 Agent); 13 extension tests; TypeScript production build.
- No Git commit. No new NuGet dependency for ingestion.
- No metrics, fixations/saccades, cognitive-load formula, ML, datasets, camera frames or DOM snapshots.

## Final persistence structure

| New table | Scope / relationship |
|---|---|
| session_access_credentials | N:1 Session; SHA-256 only, expiry/revocation |
| telemetry_streams | N:1 SessionInterfaceExecution; composite execution + Session FK |
| telemetry_producer_credentials | N:1 TelemetryStream; hash only, write-only scope, expiry/revocation |
| telemetry_clock_epochs | N:1 TelemetryStream; immutable clock anchor |
| clock_probe_observations | N:1 epoch of the same stream; immutable acknowledged observation |
| calibration_runs | N:1 **Session**, not Stream; immutable calibration artifact |
| browser_telemetry_events | N:1 Browser stream and its document epoch |
| gaze_samples | N:1 EyeTracking stream + epoch; optional calibration artifact from **the same Session** |

`TelemetryStream.Id == ProducerStreamId`: one globally unique producer-selected UUID, not two independent identifiers.

Controlled SessionId duplication in streams/gaze exists only to enforce composite foreign keys:
- stream `(session_interface_execution_id, session_id)` → execution `(id, session_id)`;
- gaze `(telemetry_stream_id, session_id, producer_type)` → stream `(id, session_id, producer_type)`;
- gaze `(calibration_run_id, session_id)` → calibration `(id, session_id)`.

The only change to existing domain tables is execution alternate key `(id, session_id)`. Participant remains 1:1 with Session. Published definitions remain immutable under the existing domain logic.

Every new row has a UUID primary key. Important unique indexes:
- credential token hashes;
- event/sample `(telemetry_stream_id, sequence_number)`;
- one open stream per `(session_interface_execution_id, producer_type)`, filtered to Prepared/Active/Stopping.
All relationships use RESTRICT delete. Check constraints cover producer/status values, SHA-256 lengths, credential lifetime, write scope, positive sequences, clock monotonic nonnegativity, finite gaze/latency values, confidence [0,1], raw validity and calibrated nullable consistency, JSONB objects, schema version and stream sealing dates.

The read-only [verification SQL](../scripts/verify-telemetry.sql) prints the exact live FK/index/check definitions and telemetry aggregates, without credential values.

## Security

- Experiment token is bootstrap-only. Session creation atomically persists Participant, Session, executions and SessionAccessCredential, then returns the raw Session token once.
- Session token: cryptographically random 32 bytes, SHA-256 stored, 8-hour lifetime. Participant Web keeps it in tab-scoped sessionStorage and deletes the reusable Experiment token immediately after successful creation, before loading the plan.
- Every Session plan/lifecycle/producer-management route requires `Authorization: Bearer <session-token>`. SessionId alone no longer works.
- Producer tokens: independent random 32 bytes, SHA-256 only, 30-minute lifetime, scope `telemetry:write`; bound through the stream to Session, execution and producer type.
- Opaque credentials were chosen instead of JWT: straightforward DB-backed rotation, revocation and lifecycle checks without a signing-key/token-claims subsystem.
- Producers cannot control Session lifecycle or read raw datasets. They can register required metadata, send batches, get their own operational status and seal their stream.
- Producer credential rotation requires Session credential and revokes previous tokens for that stream.
- A producer token cannot be exchanged for a Session token or reusable Experiment token.
- Normal Session completion requires streams sealed. Abandonment revokes unsealed streams and marks them incomplete; it does not turn the active interface into Failed.
- Authorization/admission and lifecycle mutations lock Session → execution → stream consistently in PostgreSQL transactions, preventing acceptance/completion races.
- 401: missing/expired/revoked credential; 403: wrong scope/binding/origin/calibration Session; 409: identity/content/order/state conflict; 410: closed stream; 400: invalid payload; 413: oversized body; 429: rate limit.
- API max batch body 512 KiB, calibration metadata 1 MiB; batch 1–500 items; 600 telemetry requests/minute per source IP. These are initial engineering limits.
- No raw token in URL, logs, numeric reports or outbox. Public/telemetry responses are no-store.
- **Admin authentication remains absent by the earlier checkpoint scope. This is a local-development system, not a secure public deployment.** Production also needs HTTPS Participant Web, real admin authorization, retention/consent policy and deployment hardening. sessionStorage is not protection against XSS.

## Extension

Protocol v2, manifest v0.3.0:
- own API `https://localhost:7234`, strict code-side origin and path construction;
- static host permission `https://localhost/*`. Chrome match patterns cannot constrain port, so the manifest grants localhost HTTPS while code pins port 7234. Production build must replace **both** the constant and manifest with its API hostname;
- target origins still require runtime optional permission. No tabs/history/cookies/webNavigation permission and no <all_urls>;
- new alarms permission provides 30-second MV3 wakeups; minimum Chrome version 120;
- token and numeric queue in trusted-only chrome.storage.session (never exposed to content script or GET_STATE);
- browser restart clears that session store: an interrupted browser run needs a new connection; full browser-crash durable storage is not claimed;
- serialized sequence/queue changes survive worker suspension; network calls run outside the capture lock;
- bounded queue: 2,000 events or 2 MiB plus at most 1,000 immutable document anchors and a 200-event preview;
- one request at a time, up to 50 events/batch, nominal 1-second flush; timers are best-effort and a sleeping worker's alarm fallback is 30 seconds;
- transient network/5xx/429 exponential jittered retry to 30 seconds, retaining exact item IDs/content; terminal 4xx stops acquisition and surfaces an error;
- on overflow newest events are explicitly dropped, a drop counter increases and seal marks the stream incomplete; existing unacknowledged items are not silently evicted;
- producerStreamId persists through navigation; documentInstanceId/clock epoch changes per document; sequence is monotonic for the stream;
- raw DOM id/text/value/query/fragment are not collected. pageKey is hashed normalized pathname, elementInstanceId is document-local. Hashing is pseudonymization, not proof that a path can never be guessed.
- server validates payload allowlist and experiment target origin.
- “Verify committed browser batch retry” re-sends the last acknowledged batch before seal. It must return acceptedCount=0, duplicateCount>0.

## Tracking Agent

Start the temporary interactive bootstrap:

```powershell
./scripts/start-telemetry-agent.ps1 -ScreenWidth 1536 -ScreenHeight 864 -ScreenX 0 -ScreenY 0
```

Use the actual calibration canvas/monitor dimensions and origin. This does **not** change the gaze model or QC thresholds.

Participant Web generates an EyeTracking connection bundle. Paste it into the Agent's **hidden console input**, not a command argument. Input is memory-only; after process restart a new connection is required. This is technical bootstrap, not final UX; future pairing/deep link replaces it.

- Calibration is completed before opening the interface; it is registered under Session.
- Another stream in the same running Agent + Session reuses the artifact/model. New calibration makes a new immutable ID; no old sample is rewritten.
- Artifact stores model SHA-256/ID, preprocessing version, feature order, coefficients, screen size/origin, mirror flag, observations and QC/validation metadata.
- Existing standalone spike remains available with TelemetryEnabled=false.
- Capture/inference, numeric disk spooling and HTTP transport are separate loops. No network wait blocks the calibration display event pump.
- Raw yaw/pitch radians, face-detector confidence (not calibrated gaze accuracy), validity/reason, frame sequence and inference latency are typed columns.
- Calibrated coordinates are separate **unclamped normalized** predictions; outside-screen values are retained, calibrated validity is false and zones are null. Pixels can be reconstructed using the artifact canvas dimensions; cross-monitor/CSS viewport alignment still needs care.
- Camera frames never enter the outbox or HTTP contract.
- Numeric spool under `artifacts/telemetry-outbox/<stream-id>`, excluded from Git: atomic file replacement/fsync, persisted epoch/artifact metadata, 100-sample batch files, 50 MiB disk limit, bounded 2,000-sample pending memory queue. A separate worker spools at 500 ms intervals.
- Crash can lose the final unspooled acquisition interval. Restart is conservatively marked incomplete; persisted IDs/sequences are reused. The last committed batch and watermark contain numeric data only.
- HTTP batches at up to 100 samples, nominal maximum interval 1 second, retry with backoff/jitter. Full pending queue pauses acquisition rather than unbounded memory growth.
- Every live run deliberately replays its first committed gaze batch once, checking acceptedCount=0 and duplicateCount=batch length.
- Heartbeats expose wait/continue/stop. On stop: disable capture atomically, flush all queued rows, seal at the highest committed sequence, then let Participant Web complete the execution.
- A stopped/crashed producer that cannot flush keeps completion blocked; restart/reconnect to flush, or explicitly abandon the Session. No silent forced success.

## Time and synchronization semantics

Each event/sample stores producer stream, sequence, client wall UTC, client monotonic microseconds + epoch, and server admission/received UTC. Timestamp precision in PostgreSQL is microseconds; epoch/probe replay comparisons normalize .NET 100ns ticks to that precision.

Browser epoch = document/performance.timeOrigin; Agent epoch = producer process clock registration using Stopwatch. Monotonic timestamps are **not comparable across different epochs/producers**. Browser wall time uses Date.now, not timeOrigin + performance.now.

Clock probes record client send wall/monotonic, server receive/reply-construction timestamps, and client receive wall/monotonic acknowledgement. Browser probes run in the document clock through the worker; Agent probes use its Stopwatch epoch. Nominal interval 30 seconds. Lost probes remain visibly unacknowledged.

Server timestamps are application processing observations, not hardware packet timestamps. Reply-construction precedes transaction commit/HTTP transmission; RTT bounds include middleware/locking/commit/extension relay delay. Records permit later offset/drift/uncertainty estimates; no clock equality or precise synchronization is claimed.

## Idempotency and ordering

Items have immutable IDs and unique stream/sequence. A retry succeeds only for exactly matching identity and canonical content hash; conflict returns 409. A batch commits atomically. Incoming sequences must strictly increase within a batch; unseen sequences cannot be below/equal to committed watermark. Gaps are accepted but mark the stream incomplete. This assumes one ordered uploader per stream, not arbitrary late gap filling.

After seal/completion **all new batches are rejected**, including full replay after seal; seal itself is idempotent for the same final sequence. Replay verification must happen before seal. Concurrent identical batches serialize and produce one accepted row plus one duplicate acknowledgement.

## Endpoint inventory

Session credential:
- existing GET /api/public/sessions/{sessionId} and all existing lifecycle POSTs;
- GET /api/public/sessions/{sessionId}/telemetry-streams;
- POST /api/public/sessions/{sessionId}/interfaces/{executionId}/telemetry-streams;
- POST /api/public/sessions/{sessionId}/telemetry-streams/{streamId}/credentials;
- POST /api/public/sessions/{sessionId}/interfaces/{executionId}/telemetry-stop.

Producer credential, all POST under /api/telemetry/streams/{streamId}:
- heartbeat;
- epochs;
- clock-probes;
- clock-probes/{probeId}/ack;
- calibration-runs (EyeTracking only, Session-scoped artifact);
- browser-batches;
- gaze-batches;
- seal.

## Real manual verification — COMPLETE

1. Run PostgreSQL, API HTTPS7234 and Participant Web HTTP5297. Trust only the local development certificate; do not disable TLS checking.
2. Rebuild and reload the unpacked extension, confirm v0.3.0 and protocol2. A previous pre-ingestion Session has no Session credential; create a fresh one.
3. Create a published experiment with a safe HTTPS target supporting scroll/click, using admin API or `scripts/create-manual-telemetry-experiment.ps1 -TargetUrl <safe-demo-url>`.
4. Open participant link, check fragment removal, create Session, detect extension, grant target origin permission.
5. Generate EyeTracking bundle, paste into Agent, clear bundle/clipboard, complete calibration; Agent reports ready.
6. Start/open target; start the task; interact with mouse, click and scroll while Agent is collecting. Return to Participant Web.
7. Verify committed browser batch retry before stopping; capture numeric acknowledgement. Agent logs its numeric gaze replay acknowledgement.
8. Complete task, click stop/flush/seal/finish. Keep both producers running until both are sealed.
9. Run `Get-Content scripts/verify-telemetry.sql -Raw | docker compose exec -T postgres psql -U cognitive_load -d cognitive_load -v ON_ERROR_STOP=1`.
10. Record Session/execution IDs, two stream IDs/types, per-stream counts/sequence ranges/timestamp ranges, zero duplicate rows, zero rows received after seal/completion. Re-send a new batch with still-valid producer credential after closure and record 410.

The checklist was completed on 2026-09-07 using MDN's HTTPS MouseEvent page. Browser and webcam telemetry were captured simultaneously, retried idempotently, flushed, sealed and followed by automatic execution/Session completion. See the [evidence report](raw-telemetry-live-verification-2026-09-07.md) for identifiers, database counts, timestamp ranges and the recovery caveat.
