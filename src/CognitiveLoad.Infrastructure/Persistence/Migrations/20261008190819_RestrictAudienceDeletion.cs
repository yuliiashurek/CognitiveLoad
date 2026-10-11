using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RestrictAudienceDeletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ExperimentAudiences_experiments_ExperimentId",
                table: "ExperimentAudiences");

            migrationBuilder.AddForeignKey(
                name: "FK_ExperimentAudiences_experiments_ExperimentId",
                table: "ExperimentAudiences",
                column: "ExperimentId",
                principalTable: "experiments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ExperimentAudiences_experiments_ExperimentId",
                table: "ExperimentAudiences");

            migrationBuilder.AddForeignKey(
                name: "FK_ExperimentAudiences_experiments_ExperimentId",
                table: "ExperimentAudiences",
                column: "ExperimentId",
                principalTable: "experiments",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
