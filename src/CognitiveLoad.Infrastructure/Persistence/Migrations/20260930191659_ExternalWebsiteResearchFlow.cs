using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExternalWebsiteResearchFlow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_interfaces_delivery",
                table: "experiment_interfaces");

            migrationBuilder.AddColumn<short>(
                name: "post_task_assessment_policy",
                table: "experiments",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.AddColumn<string>(
                name: "completion_rule_json",
                table: "experiment_tasks",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.AddColumn<short>(
                name: "completion_rule_type",
                table: "experiment_tasks",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.AddColumn<string>(
                name: "error_definitions_json",
                table: "experiment_tasks",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "significant_actions_json",
                table: "experiment_tasks",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "allowed_origin",
                table: "experiment_interfaces",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "tracking_enabled",
                table: "experiment_interfaces",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.Sql(
                "UPDATE experiments SET post_task_assessment_policy = 2 WHERE requires_post_task_assessment = TRUE;");
            migrationBuilder.Sql(
                "UPDATE experiment_interfaces SET allowed_origin = substring(start_url from '^(https?://[^/]+)') WHERE delivery_mode = 1;");

            migrationBuilder.AddCheckConstraint(
                name: "ck_experiments_assessment_policy",
                table: "experiments",
                sql: "post_task_assessment_policy IN (1, 2)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tasks_completion_rule",
                table: "experiment_tasks",
                sql: "completion_rule_type IN (1, 2, 3, 4) AND jsonb_typeof(completion_rule_json) = 'object'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tasks_semantic_rules",
                table: "experiment_tasks",
                sql: "jsonb_typeof(significant_actions_json) = 'array' AND jsonb_typeof(error_definitions_json) = 'array'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_interfaces_delivery",
                table: "experiment_interfaces",
                sql: "(delivery_mode = 1 AND start_url IS NOT NULL AND length(trim(start_url)) > 0 AND hosted_template_key IS NULL AND allowed_origin IS NOT NULL) OR (delivery_mode = 2 AND start_url IS NULL AND hosted_template_key IS NOT NULL AND allowed_origin IS NULL AND hosted_template_key ~ '^[a-z0-9][a-z0-9-]*$')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_experiments_assessment_policy",
                table: "experiments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tasks_completion_rule",
                table: "experiment_tasks");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tasks_semantic_rules",
                table: "experiment_tasks");

            migrationBuilder.DropCheckConstraint(
                name: "ck_interfaces_delivery",
                table: "experiment_interfaces");

            migrationBuilder.DropColumn(
                name: "post_task_assessment_policy",
                table: "experiments");

            migrationBuilder.DropColumn(
                name: "completion_rule_json",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "completion_rule_type",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "error_definitions_json",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "significant_actions_json",
                table: "experiment_tasks");

            migrationBuilder.DropColumn(
                name: "allowed_origin",
                table: "experiment_interfaces");

            migrationBuilder.DropColumn(
                name: "tracking_enabled",
                table: "experiment_interfaces");

            migrationBuilder.AddCheckConstraint(
                name: "ck_interfaces_delivery",
                table: "experiment_interfaces",
                sql: "(delivery_mode = 1 AND start_url IS NOT NULL AND length(trim(start_url)) > 0 AND hosted_template_key IS NULL) OR (delivery_mode = 2 AND start_url IS NULL AND hosted_template_key IS NOT NULL AND hosted_template_key ~ '^[a-z0-9][a-z0-9-]*$')");
        }
    }
}
