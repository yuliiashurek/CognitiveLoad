using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PersistDomFeatureSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "dom_snapshots_incomplete",
                table: "telemetry_streams",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<long>(
                name: "final_dom_snapshot_sequence_number",
                table: "telemetry_streams",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "highest_accepted_dom_snapshot_sequence",
                table: "telemetry_streams",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "dom_feature_snapshots",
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
                    origin = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    page_key = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    trigger = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    schema_version = table.Column<int>(type: "integer", nullable: false),
                    extractor_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    device_pixel_ratio = table.Column<double>(type: "double precision", nullable: false),
                    extraction_duration_ms = table.Column<double>(type: "double precision", nullable: false),
                    coverage = table.Column<string>(type: "jsonb", nullable: false),
                    features = table.Column<string>(type: "jsonb", nullable: false),
                    content_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dom_feature_snapshots", x => x.id);
                    table.CheckConstraint("ck_dom_feature_snapshot_fingerprint", "fingerprint ~ '^[a-f0-9]{64}$'");
                    table.CheckConstraint("ck_dom_feature_snapshot_json", "jsonb_typeof(coverage) = 'object' AND jsonb_typeof(features) = 'object'");
                    table.CheckConstraint("ck_dom_feature_snapshot_numeric", "device_pixel_ratio > 0 AND device_pixel_ratio < 'Infinity'::float8 AND extraction_duration_ms >= 0 AND extraction_duration_ms < 'Infinity'::float8");
                    table.CheckConstraint("ck_dom_feature_snapshot_schema", "schema_version = 1");
                    table.CheckConstraint("ck_dom_feature_snapshot_sequence", "sequence_number > 0 AND client_monotonic_microseconds >= 0");
                    table.CheckConstraint("ck_dom_feature_snapshot_type", "producer_type = 1");
                    table.ForeignKey(
                        name: "FK_dom_feature_snapshots_telemetry_clock_epochs_clock_epoch_id~",
                        columns: x => new { x.clock_epoch_id, x.telemetry_stream_id },
                        principalTable: "telemetry_clock_epochs",
                        principalColumns: new[] { "id", "telemetry_stream_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dom_feature_snapshots_telemetry_streams_telemetry_stream_id~",
                        columns: x => new { x.telemetry_stream_id, x.producer_type },
                        principalTable: "telemetry_streams",
                        principalColumns: new[] { "id", "producer_type" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_stream_dom_snapshot_sequence",
                table: "telemetry_streams",
                sql: "highest_accepted_dom_snapshot_sequence >= 0 AND (final_dom_snapshot_sequence_number IS NULL OR final_dom_snapshot_sequence_number = highest_accepted_dom_snapshot_sequence)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_stream_dom_snapshot_type",
                table: "telemetry_streams",
                sql: "producer_type = 1 OR (highest_accepted_dom_snapshot_sequence = 0 AND final_dom_snapshot_sequence_number IS NULL AND NOT dom_snapshots_incomplete)");

            migrationBuilder.CreateIndex(
                name: "IX_dom_feature_snapshots_clock_epoch_id_telemetry_stream_id",
                table: "dom_feature_snapshots",
                columns: new[] { "clock_epoch_id", "telemetry_stream_id" });

            migrationBuilder.CreateIndex(
                name: "IX_dom_feature_snapshots_document_instance_id",
                table: "dom_feature_snapshots",
                column: "document_instance_id");

            migrationBuilder.CreateIndex(
                name: "IX_dom_feature_snapshots_telemetry_stream_id_client_wall_clock~",
                table: "dom_feature_snapshots",
                columns: new[] { "telemetry_stream_id", "client_wall_clock_at" });

            migrationBuilder.CreateIndex(
                name: "IX_dom_feature_snapshots_telemetry_stream_id_producer_type",
                table: "dom_feature_snapshots",
                columns: new[] { "telemetry_stream_id", "producer_type" });

            migrationBuilder.CreateIndex(
                name: "IX_dom_feature_snapshots_telemetry_stream_id_sequence_number",
                table: "dom_feature_snapshots",
                columns: new[] { "telemetry_stream_id", "sequence_number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dom_feature_snapshots");

            migrationBuilder.DropCheckConstraint(
                name: "ck_stream_dom_snapshot_sequence",
                table: "telemetry_streams");

            migrationBuilder.DropCheckConstraint(
                name: "ck_stream_dom_snapshot_type",
                table: "telemetry_streams");

            migrationBuilder.DropColumn(
                name: "dom_snapshots_incomplete",
                table: "telemetry_streams");

            migrationBuilder.DropColumn(
                name: "final_dom_snapshot_sequence_number",
                table: "telemetry_streams");

            migrationBuilder.DropColumn(
                name: "highest_accepted_dom_snapshot_sequence",
                table: "telemetry_streams");
        }
    }
}
