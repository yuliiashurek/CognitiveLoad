using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddExperimentalConditionsAndAssessments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_pilot",
                table: "experiments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "requires_post_task_assessment",
                table: "experiments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "task_key",
                table: "experiment_tasks",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "condition_code",
                table: "experiment_interfaces",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "experiment_assignment_counters",
                columns: table => new
                {
                    experiment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    next_ordinal = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_experiment_assignment_counters", x => x.experiment_id);
                    table.CheckConstraint("ck_assignment_ordinal", "next_ordinal > 0");
                    table.ForeignKey(
                        name: "fk_assignment_experiment",
                        column: x => x.experiment_id,
                        principalTable: "experiments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "post_task_workload_assessments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_task_execution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assessment_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    mental_demand = table.Column<int>(type: "integer", nullable: false),
                    physical_demand = table.Column<int>(type: "integer", nullable: false),
                    temporal_demand = table.Column<int>(type: "integer", nullable: false),
                    performance = table.Column<int>(type: "integer", nullable: false),
                    effort = table.Column<int>(type: "integer", nullable: false),
                    frustration = table.Column<int>(type: "integer", nullable: false),
                    raw_score = table.Column<double>(type: "double precision", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    assessment_version = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_post_task_workload_assessments", x => x.id);
                    table.CheckConstraint("ck_assessment_identity", "length(trim(assessment_type)) > 0 AND length(trim(assessment_version)) > 0");
                    table.CheckConstraint("ck_assessment_raw_score", "raw_score >= 0 AND raw_score <= 100 AND abs(raw_score - (mental_demand + physical_demand + temporal_demand + performance + effort + frustration) / 6.0) < 0.000001");
                    table.CheckConstraint("ck_assessment_scales", "mental_demand BETWEEN 0 AND 100 AND physical_demand BETWEEN 0 AND 100 AND temporal_demand BETWEEN 0 AND 100 AND performance BETWEEN 0 AND 100 AND effort BETWEEN 0 AND 100 AND frustration BETWEEN 0 AND 100");
                    table.ForeignKey(
                        name: "fk_assessment_task_execution",
                        column: x => x.session_task_execution_id,
                        principalTable: "session_task_executions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_tasks_interface_key",
                table: "experiment_tasks",
                columns: new[] { "experiment_interface_id", "task_key" },
                unique: true,
                filter: "task_key IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_interfaces_experiment_condition",
                table: "experiment_interfaces",
                columns: new[] { "experiment_id", "condition_code" },
                unique: true,
                filter: "condition_code IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_assessment_task_type",
                table: "post_task_workload_assessments",
                columns: new[] { "session_task_execution_id", "assessment_type" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "experiment_assignment_counters");

            migrationBuilder.DropTable(
                name: "post_task_workload_assessments");

            migrationBuilder.DropIndex(
                name: "ux_tasks_interface_key",
                table: "experiment_tasks");

            migrationBuilder.DropIndex(
                name: "ux_interfaces_experiment_condition",
                table: "experiment_interfaces");

            migrationBuilder.DropColumn(
                name: "is_pilot",
                table: "experiments");

            migrationBuilder.DropColumn(
                name: "requires_post_task_assessment",
                table: "experiments");

            migrationBuilder.DropColumn(
                name: "task_key",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "condition_code",
                table: "experiment_interfaces");
        }
    }
}
