using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
	/// <summary>
	/// Описує зміни структури бази даних.
	/// </summary>
	public partial class ParticipantPrivacyAndNames : Migration
	{

		#region Захищені методи

		/// <summary>
		/// Застосовує зміни структури бази даних.
		/// </summary>
		protected override void Up(MigrationBuilder migrationBuilder)
		{
			migrationBuilder.AddColumn<bool>(name: "AllowExperimentInvitations", table: "ParticipantProfiles",
				type: "boolean", nullable: false, defaultValue: false);
			migrationBuilder.AddColumn<bool>(name: "IsPublic", table: "ParticipantProfiles", type: "boolean",
				nullable: false, defaultValue: false);
			migrationBuilder.AddColumn<string>(name: "FirstName", table: "AspNetUsers", type: "character varying(60)",
				maxLength: 60, nullable: false, defaultValue: "");
			migrationBuilder.AddColumn<string>(name: "LastName", table: "AspNetUsers", type: "character varying(60)",
				maxLength: 60, nullable: false, defaultValue: "");
			// Зберігаємо поточне відображуване ім'я під час заповнення окремих полів імені.
			migrationBuilder.Sql("""
                UPDATE "AspNetUsers"
                SET "FirstName" = left(split_part(trim("DisplayName"), ' ', 1), 60),
                    "LastName" = left(trim(substr(trim("DisplayName"), length(split_part(trim("DisplayName"), ' ', 1)) + 1)), 60);
                """);
			migrationBuilder.CreateIndex(name: "IX_ParticipantProfiles_IsPublic", table: "ParticipantProfiles",
				column: "IsPublic");
			migrationBuilder.AddCheckConstraint(name: "CK_Profile_PublicInvitations", table: "ParticipantProfiles",
				sql: "NOT \"AllowExperimentInvitations\" OR \"IsPublic\"");
		}

		/// <summary>
		/// Скасовує зміни структури бази даних.
		/// </summary>
		protected override void Down(MigrationBuilder migrationBuilder)
		{
			migrationBuilder.DropIndex(name: "IX_ParticipantProfiles_IsPublic", table: "ParticipantProfiles");
			migrationBuilder.DropCheckConstraint(name: "CK_Profile_PublicInvitations", table: "ParticipantProfiles");
			migrationBuilder.DropColumn(name: "AllowExperimentInvitations", table: "ParticipantProfiles");
			migrationBuilder.DropColumn(name: "IsPublic", table: "ParticipantProfiles");
			migrationBuilder.DropColumn(name: "FirstName", table: "AspNetUsers");
			migrationBuilder.DropColumn(name: "LastName", table: "AspNetUsers");
		}

		#endregion
	}
}
