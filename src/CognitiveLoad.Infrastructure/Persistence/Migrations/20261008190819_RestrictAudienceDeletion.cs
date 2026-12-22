using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
	/// <summary>
	/// Описує зміни структури бази даних.
	/// </summary>
	public partial class RestrictAudienceDeletion : Migration
	{

		#region Захищені методи

		/// <summary>
		/// Застосовує зміни структури бази даних.
		/// </summary>
		protected override void Up(MigrationBuilder migrationBuilder)
		{
			migrationBuilder.DropForeignKey(name: "FK_ExperimentAudiences_experiments_ExperimentId",
				table: "ExperimentAudiences");
			migrationBuilder.AddForeignKey(name: "FK_ExperimentAudiences_experiments_ExperimentId",
				table: "ExperimentAudiences", column: "ExperimentId", principalTable: "experiments",
				principalColumn: "id", onDelete: ReferentialAction.Restrict);
		}

		/// <summary>
		/// Скасовує зміни структури бази даних.
		/// </summary>
		protected override void Down(MigrationBuilder migrationBuilder)
		{
			migrationBuilder.DropForeignKey(name: "FK_ExperimentAudiences_experiments_ExperimentId",
				table: "ExperimentAudiences");
			migrationBuilder.AddForeignKey(name: "FK_ExperimentAudiences_experiments_ExperimentId",
				table: "ExperimentAudiences", column: "ExperimentId", principalTable: "experiments",
				principalColumn: "id", onDelete: ReferentialAction.Cascade);
		}

		#endregion
	}
}
