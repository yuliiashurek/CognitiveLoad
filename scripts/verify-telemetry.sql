-- Read-only verification. Numeric values only; never select credential hashes or tokens.
SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId";
SELECT tablename FROM pg_tables WHERE schemaname = 'public' ORDER BY tablename;
SELECT conrelid::regclass AS table_name, conname, contype, pg_get_constraintdef(oid) AS definition
FROM pg_constraint WHERE connamespace = 'public'::regnamespace ORDER BY 1, 3, 2;
SELECT tablename, indexname, indexdef FROM pg_indexes WHERE schemaname = 'public' ORDER BY 1, 2;

SELECT s.id, s.session_id, s.session_interface_execution_id, s.producer_type, s.status,
       s.highest_accepted_sequence, s.final_sequence_number, s.is_incomplete,
       s.registered_at, s.started_at, s.stop_requested_at, s.sealed_at, e.finished_at
FROM telemetry_streams s JOIN session_interface_executions e ON e.id = s.session_interface_execution_id
ORDER BY s.registered_at;

WITH records AS (
    SELECT 'browser' AS kind, id, telemetry_stream_id, sequence_number, client_wall_clock_at,
           client_monotonic_microseconds, server_received_at FROM browser_telemetry_events
    UNION ALL
    SELECT 'gaze', id, telemetry_stream_id, sequence_number, client_wall_clock_at,
           client_monotonic_microseconds, server_received_at FROM gaze_samples
)
SELECT r.kind, r.telemetry_stream_id, count(*) AS record_count,
       min(r.sequence_number) AS first_sequence, max(r.sequence_number) AS last_sequence,
       count(*) - count(DISTINCT r.id) AS duplicate_ids,
       count(*) - count(DISTINCT r.sequence_number) AS duplicate_sequences,
       min(r.client_wall_clock_at) AS first_client_wall, max(r.client_wall_clock_at) AS last_client_wall,
       min(r.server_received_at) AS first_received, max(r.server_received_at) AS last_received,
       count(*) FILTER (WHERE r.server_received_at > s.sealed_at) AS received_after_seal,
       count(*) FILTER (WHERE r.server_received_at > e.finished_at) AS received_after_completion
FROM records r JOIN telemetry_streams s ON s.id = r.telemetry_stream_id
JOIN session_interface_executions e ON e.id = s.session_interface_execution_id
GROUP BY r.kind, r.telemetry_stream_id ORDER BY 1, 2;

SELECT g.telemetry_stream_id, g.calibration_run_id, count(*) AS samples,
       count(*) FILTER (WHERE g.session_id <> c.session_id) AS cross_session_calibrations
FROM gaze_samples g LEFT JOIN calibration_runs c ON c.id = g.calibration_run_id
GROUP BY 1, 2;
SELECT telemetry_stream_id, clock_epoch_id, count(*) AS probes,
       count(client_received_at) AS acknowledged_probes FROM clock_probe_observations GROUP BY 1, 2;
