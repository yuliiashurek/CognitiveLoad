using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTaskMetrics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_inside_measured_area",
                table: "gaze_samples",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "measured_x_normalized",
                table: "gaze_samples",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "measured_y_normalized",
                table: "gaze_samples",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "scroll_x",
                table: "gaze_samples",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "scroll_y",
                table: "gaze_samples",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "session_task_execution_id",
                table: "gaze_samples",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "viewport_height",
                table: "gaze_samples",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "viewport_width",
                table: "gaze_samples",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "critical_error_weight",
                table: "experiment_tasks",
                type: "integer",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.AddColumn<string>(
                name: "expected_result_json",
                table: "experiment_tasks",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.AddColumn<double>(
                name: "gaze_boundary_hysteresis",
                table: "experiment_tasks",
                type: "double precision",
                nullable: false,
                defaultValue: 0.029999999999999999);

            migrationBuilder.AddColumn<int>(
                name: "gaze_minimum_stable_duration_ms",
                table: "experiment_tasks",
                type: "integer",
                nullable: false,
                defaultValue: 150);

            migrationBuilder.AddColumn<int>(
                name: "inactivity_threshold_ms",
                table: "experiment_tasks",
                type: "integer",
                nullable: false,
                defaultValue: 3000);

            migrationBuilder.AddColumn<bool>(
                name: "include_out_of_app_in_inactivity",
                table: "experiment_tasks",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "major_error_weight",
                table: "experiment_tasks",
                type: "integer",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.AddColumn<string>(
                name: "metric_algorithm_version",
                table: "experiment_tasks",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "1.0");

            migrationBuilder.AddColumn<int>(
                name: "minor_error_weight",
                table: "experiment_tasks",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "reference_meaningful_action_count",
                table: "experiment_tasks",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "reference_mouse_path_length",
                table: "experiment_tasks",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reference_state_route_json",
                table: "experiment_tasks",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<Guid>(
                name: "session_task_execution_id",
                table: "browser_telemetry_events",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "task_metric_results",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_task_execution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    algorithm_version = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    calculated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    task_completion_time_ms = table.Column<double>(type: "double precision", nullable: true),
                    weighted_error_rate = table.Column<double>(type: "double precision", nullable: true),
                    task_success = table.Column<bool>(type: "boolean", nullable: false),
                    revisit_rate = table.Column<double>(type: "double precision", nullable: true),
                    interaction_overhead = table.Column<double>(type: "double precision", nullable: true),
                    inactivity_ratio = table.Column<double>(type: "double precision", nullable: true),
                    actual_mouse_path_length = table.Column<double>(type: "double precision", nullable: false),
                    relative_mouse_path_length = table.Column<double>(type: "double precision", nullable: true),
                    quadrant_gaze_dwell_mean_ms = table.Column<double>(type: "double precision", nullable: true),
                    meaningful_action_count = table.Column<int>(type: "integer", nullable: false),
                    weighted_error_sum = table.Column<int>(type: "integer", nullable: false),
                    state_visit_count = table.Column<int>(type: "integer", nullable: false),
                    unique_state_count = table.Column<int>(type: "integer", nullable: false),
                    total_inactivity_ms = table.Column<double>(type: "double precision", nullable: false),
                    total_out_of_app_ms = table.Column<double>(type: "double precision", nullable: false),
                    mouse_sample_count = table.Column<int>(type: "integer", nullable: false),
                    valid_gaze_sample_count = table.Column<int>(type: "integer", nullable: false),
                    invalid_gaze_sample_count = table.Column<int>(type: "integer", nullable: false),
                    outside_measured_area_gaze_sample_count = table.Column<int>(type: "integer", nullable: false),
                    quality_flags = table.Column<long>(type: "bigint", nullable: false),
                    inputs_json = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_task_metric_results", x => x.id);
                    table.CheckConstraint("ck_metric_counts", "meaningful_action_count >= 0 AND weighted_error_sum >= 0 AND state_visit_count >= 0 AND unique_state_count >= 0 AND unique_state_count <= state_visit_count AND mouse_sample_count >= 0 AND valid_gaze_sample_count >= 0 AND invalid_gaze_sample_count >= 0 AND outside_measured_area_gaze_sample_count >= 0");
                    table.CheckConstraint("ck_metric_inputs", "jsonb_typeof(inputs_json) = 'object'");
                    table.CheckConstraint("ck_metric_nullable_finite", "(task_completion_time_ms IS NULL OR (task_completion_time_ms >= 0 AND task_completion_time_ms < 'Infinity'::float8)) AND (weighted_error_rate IS NULL OR (weighted_error_rate >= 0 AND weighted_error_rate < 'Infinity'::float8)) AND (revisit_rate IS NULL OR revisit_rate BETWEEN 0 AND 1) AND (interaction_overhead IS NULL OR (interaction_overhead > '-Infinity'::float8 AND interaction_overhead < 'Infinity'::float8)) AND (inactivity_ratio IS NULL OR inactivity_ratio BETWEEN 0 AND 1) AND (relative_mouse_path_length IS NULL OR (relative_mouse_path_length > '-Infinity'::float8 AND relative_mouse_path_length < 'Infinity'::float8)) AND (quadrant_gaze_dwell_mean_ms IS NULL OR (quadrant_gaze_dwell_mean_ms >= 0 AND quadrant_gaze_dwell_mean_ms < 'Infinity'::float8))");
                    table.CheckConstraint("ck_metric_numeric", "actual_mouse_path_length >= 0 AND actual_mouse_path_length < 'Infinity'::float8 AND total_inactivity_ms >= 0 AND total_inactivity_ms < 'Infinity'::float8 AND total_out_of_app_ms >= 0 AND total_out_of_app_ms < 'Infinity'::float8");
                    table.ForeignKey(
                        name: "FK_task_metric_results_session_task_executions_session_task_ex~",
                        column: x => x.session_task_execution_id,
                        principalTable: "session_task_executions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "gaze_dwell_intervals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_metric_result_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quadrant = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    duration_ms = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gaze_dwell_intervals", x => x.id);
                    table.CheckConstraint("ck_gaze_dwell_dates", "finished_at >= started_at AND duration_ms >= 0 AND duration_ms < 'Infinity'::float8");
                    table.CheckConstraint("ck_gaze_dwell_quadrant", "quadrant IN ('Q1','Q2','Q3','Q4')");
                    table.ForeignKey(
                        name: "FK_gaze_dwell_intervals_task_metric_results_task_metric_result~",
                        column: x => x.task_metric_result_id,
                        principalTable: "task_metric_results",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "task_focus_intervals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_metric_result_id = table.Column<Guid>(type: "uuid", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    duration_ms = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_task_focus_intervals", x => x.id);
                    table.CheckConstraint("ck_focus_interval_dates", "finished_at >= started_at AND duration_ms >= 0 AND duration_ms < 'Infinity'::float8");
                    table.ForeignKey(
                        name: "FK_task_focus_intervals_task_metric_results_task_metric_result~",
                        column: x => x.task_metric_result_id,
                        principalTable: "task_metric_results",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "task_inactivity_intervals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_metric_result_id = table.Column<Guid>(type: "uuid", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    duration_ms = table.Column<double>(type: "double precision", nullable: false),
                    type = table.Column<short>(type: "smallint", nullable: false),
                    included_in_metric = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_task_inactivity_intervals", x => x.id);
                    table.CheckConstraint("ck_inactivity_interval_dates", "finished_at >= started_at AND duration_ms >= 0 AND duration_ms < 'Infinity'::float8");
                    table.CheckConstraint("ck_inactivity_interval_type", "type IN (1,2,3)");
                    table.ForeignKey(
                        name: "FK_task_inactivity_intervals_task_metric_results_task_metric_r~",
                        column: x => x.task_metric_result_id,
                        principalTable: "task_metric_results",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_gaze_samples_session_task_execution_id",
                table: "gaze_samples",
                column: "session_task_execution_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_finite_measured_x_normalized",
                table: "gaze_samples",
                sql: "measured_x_normalized IS NULL OR (measured_x_normalized > '-Infinity'::float8 AND measured_x_normalized < 'Infinity'::float8)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_finite_measured_y_normalized",
                table: "gaze_samples",
                sql: "measured_y_normalized IS NULL OR (measured_y_normalized > '-Infinity'::float8 AND measured_y_normalized < 'Infinity'::float8)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_finite_scroll_x",
                table: "gaze_samples",
                sql: "scroll_x IS NULL OR (scroll_x > '-Infinity'::float8 AND scroll_x < 'Infinity'::float8)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_finite_scroll_y",
                table: "gaze_samples",
                sql: "scroll_y IS NULL OR (scroll_y > '-Infinity'::float8 AND scroll_y < 'Infinity'::float8)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_gaze_measured_area",
                table: "gaze_samples",
                sql: "(is_inside_measured_area IS NULL AND measured_x_normalized IS NULL AND measured_y_normalized IS NULL) OR (is_inside_measured_area = false AND measured_x_normalized IS NULL AND measured_y_normalized IS NULL) OR (is_inside_measured_area = true AND measured_x_normalized BETWEEN 0 AND 1 AND measured_y_normalized BETWEEN 0 AND 1)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_gaze_viewport",
                table: "gaze_samples",
                sql: "(viewport_width IS NULL AND viewport_height IS NULL) OR (viewport_width > 0 AND viewport_height > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tasks_metric_parameters",
                table: "experiment_tasks",
                sql: "inactivity_threshold_ms > 0 AND minor_error_weight > 0 AND major_error_weight > 0 AND critical_error_weight > 0 AND gaze_boundary_hysteresis >= 0 AND gaze_boundary_hysteresis < 0.5 AND gaze_minimum_stable_duration_ms >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tasks_reference_actions",
                table: "experiment_tasks",
                sql: "reference_meaningful_action_count IS NULL OR reference_meaningful_action_count >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tasks_reference_mouse",
                table: "experiment_tasks",
                sql: "reference_mouse_path_length IS NULL OR reference_mouse_path_length >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_browser_telemetry_events_session_task_execution_id",
                table: "browser_telemetry_events",
                column: "session_task_execution_id");

            migrationBuilder.CreateIndex(
                name: "IX_gaze_dwell_intervals_task_metric_result_id_started_at",
                table: "gaze_dwell_intervals",
                columns: new[] { "task_metric_result_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "IX_task_focus_intervals_task_metric_result_id_started_at",
                table: "task_focus_intervals",
                columns: new[] { "task_metric_result_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "IX_task_inactivity_intervals_task_metric_result_id_started_at",
                table: "task_inactivity_intervals",
                columns: new[] { "task_metric_result_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "IX_task_metric_results_session_task_execution_id_algorithm_ver~",
                table: "task_metric_results",
                columns: new[] { "session_task_execution_id", "algorithm_version" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_browser_telemetry_events_session_task_executions_session_ta~",
                table: "browser_telemetry_events",
                column: "session_task_execution_id",
                principalTable: "session_task_executions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_gaze_samples_session_task_executions_session_task_execution~",
                table: "gaze_samples",
                column: "session_task_execution_id",
                principalTable: "session_task_executions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_browser_telemetry_events_session_task_executions_session_ta~",
                table: "browser_telemetry_events");

            migrationBuilder.DropForeignKey(
                name: "FK_gaze_samples_session_task_executions_session_task_execution~",
                table: "gaze_samples");

            migrationBuilder.DropTable(
                name: "gaze_dwell_intervals");

            migrationBuilder.DropTable(
                name: "task_focus_intervals");

            migrationBuilder.DropTable(
                name: "task_inactivity_intervals");

            migrationBuilder.DropTable(
                name: "task_metric_results");

            migrationBuilder.DropIndex(
                name: "IX_gaze_samples_session_task_execution_id",
                table: "gaze_samples");

            migrationBuilder.DropCheckConstraint(
                name: "ck_finite_measured_x_normalized",
                table: "gaze_samples");

            migrationBuilder.DropCheckConstraint(
                name: "ck_finite_measured_y_normalized",
                table: "gaze_samples");

            migrationBuilder.DropCheckConstraint(
                name: "ck_finite_scroll_x",
                table: "gaze_samples");

            migrationBuilder.DropCheckConstraint(
                name: "ck_finite_scroll_y",
                table: "gaze_samples");

            migrationBuilder.DropCheckConstraint(
                name: "ck_gaze_measured_area",
                table: "gaze_samples");

            migrationBuilder.DropCheckConstraint(
                name: "ck_gaze_viewport",
                table: "gaze_samples");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tasks_metric_parameters",
                table: "experiment_tasks");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tasks_reference_actions",
                table: "experiment_tasks");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tasks_reference_mouse",
                table: "experiment_tasks");

            migrationBuilder.DropIndex(
                name: "IX_browser_telemetry_events_session_task_execution_id",
                table: "browser_telemetry_events");

            migrationBuilder.DropColumn(
                name: "is_inside_measured_area",
                table: "gaze_samples");

            migrationBuilder.DropColumn(
                name: "measured_x_normalized",
                table: "gaze_samples");

            migrationBuilder.DropColumn(
                name: "measured_y_normalized",
                table: "gaze_samples");

            migrationBuilder.DropColumn(
                name: "scroll_x",
                table: "gaze_samples");

            migrationBuilder.DropColumn(
                name: "scroll_y",
                table: "gaze_samples");

            migrationBuilder.DropColumn(
                name: "session_task_execution_id",
                table: "gaze_samples");

            migrationBuilder.DropColumn(
                name: "viewport_height",
                table: "gaze_samples");

            migrationBuilder.DropColumn(
                name: "viewport_width",
                table: "gaze_samples");

            migrationBuilder.DropColumn(
                name: "critical_error_weight",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "expected_result_json",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "gaze_boundary_hysteresis",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "gaze_minimum_stable_duration_ms",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "inactivity_threshold_ms",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "include_out_of_app_in_inactivity",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "major_error_weight",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "metric_algorithm_version",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "minor_error_weight",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "reference_meaningful_action_count",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "reference_mouse_path_length",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "reference_state_route_json",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "session_task_execution_id",
                table: "browser_telemetry_events");
        }
    }
}
