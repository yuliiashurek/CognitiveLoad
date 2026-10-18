using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NormalizeMousePathAndOutcomeErrors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_metric_counts",
                table: "task_metric_results");

            migrationBuilder.DropCheckConstraint(
                name: "ck_metric_nullable_finite",
                table: "task_metric_results");

            migrationBuilder.AddColumn<double>(
                name: "actual_mouse_path_length_normalized",
                table: "task_metric_results",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "derived_critical_error_count",
                table: "task_metric_results",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<double>(
                name: "device_pixel_ratio",
                table: "reference_executions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "mouse_coordinate_system",
                table: "reference_executions",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.AddColumn<double>(
                name: "raw_mouse_path_length",
                table: "reference_executions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "viewport_height",
                table: "reference_executions",
                type: "integer",
                nullable: true);

            // Existing references contain only raw CSS-pixel trajectories. Preserve the raw value,
            // explicitly mark the coordinate system as legacy, and never reinterpret it as normalized.
            migrationBuilder.Sql("UPDATE reference_executions SET mouse_coordinate_system = 1, raw_mouse_path_length = mouse_path_length;");

            // Previously calculated relative paths mixed raw pixels. Keep raw values for audit, but
            // invalidate the cross-device metric until a normalized reference and a new run exist.
            migrationBuilder.Sql("UPDATE task_metric_results SET relative_mouse_path_length = NULL, quality_flags = quality_flags | 4;");

            migrationBuilder.AddColumn<int>(
                name: "viewport_width",
                table: "reference_executions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_metric_counts",
                table: "task_metric_results",
                sql: "meaningful_action_count >= 0 AND weighted_error_sum >= 0 AND derived_critical_error_count >= 0 AND state_visit_count >= 0 AND unique_state_count >= 0 AND unique_state_count <= state_visit_count AND mouse_sample_count >= 0 AND valid_gaze_sample_count >= 0 AND invalid_gaze_sample_count >= 0 AND outside_measured_area_gaze_sample_count >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_metric_nullable_finite",
                table: "task_metric_results",
                sql: "(task_completion_time_ms IS NULL OR (task_completion_time_ms >= 0 AND task_completion_time_ms < 'Infinity'::float8)) AND (weighted_error_rate IS NULL OR (weighted_error_rate >= 0 AND weighted_error_rate < 'Infinity'::float8)) AND (revisit_rate IS NULL OR revisit_rate BETWEEN 0 AND 1) AND (interaction_overhead IS NULL OR (interaction_overhead > '-Infinity'::float8 AND interaction_overhead < 'Infinity'::float8)) AND (inactivity_ratio IS NULL OR inactivity_ratio BETWEEN 0 AND 1) AND (actual_mouse_path_length_normalized IS NULL OR (actual_mouse_path_length_normalized >= 0 AND actual_mouse_path_length_normalized < 'Infinity'::float8)) AND (relative_mouse_path_length IS NULL OR (relative_mouse_path_length > '-Infinity'::float8 AND relative_mouse_path_length < 'Infinity'::float8)) AND (quadrant_gaze_dwell_mean_ms IS NULL OR (quadrant_gaze_dwell_mean_ms >= 0 AND quadrant_gaze_dwell_mean_ms < 'Infinity'::float8))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_reference_mouse_coordinates",
                table: "reference_executions",
                sql: "mouse_coordinate_system IN (1,2) AND (mouse_coordinate_system = 1 OR (raw_mouse_path_length > 0 AND viewport_width > 0 AND viewport_height > 0 AND device_pixel_ratio > 0))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_metric_counts",
                table: "task_metric_results");

            migrationBuilder.DropCheckConstraint(
                name: "ck_metric_nullable_finite",
                table: "task_metric_results");

            migrationBuilder.DropCheckConstraint(
                name: "ck_reference_mouse_coordinates",
                table: "reference_executions");

            migrationBuilder.DropColumn(
                name: "actual_mouse_path_length_normalized",
                table: "task_metric_results");

            migrationBuilder.DropColumn(
                name: "derived_critical_error_count",
                table: "task_metric_results");

            migrationBuilder.DropColumn(
                name: "device_pixel_ratio",
                table: "reference_executions");

            migrationBuilder.DropColumn(
                name: "mouse_coordinate_system",
                table: "reference_executions");

            migrationBuilder.DropColumn(
                name: "raw_mouse_path_length",
                table: "reference_executions");

            migrationBuilder.DropColumn(
                name: "viewport_height",
                table: "reference_executions");

            migrationBuilder.DropColumn(
                name: "viewport_width",
                table: "reference_executions");

            migrationBuilder.AddCheckConstraint(
                name: "ck_metric_counts",
                table: "task_metric_results",
                sql: "meaningful_action_count >= 0 AND weighted_error_sum >= 0 AND state_visit_count >= 0 AND unique_state_count >= 0 AND unique_state_count <= state_visit_count AND mouse_sample_count >= 0 AND valid_gaze_sample_count >= 0 AND invalid_gaze_sample_count >= 0 AND outside_measured_area_gaze_sample_count >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_metric_nullable_finite",
                table: "task_metric_results",
                sql: "(task_completion_time_ms IS NULL OR (task_completion_time_ms >= 0 AND task_completion_time_ms < 'Infinity'::float8)) AND (weighted_error_rate IS NULL OR (weighted_error_rate >= 0 AND weighted_error_rate < 'Infinity'::float8)) AND (revisit_rate IS NULL OR revisit_rate BETWEEN 0 AND 1) AND (interaction_overhead IS NULL OR (interaction_overhead > '-Infinity'::float8 AND interaction_overhead < 'Infinity'::float8)) AND (inactivity_ratio IS NULL OR inactivity_ratio BETWEEN 0 AND 1) AND (relative_mouse_path_length IS NULL OR (relative_mouse_path_length > '-Infinity'::float8 AND relative_mouse_path_length < 'Infinity'::float8)) AND (quadrant_gaze_dwell_mean_ms IS NULL OR (quadrant_gaze_dwell_mean_ms >= 0 AND quadrant_gaze_dwell_mean_ms < 'Infinity'::float8))");
        }
    }
}
