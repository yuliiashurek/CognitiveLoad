using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddExperimentGazeTrackingPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<short>(
                name: "gaze_tracking_policy",
                table: "experiments",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.AddCheckConstraint(
                name: "ck_experiments_gaze_policy",
                table: "experiments",
                sql: "gaze_tracking_policy IN (1, 2, 3)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_experiments_gaze_policy",
                table: "experiments");

            migrationBuilder.DropColumn(
                name: "gaze_tracking_policy",
                table: "experiments");
        }
    }
}
