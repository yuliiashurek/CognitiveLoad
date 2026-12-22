using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
	/// <summary>
	/// Описує зміни структури бази даних.
	/// </summary>
	public partial class AddExperimentGazeTrackingPolicy : Migration
	{

		#region Захищені методи

		/// <summary>
		/// Застосовує зміни структури бази даних.
		/// </summary>
		protected override void Up(MigrationBuilder migrationBuilder)
		{
			migrationBuilder.AddColumn<short>(name: "gaze_tracking_policy", table: "experiments", type: "smallint",
				nullable: false, defaultValue: (short)1);
			migrationBuilder.AddCheckConstraint(name: "ck_experiments_gaze_policy", table: "experiments",
				sql: "gaze_tracking_policy IN (1, 2, 3)");
		}

		/// <summary>
		/// Скасовує зміни структури бази даних.
		/// </summary>
		protected override void Down(MigrationBuilder migrationBuilder)
		{
			migrationBuilder.DropCheckConstraint(name: "ck_experiments_gaze_policy", table: "experiments");
			migrationBuilder.DropColumn(name: "gaze_tracking_policy", table: "experiments");
		}

		#endregion
	}
}
