using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSurveyReferencesAndVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_verification",
                table: "sessions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "final_state_json",
                table: "session_task_executions",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "result_validity",
                table: "session_task_executions",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_verification",
                table: "experiment_access_links",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "reference_executions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    experiment_task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hosted_template_key = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    interface_version = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    expected_result_json = table.Column<string>(type: "jsonb", nullable: false),
                    actual_result_json = table.Column<string>(type: "jsonb", nullable: false),
                    actions_json = table.Column<string>(type: "jsonb", nullable: false),
                    navigation_json = table.Column<string>(type: "jsonb", nullable: false),
                    mouse_trajectory_json = table.Column<string>(type: "jsonb", nullable: false),
                    action_count = table.Column<int>(type: "integer", nullable: false),
                    mouse_path_length = table.Column<double>(type: "double precision", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reference_executions", x => x.id);
                    table.CheckConstraint("ck_reference_actions", "action_count > 0 AND mouse_path_length > 0");
                    table.CheckConstraint("ck_reference_confirmed", "confirmed_at IS NULL OR confirmed_at >= recorded_at");
                    table.ForeignKey(
                        name: "fk_reference_task",
                        column: x => x.experiment_task_id,
                        principalTable: "experiment_tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_task_result_validity",
                table: "session_task_executions",
                sql: "result_validity IS NULL OR (status = 3 AND result_validity IN (1, 2))");

            migrationBuilder.CreateIndex(
                name: "ix_reference_task_recorded",
                table: "reference_executions",
                columns: new[] { "experiment_task_id", "recorded_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reference_executions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_task_result_validity",
                table: "session_task_executions");

            migrationBuilder.DropColumn(
                name: "is_verification",
                table: "sessions");

            migrationBuilder.DropColumn(
                name: "final_state_json",
                table: "session_task_executions");

            migrationBuilder.DropColumn(
                name: "result_validity",
                table: "session_task_executions");

            migrationBuilder.DropColumn(
                name: "is_verification",
                table: "experiment_access_links");
        }
    }
}
