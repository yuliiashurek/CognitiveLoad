using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HostedInterfaceDelivery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_interfaces_url",
                table: "experiment_interfaces");

            migrationBuilder.AlterColumn<string>(
                name: "start_url",
                table: "experiment_interfaces",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(2048)",
                oldMaxLength: 2048);

            migrationBuilder.AddColumn<short>(
                name: "delivery_mode",
                table: "experiment_interfaces",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "hosted_template_key",
                table: "experiment_interfaces",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE experiment_interfaces SET delivery_mode = 1 WHERE delivery_mode IS NULL");

            migrationBuilder.AlterColumn<short>(
                name: "delivery_mode",
                table: "experiment_interfaces",
                type: "smallint",
                nullable: false,
                oldClrType: typeof(short),
                oldType: "smallint",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_interfaces_delivery",
                table: "experiment_interfaces",
                sql: "(delivery_mode = 1 AND start_url IS NOT NULL AND length(trim(start_url)) > 0 AND hosted_template_key IS NULL) OR (delivery_mode = 2 AND start_url IS NULL AND hosted_template_key IS NOT NULL AND hosted_template_key ~ '^[a-z0-9][a-z0-9-]*$')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_interfaces_delivery",
                table: "experiment_interfaces");

            migrationBuilder.DropColumn(
                name: "delivery_mode",
                table: "experiment_interfaces");

            migrationBuilder.DropColumn(
                name: "hosted_template_key",
                table: "experiment_interfaces");

            migrationBuilder.Sql(
                "UPDATE experiment_interfaces SET start_url = 'https://invalid.local/' WHERE start_url IS NULL");

            migrationBuilder.AlterColumn<string>(
                name: "start_url",
                table: "experiment_interfaces",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(2048)",
                oldMaxLength: 2048,
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_interfaces_url",
                table: "experiment_interfaces",
                sql: "length(trim(start_url)) > 0");
        }
    }
}
