using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RawTelemetryIngestion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_session_interface_executions_id_session_id",
                table: "session_interface_executions",
                columns: new[] { "id", "session_id" });

            migrationBuilder.CreateTable(
                name: "calibration_runs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    model_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    gaze_model_id = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    gaze_model_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    artifact_json = table.Column<string>(type: "jsonb", nullable: false),
                    content_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    client_created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    server_received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_calibration_runs", x => x.id);
                    table.UniqueConstraint("AK_calibration_runs_id_session_id", x => new { x.id, x.session_id });
                    table.CheckConstraint("ck_calibration_artifact", "jsonb_typeof(artifact_json) = 'object'");
                    table.CheckConstraint("ck_calibration_sha", "gaze_model_sha256 ~ '^[a-f0-9]{64}$'");
                    table.ForeignKey(
                        name: "FK_calibration_runs_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "session_access_credentials",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_session_access_credentials", x => x.id);
                    table.CheckConstraint("ck_session_credential_expiry", "expires_at > created_at");
                    table.CheckConstraint("ck_session_credential_hash", "octet_length(token_hash) = 32");
                    table.ForeignKey(
                        name: "FK_session_access_credentials_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "telemetry_streams",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_interface_execution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producer_type = table.Column<short>(type: "smallint", nullable: false),
                    producer_version = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    schema_version = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    stop_requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sealed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    highest_accepted_sequence = table.Column<long>(type: "bigint", nullable: false),
                    final_sequence_number = table.Column<long>(type: "bigint", nullable: true),
                    is_incomplete = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_telemetry_streams", x => x.id);
                    table.UniqueConstraint("AK_telemetry_streams_id_producer_type", x => new { x.id, x.producer_type });
                    table.UniqueConstraint("AK_telemetry_streams_id_session_id_producer_type", x => new { x.id, x.session_id, x.producer_type });
                    table.CheckConstraint("ck_stream_dates", "(started_at IS NULL OR started_at >= registered_at) AND (sealed_at IS NULL OR sealed_at >= registered_at)");
                    table.CheckConstraint("ck_stream_sealed", "(status IN (4,5)) = (sealed_at IS NOT NULL)");
                    table.CheckConstraint("ck_stream_sequence", "highest_accepted_sequence >= 0 AND (final_sequence_number IS NULL OR final_sequence_number = highest_accepted_sequence)");
                    table.CheckConstraint("ck_stream_status", "status IN (1,2,3,4,5)");
                    table.CheckConstraint("ck_stream_type", "producer_type IN (1,2)");
                    table.ForeignKey(
                        name: "FK_telemetry_streams_session_interface_executions_session_inte~",
                        columns: x => new { x.session_interface_execution_id, x.session_id },
                        principalTable: "session_interface_executions",
                        principalColumns: new[] { "id", "session_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "telemetry_clock_epochs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    telemetry_stream_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    client_wall_clock_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    client_monotonic_microseconds = table.Column<long>(type: "bigint", nullable: false),
                    time_origin_unix_ms = table.Column<double>(type: "double precision", nullable: true),
                    server_received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_telemetry_clock_epochs", x => x.id);
                    table.UniqueConstraint("AK_telemetry_clock_epochs_id_telemetry_stream_id", x => new { x.id, x.telemetry_stream_id });
                    table.CheckConstraint("ck_epoch_monotonic", "client_monotonic_microseconds >= 0");
                    table.ForeignKey(
                        name: "FK_telemetry_clock_epochs_telemetry_streams_telemetry_stream_id",
                        column: x => x.telemetry_stream_id,
                        principalTable: "telemetry_streams",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "telemetry_producer_credentials",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    telemetry_stream_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    scope = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_telemetry_producer_credentials", x => x.id);
                    table.CheckConstraint("ck_producer_expiry", "expires_at > created_at");
                    table.CheckConstraint("ck_producer_hash", "octet_length(token_hash) = 32");
                    table.CheckConstraint("ck_producer_scope", "scope = 'telemetry:write'");
                    table.ForeignKey(
                        name: "FK_telemetry_producer_credentials_telemetry_streams_telemetry_~",
                        column: x => x.telemetry_stream_id,
                        principalTable: "telemetry_streams",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "browser_telemetry_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    telemetry_stream_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producer_type = table.Column<short>(type: "smallint", nullable: false),
                    sequence_number = table.Column<long>(type: "bigint", nullable: false),
                    clock_epoch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_instance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_wall_clock_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    client_monotonic_microseconds = table.Column<long>(type: "bigint", nullable: false),
                    server_received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    event_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    schema_version = table.Column<int>(type: "integer", nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    content_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_browser_telemetry_events", x => x.id);
                    table.CheckConstraint("ck_browser_payload", "jsonb_typeof(payload) = 'object'");
                    table.CheckConstraint("ck_browser_schema", "schema_version = 1");
                    table.CheckConstraint("ck_browser_sequence", "sequence_number > 0 AND client_monotonic_microseconds >= 0");
                    table.CheckConstraint("ck_browser_type", "producer_type = 1");
                    table.ForeignKey(
                        name: "FK_browser_telemetry_events_telemetry_clock_epochs_clock_epoch~",
                        columns: x => new { x.clock_epoch_id, x.telemetry_stream_id },
                        principalTable: "telemetry_clock_epochs",
                        principalColumns: new[] { "id", "telemetry_stream_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_browser_telemetry_events_telemetry_streams_telemetry_stream~",
                        columns: x => new { x.telemetry_stream_id, x.producer_type },
                        principalTable: "telemetry_streams",
                        principalColumns: new[] { "id", "producer_type" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "clock_probe_observations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    telemetry_stream_id = table.Column<Guid>(type: "uuid", nullable: false),
                    clock_epoch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    client_sent_monotonic_us = table.Column<long>(type: "bigint", nullable: false),
                    server_received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    server_sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    client_received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    client_received_monotonic_us = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_clock_probe_observations", x => x.id);
                    table.CheckConstraint("ck_probe_monotonic", "client_sent_monotonic_us >= 0 AND (client_received_monotonic_us IS NULL OR client_received_monotonic_us >= client_sent_monotonic_us)");
                    table.ForeignKey(
                        name: "FK_clock_probe_observations_telemetry_clock_epochs_clock_epoch~",
                        columns: x => new { x.clock_epoch_id, x.telemetry_stream_id },
                        principalTable: "telemetry_clock_epochs",
                        principalColumns: new[] { "id", "telemetry_stream_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "gaze_samples",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    telemetry_stream_id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producer_type = table.Column<short>(type: "smallint", nullable: false),
                    sequence_number = table.Column<long>(type: "bigint", nullable: false),
                    clock_epoch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_wall_clock_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    client_monotonic_microseconds = table.Column<long>(type: "bigint", nullable: false),
                    server_received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    frame_sequence_number = table.Column<long>(type: "bigint", nullable: false),
                    gaze_yaw_radians = table.Column<double>(type: "double precision", nullable: true),
                    gaze_pitch_radians = table.Column<double>(type: "double precision", nullable: true),
                    face_confidence = table.Column<double>(type: "double precision", nullable: true),
                    raw_is_valid = table.Column<bool>(type: "boolean", nullable: false),
                    invalid_reason = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    inference_latency_ms = table.Column<double>(type: "double precision", nullable: false),
                    calibration_run_id = table.Column<Guid>(type: "uuid", nullable: true),
                    screen_x_normalized = table.Column<double>(type: "double precision", nullable: true),
                    screen_y_normalized = table.Column<double>(type: "double precision", nullable: true),
                    calibrated_is_valid = table.Column<bool>(type: "boolean", nullable: true),
                    zone2x2 = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    zone3x3 = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    content_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gaze_samples", x => x.id);
                    table.CheckConstraint("ck_finite_gaze_pitch_radians", "gaze_pitch_radians IS NULL OR (gaze_pitch_radians > '-Infinity'::float8 AND gaze_pitch_radians < 'Infinity'::float8)");
                    table.CheckConstraint("ck_finite_gaze_yaw_radians", "gaze_yaw_radians IS NULL OR (gaze_yaw_radians > '-Infinity'::float8 AND gaze_yaw_radians < 'Infinity'::float8)");
                    table.CheckConstraint("ck_finite_screen_x_normalized", "screen_x_normalized IS NULL OR (screen_x_normalized > '-Infinity'::float8 AND screen_x_normalized < 'Infinity'::float8)");
                    table.CheckConstraint("ck_finite_screen_y_normalized", "screen_y_normalized IS NULL OR (screen_y_normalized > '-Infinity'::float8 AND screen_y_normalized < 'Infinity'::float8)");
                    table.CheckConstraint("ck_gaze_calibrated", "(calibration_run_id IS NULL AND screen_x_normalized IS NULL AND screen_y_normalized IS NULL AND calibrated_is_valid IS NULL AND zone2x2 IS NULL AND zone3x3 IS NULL) OR (calibration_run_id IS NOT NULL AND screen_x_normalized IS NOT NULL AND screen_y_normalized IS NOT NULL AND calibrated_is_valid IS NOT NULL)");
                    table.CheckConstraint("ck_gaze_confidence", "face_confidence IS NULL OR (face_confidence >= 0 AND face_confidence <= 1)");
                    table.CheckConstraint("ck_gaze_latency", "inference_latency_ms >= 0 AND inference_latency_ms < 'Infinity'::float8");
                    table.CheckConstraint("ck_gaze_raw", "NOT raw_is_valid OR (gaze_yaw_radians IS NOT NULL AND gaze_pitch_radians IS NOT NULL)");
                    table.CheckConstraint("ck_gaze_sequence", "sequence_number > 0 AND frame_sequence_number > 0 AND client_monotonic_microseconds >= 0");
                    table.CheckConstraint("ck_gaze_type", "producer_type = 2");
                    table.ForeignKey(
                        name: "FK_gaze_samples_calibration_runs_calibration_run_id_session_id",
                        columns: x => new { x.calibration_run_id, x.session_id },
                        principalTable: "calibration_runs",
                        principalColumns: new[] { "id", "session_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_gaze_samples_telemetry_clock_epochs_clock_epoch_id_telemetr~",
                        columns: x => new { x.clock_epoch_id, x.telemetry_stream_id },
                        principalTable: "telemetry_clock_epochs",
                        principalColumns: new[] { "id", "telemetry_stream_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_gaze_samples_telemetry_streams_telemetry_stream_id_session_~",
                        columns: x => new { x.telemetry_stream_id, x.session_id, x.producer_type },
                        principalTable: "telemetry_streams",
                        principalColumns: new[] { "id", "session_id", "producer_type" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_browser_telemetry_events_clock_epoch_id_telemetry_stream_id",
                table: "browser_telemetry_events",
                columns: new[] { "clock_epoch_id", "telemetry_stream_id" });

            migrationBuilder.CreateIndex(
                name: "IX_browser_telemetry_events_telemetry_stream_id_client_wall_cl~",
                table: "browser_telemetry_events",
                columns: new[] { "telemetry_stream_id", "client_wall_clock_at" });

            migrationBuilder.CreateIndex(
                name: "IX_browser_telemetry_events_telemetry_stream_id_producer_type",
                table: "browser_telemetry_events",
                columns: new[] { "telemetry_stream_id", "producer_type" });

            migrationBuilder.CreateIndex(
                name: "IX_browser_telemetry_events_telemetry_stream_id_sequence_number",
                table: "browser_telemetry_events",
                columns: new[] { "telemetry_stream_id", "sequence_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_calibration_runs_session_id",
                table: "calibration_runs",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "IX_clock_probe_observations_clock_epoch_id_telemetry_stream_id",
                table: "clock_probe_observations",
                columns: new[] { "clock_epoch_id", "telemetry_stream_id" });

            migrationBuilder.CreateIndex(
                name: "IX_gaze_samples_calibration_run_id_session_id",
                table: "gaze_samples",
                columns: new[] { "calibration_run_id", "session_id" });

            migrationBuilder.CreateIndex(
                name: "IX_gaze_samples_clock_epoch_id_telemetry_stream_id",
                table: "gaze_samples",
                columns: new[] { "clock_epoch_id", "telemetry_stream_id" });

            migrationBuilder.CreateIndex(
                name: "IX_gaze_samples_telemetry_stream_id_client_wall_clock_at",
                table: "gaze_samples",
                columns: new[] { "telemetry_stream_id", "client_wall_clock_at" });

            migrationBuilder.CreateIndex(
                name: "IX_gaze_samples_telemetry_stream_id_sequence_number",
                table: "gaze_samples",
                columns: new[] { "telemetry_stream_id", "sequence_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_gaze_samples_telemetry_stream_id_session_id_producer_type",
                table: "gaze_samples",
                columns: new[] { "telemetry_stream_id", "session_id", "producer_type" });

            migrationBuilder.CreateIndex(
                name: "IX_session_access_credentials_session_id",
                table: "session_access_credentials",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "IX_session_access_credentials_token_hash",
                table: "session_access_credentials",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_telemetry_clock_epochs_telemetry_stream_id",
                table: "telemetry_clock_epochs",
                column: "telemetry_stream_id");

            migrationBuilder.CreateIndex(
                name: "IX_telemetry_producer_credentials_telemetry_stream_id",
                table: "telemetry_producer_credentials",
                column: "telemetry_stream_id");

            migrationBuilder.CreateIndex(
                name: "IX_telemetry_producer_credentials_token_hash",
                table: "telemetry_producer_credentials",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_telemetry_streams_session_interface_execution_id_producer_t~",
                table: "telemetry_streams",
                columns: new[] { "session_interface_execution_id", "producer_type" },
                unique: true,
                filter: "status IN (1, 2, 3)");

            migrationBuilder.CreateIndex(
                name: "IX_telemetry_streams_session_interface_execution_id_session_id",
                table: "telemetry_streams",
                columns: new[] { "session_interface_execution_id", "session_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "browser_telemetry_events");

            migrationBuilder.DropTable(
                name: "clock_probe_observations");

            migrationBuilder.DropTable(
                name: "gaze_samples");

            migrationBuilder.DropTable(
                name: "session_access_credentials");

            migrationBuilder.DropTable(
                name: "telemetry_producer_credentials");

            migrationBuilder.DropTable(
                name: "calibration_runs");

            migrationBuilder.DropTable(
                name: "telemetry_clock_epochs");

            migrationBuilder.DropTable(
                name: "telemetry_streams");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_session_interface_executions_id_session_id",
                table: "session_interface_executions");
        }
    }
}
