using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccountReferenceData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Activity",
                table: "ParticipantProfiles",
                type: "character varying(32)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.CreateTable(
                name: "ActivityArea",
                columns: table => new
                {
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ActivityArea", x => x.Code);
                });

            migrationBuilder.InsertData(
                table: "ActivityArea",
                columns: new[] { "Code", "Name" },
                values: new object[,]
                {
                    { "creative", "Творчі професії" },
                    { "education", "Освіта та наука" },
                    { "engineering", "Інженерія" },
                    { "finance", "Фінанси та економіка" },
                    { "health", "Медицина та охорона здоров’я" },
                    { "it", "Інформаційні технології" },
                    { "management", "Управління та адміністративна діяльність" },
                    { "other", "Інше" },
                    { "services", "Торгівля та послуги" },
                    { "student", "Студент/студентка" }
                });

            migrationBuilder.InsertData(
                table: "AspNetRoles",
                columns: new[] { "Id", "ConcurrencyStamp", "Name", "NormalizedName" },
                values: new object[,]
                {
                    { new Guid("bc471e4a-677d-432a-8a64-920dca025001"), "account-role-administrator-v1", "Administrator", "ADMINISTRATOR" },
                    { new Guid("bc471e4a-677d-432a-8a64-920dca025002"), "account-role-participant-v1", "Participant", "PARTICIPANT" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_ParticipantProfiles_Activity",
                table: "ParticipantProfiles",
                column: "Activity");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Invitation_Status",
                table: "Invitation",
                sql: "\"Status\" IN ('Pending','Accepted','Cancelled','Expired')");

            migrationBuilder.AddForeignKey(
                name: "FK_ParticipantProfiles_ActivityArea_Activity",
                table: "ParticipantProfiles",
                column: "Activity",
                principalTable: "ActivityArea",
                principalColumn: "Code",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ParticipantProfiles_ActivityArea_Activity",
                table: "ParticipantProfiles");

            migrationBuilder.DropTable(
                name: "ActivityArea");

            migrationBuilder.DropIndex(
                name: "IX_ParticipantProfiles_Activity",
                table: "ParticipantProfiles");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Invitation_Status",
                table: "Invitation");

            migrationBuilder.DeleteData(
                table: "AspNetRoles",
                keyColumn: "Id",
                keyValue: new Guid("bc471e4a-677d-432a-8a64-920dca025001"));

            migrationBuilder.DeleteData(
                table: "AspNetRoles",
                keyColumn: "Id",
                keyValue: new Guid("bc471e4a-677d-432a-8a64-920dca025002"));

            migrationBuilder.AlterColumn<string>(
                name: "Activity",
                table: "ParticipantProfiles",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)");
        }
    }
}
