using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExternalStepBasedExperiments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<short>(
                name: "instruction_mode",
                table: "experiment_tasks",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.CreateTable(
                name: "experiment_task_steps",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    experiment_task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    step_order = table.Column<int>(type: "integer", nullable: false),
                    instruction = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    is_required = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_experiment_task_steps", x => x.id);
                    table.CheckConstraint("ck_task_steps_order", "step_order > 0");
                    table.ForeignKey(
                        name: "fk_task_steps_task",
                        column: x => x.experiment_task_id,
                        principalTable: "experiment_tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql("""
                INSERT INTO experiment_task_steps (id, experiment_task_id, step_order, instruction, is_required)
                SELECT gen_random_uuid(), t.id, 1, t.instructions, TRUE
                FROM experiment_tasks t
                JOIN experiment_interfaces i ON i.id = t.experiment_interface_id
                WHERE i.delivery_mode = 1
                  AND NOT EXISTS (SELECT 1 FROM experiment_task_steps s WHERE s.experiment_task_id = t.id);
                """);

            migrationBuilder.CreateTable(
                name: "reference_step_paths",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference_execution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    experiment_task_step_id = table.Column<Guid>(type: "uuid", nullable: false),
                    path_index = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    semantic_actions_json = table.Column<string>(type: "jsonb", nullable: false),
                    meaningful_action_count = table.Column<int>(type: "integer", nullable: false),
                    duration_ms = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reference_step_paths", x => x.id);
                    table.CheckConstraint("ck_reference_step_paths_index", "path_index > 0");
                    table.CheckConstraint("ck_reference_step_paths_stats", "meaningful_action_count >= 0 AND duration_ms >= 0");
                    table.CheckConstraint("ck_reference_step_paths_status", "status IN (1,2,3,4,5)");
                    table.ForeignKey(
                        name: "fk_reference_path_execution",
                        column: x => x.reference_execution_id,
                        principalTable: "reference_executions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_reference_path_step",
                        column: x => x.experiment_task_step_id,
                        principalTable: "experiment_task_steps",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "task_step_completion_signatures",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    experiment_task_step_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    rule_json = table.Column<string>(type: "jsonb", nullable: false),
                    confidence = table.Column<double>(type: "double precision", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_task_step_completion_signatures", x => x.id);
                    table.CheckConstraint("ck_step_signature_confidence", "confidence >= 0 AND confidence <= 1");
                    table.CheckConstraint("ck_step_signature_version", "version > 0");
                    table.ForeignKey(
                        name: "fk_step_signature_step",
                        column: x => x.experiment_task_step_id,
                        principalTable: "experiment_task_steps",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reference_checkpoints",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference_step_path_id = table.Column<Guid>(type: "uuid", nullable: false),
                    checkpoint_type = table.Column<short>(type: "smallint", nullable: false),
                    checkpoint_sequence = table.Column<int>(type: "integer", nullable: false),
                    captured_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    origin = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    pathname = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    page_title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    viewport_width = table.Column<int>(type: "integer", nullable: false),
                    viewport_height = table.Column<int>(type: "integer", nullable: false),
                    device_pixel_ratio = table.Column<double>(type: "double precision", nullable: false),
                    scroll_x = table.Column<double>(type: "double precision", nullable: false),
                    scroll_y = table.Column<double>(type: "double precision", nullable: false),
                    structural_state_json = table.Column<string>(type: "jsonb", nullable: false),
                    semantic_state_json = table.Column<string>(type: "jsonb", nullable: false),
                    artifact_version = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reference_checkpoints", x => x.id);
                    table.CheckConstraint("ck_reference_checkpoint_type", "checkpoint_type IN (1,2)");
                    table.ForeignKey(
                        name: "fk_checkpoint_reference_path",
                        column: x => x.reference_step_path_id,
                        principalTable: "reference_step_paths",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "session_task_step_results",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_task_execution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    experiment_task_step_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    closest_reference_step_path_id = table.Column<Guid>(type: "uuid", nullable: true),
                    path_similarity = table.Column<double>(type: "double precision", nullable: true),
                    failed_completion_attempts = table.Column<int>(type: "integer", nullable: false),
                    automatic_error_severity = table.Column<int>(type: "integer", nullable: false),
                    actual_semantic_path_json = table.Column<string>(type: "jsonb", nullable: false),
                    evaluated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_session_task_step_results", x => x.id);
                    table.CheckConstraint("ck_step_result_errors", "failed_completion_attempts >= 0 AND automatic_error_severity BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_step_result_similarity", "path_similarity IS NULL OR (path_similarity >= 0 AND path_similarity <= 1)");
                    table.CheckConstraint("ck_step_result_status", "status IN (1,2,3,4)");
                    table.ForeignKey(
                        name: "fk_step_result_closest_path",
                        column: x => x.closest_reference_step_path_id,
                        principalTable: "reference_step_paths",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_step_result_step",
                        column: x => x.experiment_task_step_id,
                        principalTable: "experiment_task_steps",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_step_result_task_execution",
                        column: x => x.session_task_execution_id,
                        principalTable: "session_task_executions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_tasks_instruction_mode",
                table: "experiment_tasks",
                sql: "instruction_mode IN (1, 2)");

            migrationBuilder.CreateIndex(
                name: "ux_task_steps_task_order",
                table: "experiment_task_steps",
                columns: new[] { "experiment_task_id", "step_order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_checkpoint_path_sequence",
                table: "reference_checkpoints",
                columns: new[] { "reference_step_path_id", "checkpoint_sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reference_step_paths_experiment_task_step_id",
                table: "reference_step_paths",
                column: "experiment_task_step_id");

            migrationBuilder.CreateIndex(
                name: "ux_reference_path_step_index",
                table: "reference_step_paths",
                columns: new[] { "reference_execution_id", "experiment_task_step_id", "path_index" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_session_task_step_results_closest_reference_step_path_id",
                table: "session_task_step_results",
                column: "closest_reference_step_path_id");

            migrationBuilder.CreateIndex(
                name: "IX_session_task_step_results_experiment_task_step_id",
                table: "session_task_step_results",
                column: "experiment_task_step_id");

            migrationBuilder.CreateIndex(
                name: "ux_step_result_execution_step",
                table: "session_task_step_results",
                columns: new[] { "session_task_execution_id", "experiment_task_step_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_step_signature_version",
                table: "task_step_completion_signatures",
                columns: new[] { "experiment_task_step_id", "version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reference_checkpoints");

            migrationBuilder.DropTable(
                name: "session_task_step_results");

            migrationBuilder.DropTable(
                name: "task_step_completion_signatures");

            migrationBuilder.DropTable(
                name: "reference_step_paths");

            migrationBuilder.DropTable(
                name: "experiment_task_steps");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tasks_instruction_mode",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "instruction_mode",
                table: "experiment_tasks");
        }
    }
}
