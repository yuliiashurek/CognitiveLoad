using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialDomainModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "experiments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_experiments", x => x.id);
                    table.CheckConstraint("ck_experiments_closed_date", "closed_at IS NULL OR closed_at >= published_at");
                    table.CheckConstraint("ck_experiments_dates", "published_at IS NULL OR published_at >= created_at");
                    table.CheckConstraint("ck_experiments_lifecycle", "(status = 1 AND published_at IS NULL AND closed_at IS NULL) OR (status = 2 AND published_at IS NOT NULL AND closed_at IS NULL) OR (status IN (3, 4) AND published_at IS NOT NULL AND closed_at IS NOT NULL)");
                    table.CheckConstraint("ck_experiments_status", "status IN (1, 2, 3, 4)");
                });

            migrationBuilder.CreateTable(
                name: "participants",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    anonymous_code = table.Column<string>(type: "character varying(23)", maxLength: 23, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_participants", x => x.id);
                    table.CheckConstraint("ck_participants_anonymous_code", "anonymous_code ~ '^P-[A-Z0-9]{8,20}$'");
                });

            migrationBuilder.CreateTable(
                name: "experiment_access_links",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    experiment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_experiment_access_links", x => x.id);
                    table.CheckConstraint("ck_access_links_expiration", "expires_at IS NULL OR expires_at > created_at");
                    table.CheckConstraint("ck_access_links_revocation", "(status = 1 AND revoked_at IS NULL) OR (status = 2 AND revoked_at IS NOT NULL AND revoked_at >= created_at)");
                    table.CheckConstraint("ck_access_links_status", "status IN (1, 2)");
                    table.CheckConstraint("ck_access_links_token_hash", "octet_length(token_hash) = 32");
                    table.ForeignKey(
                        name: "fk_access_links_experiments",
                        column: x => x.experiment_id,
                        principalTable: "experiments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "experiment_interfaces",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    experiment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    start_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    version_label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    default_presentation_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_experiment_interfaces", x => x.id);
                    table.CheckConstraint("ck_interfaces_order", "default_presentation_order > 0");
                    table.CheckConstraint("ck_interfaces_url", "length(trim(start_url)) > 0");
                    table.CheckConstraint("ck_interfaces_version", "length(trim(version_label)) > 0");
                    table.ForeignKey(
                        name: "fk_interfaces_experiments",
                        column: x => x.experiment_id,
                        principalTable: "experiments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sessions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    experiment_access_link_id = table.Column<Guid>(type: "uuid", nullable: false),
                    participant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    abandoned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sessions", x => x.id);
                    table.CheckConstraint("ck_sessions_abandoned_date", "abandoned_at IS NULL OR abandoned_at >= started_at");
                    table.CheckConstraint("ck_sessions_finished_date", "finished_at IS NULL OR finished_at >= started_at");
                    table.CheckConstraint("ck_sessions_lifecycle", "(status = 1 AND finished_at IS NULL AND abandoned_at IS NULL) OR (status = 2 AND finished_at IS NOT NULL AND abandoned_at IS NULL) OR (status = 3 AND finished_at IS NULL AND abandoned_at IS NOT NULL) OR (status = 4 AND finished_at IS NOT NULL AND abandoned_at IS NULL)");
                    table.CheckConstraint("ck_sessions_status", "status IN (1, 2, 3, 4)");
                    table.ForeignKey(
                        name: "fk_sessions_access_links",
                        column: x => x.experiment_access_link_id,
                        principalTable: "experiment_access_links",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sessions_participants",
                        column: x => x.participant_id,
                        principalTable: "participants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "experiment_tasks",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    experiment_interface_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    instructions = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: false),
                    default_presentation_order = table.Column<int>(type: "integer", nullable: false),
                    completion_mode = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_experiment_tasks", x => x.id);
                    table.CheckConstraint("ck_tasks_completion_mode", "completion_mode IN (1, 2)");
                    table.CheckConstraint("ck_tasks_order", "default_presentation_order > 0");
                    table.ForeignKey(
                        name: "fk_tasks_interfaces",
                        column: x => x.experiment_interface_id,
                        principalTable: "experiment_interfaces",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "session_interface_executions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    experiment_interface_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    presentation_order = table.Column<int>(type: "integer", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_session_interface_executions", x => x.id);
                    table.CheckConstraint("ck_interface_exec_dates", "finished_at IS NULL OR started_at IS NULL OR finished_at >= started_at");
                    table.CheckConstraint("ck_interface_exec_lifecycle", "(status = 1 AND started_at IS NULL AND finished_at IS NULL) OR (status = 2 AND started_at IS NOT NULL AND finished_at IS NULL) OR (status IN (3, 4) AND started_at IS NOT NULL AND finished_at IS NOT NULL) OR (status = 5 AND started_at IS NULL AND finished_at IS NOT NULL)");
                    table.CheckConstraint("ck_interface_exec_order", "presentation_order > 0");
                    table.CheckConstraint("ck_interface_exec_status", "status IN (1, 2, 3, 4, 5)");
                    table.ForeignKey(
                        name: "fk_interface_exec_interfaces",
                        column: x => x.experiment_interface_id,
                        principalTable: "experiment_interfaces",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interface_exec_sessions",
                        column: x => x.session_id,
                        principalTable: "sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "session_task_executions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_interface_execution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    experiment_task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    presentation_order = table.Column<int>(type: "integer", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_session_task_executions", x => x.id);
                    table.CheckConstraint("ck_task_exec_dates", "finished_at IS NULL OR started_at IS NULL OR finished_at >= started_at");
                    table.CheckConstraint("ck_task_exec_lifecycle", "(status = 1 AND started_at IS NULL AND finished_at IS NULL) OR (status = 2 AND started_at IS NOT NULL AND finished_at IS NULL) OR (status IN (3, 4) AND started_at IS NOT NULL AND finished_at IS NOT NULL) OR (status = 5 AND started_at IS NULL AND finished_at IS NOT NULL)");
                    table.CheckConstraint("ck_task_exec_order", "presentation_order > 0");
                    table.CheckConstraint("ck_task_exec_status", "status IN (1, 2, 3, 4, 5)");
                    table.ForeignKey(
                        name: "fk_task_exec_interface_exec",
                        column: x => x.session_interface_execution_id,
                        principalTable: "session_interface_executions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_task_exec_tasks",
                        column: x => x.experiment_task_id,
                        principalTable: "experiment_tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_access_links_experiment_status",
                table: "experiment_access_links",
                columns: new[] { "experiment_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_access_links_token_hash",
                table: "experiment_access_links",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_interfaces_experiment_name",
                table: "experiment_interfaces",
                columns: new[] { "experiment_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_interfaces_experiment_order",
                table: "experiment_interfaces",
                columns: new[] { "experiment_id", "default_presentation_order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_tasks_interface_order",
                table: "experiment_tasks",
                columns: new[] { "experiment_interface_id", "default_presentation_order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_experiments_status",
                table: "experiments",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ux_participants_anonymous_code",
                table: "participants",
                column: "anonymous_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_interface_exec_interface",
                table: "session_interface_executions",
                column: "experiment_interface_id");

            migrationBuilder.CreateIndex(
                name: "ux_interface_exec_session_interface",
                table: "session_interface_executions",
                columns: new[] { "session_id", "experiment_interface_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_interface_exec_session_order",
                table: "session_interface_executions",
                columns: new[] { "session_id", "presentation_order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_task_exec_task",
                table: "session_task_executions",
                column: "experiment_task_id");

            migrationBuilder.CreateIndex(
                name: "ux_task_exec_interface_order",
                table: "session_task_executions",
                columns: new[] { "session_interface_execution_id", "presentation_order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_task_exec_interface_task",
                table: "session_task_executions",
                columns: new[] { "session_interface_execution_id", "experiment_task_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sessions_access_link_started",
                table: "sessions",
                columns: new[] { "experiment_access_link_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_sessions_status",
                table: "sessions",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ux_sessions_participant",
                table: "sessions",
                column: "participant_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "session_task_executions");

            migrationBuilder.DropTable(
                name: "session_interface_executions");

            migrationBuilder.DropTable(
                name: "experiment_tasks");

            migrationBuilder.DropTable(
                name: "sessions");

            migrationBuilder.DropTable(
                name: "experiment_interfaces");

            migrationBuilder.DropTable(
                name: "experiment_access_links");

            migrationBuilder.DropTable(
                name: "participants");

            migrationBuilder.DropTable(
                name: "experiments");
        }
    }
}
