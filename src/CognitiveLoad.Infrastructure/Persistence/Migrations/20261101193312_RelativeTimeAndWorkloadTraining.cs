using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RelativeTimeAndWorkloadTraining : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "TrainingEligible",
                table: "sessions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<double>(
                name: "active_duration_ms",
                table: "reference_step_paths",
                type: "double precision",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "workload_model_versions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AdministratorId = table.Column<Guid>(type: "uuid", nullable: false),
                    MetricCount = table.Column<int>(type: "integer", nullable: false),
                    FeatureVersion = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PreviousVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ModelJson = table.Column<string>(type: "text", nullable: false),
                    ValidationJson = table.Column<string>(type: "text", nullable: false),
                    SeenExecutionIdsJson = table.Column<string>(type: "text", nullable: false),
                    SeenParticipantIdsJson = table.Column<string>(type: "text", nullable: false),
                    TrainingExecutionIdsJson = table.Column<string>(type: "text", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workload_model_versions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_workload_model_versions_AspNetUsers_AdministratorId",
                        column: x => x.AdministratorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_workload_model_versions_workload_model_versions_PreviousVer~",
                        column: x => x.PreviousVersionId,
                        principalTable: "workload_model_versions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "workload_predictions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SessionTaskExecutionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ModelVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    MetricCount = table.Column<int>(type: "integer", nullable: false),
                    FeatureHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Score = table.Column<double>(type: "double precision", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workload_predictions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_workload_predictions_session_task_executions_SessionTaskExe~",
                        column: x => x.SessionTaskExecutionId,
                        principalTable: "session_task_executions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_workload_predictions_workload_model_versions_ModelVersionId",
                        column: x => x.ModelVersionId,
                        principalTable: "workload_model_versions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_workload_model_versions_AdministratorId_MetricCount",
                table: "workload_model_versions",
                columns: new[] { "AdministratorId", "MetricCount" },
                unique: true,
                filter: "\"Status\" = 'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_workload_model_versions_AdministratorId_MetricCount_Created~",
                table: "workload_model_versions",
                columns: new[] { "AdministratorId", "MetricCount", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_workload_model_versions_PreviousVersionId",
                table: "workload_model_versions",
                column: "PreviousVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_workload_predictions_ModelVersionId",
                table: "workload_predictions",
                column: "ModelVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_workload_predictions_SessionTaskExecutionId_MetricCount_Fea~",
                table: "workload_predictions",
                columns: new[] { "SessionTaskExecutionId", "MetricCount", "FeatureHash" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "workload_predictions");

            migrationBuilder.DropTable(
                name: "workload_model_versions");

            migrationBuilder.DropColumn(
                name: "TrainingEligible",
                table: "sessions");

            migrationBuilder.DropColumn(
                name: "active_duration_ms",
                table: "reference_step_paths");
        }
    }
}
