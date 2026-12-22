using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
	/// <summary>
	/// Описує зміни структури бази даних.
	/// </summary>
	public partial class ExperimentAudienceFilters : Migration
	{

		#region Захищені методи

		/// <summary>
		/// Застосовує зміни структури бази даних.
		/// </summary>
		protected override void Up(MigrationBuilder migrationBuilder)
		{
			migrationBuilder.CreateTable(name: "ExperimentAudiences",
				columns: table => new { ExperimentId = table.Column<Guid>(type: "uuid",
				nullable: false), MinimumAge = table.Column<int>(type: "integer",
				nullable: true), MaximumAge = table.Column<int>(type: "integer",
				nullable: true), Gender = table.Column<string>(type: "text",
				nullable: true), Activity = table.Column<string>(type: "text",
				nullable: true), ComputerExperience = table.Column<string>(type: "text",
				nullable: true), WebFrequency = table.Column<string>(type: "text",
				nullable: true) }, constraints: table =>
			{
				table.PrimaryKey("PK_ExperimentAudiences", x => x.ExperimentId);
				table.CheckConstraint("CK_Audience_Ages",
					"(\"MinimumAge\" IS NULL OR \"MinimumAge\" BETWEEN 18 AND 120) AND (\"MaximumAge\" IS NULL OR \"MaximumAge\" BETWEEN 18 AND 120) AND (\"MinimumAge\" IS NULL OR \"MaximumAge\" IS NULL OR \"MinimumAge\" <= \"MaximumAge\")");
				table.ForeignKey(name: "FK_ExperimentAudiences_experiments_ExperimentId", column: x => x.ExperimentId,
					principalTable: "experiments", principalColumn: "id", onDelete: ReferentialAction.Cascade);
			});
		}

		/// <summary>
		/// Скасовує зміни структури бази даних.
		/// </summary>
		protected override void Down(MigrationBuilder migrationBuilder)
		{
			migrationBuilder.DropTable(name: "ExperimentAudiences");
		}

		#endregion
	}
}
