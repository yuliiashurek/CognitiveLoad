using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CognitiveLoad.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ParticipantCabinetAndParticipationPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AllowRepeatParticipation",
                table: "experiments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsPublic",
                table: "experiments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSelfEnrolled",
                table: "ExperimentAssignment",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "AccountId",
                table: "experiment_access_links",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                table: "AspNetUsers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_experiment_access_links_AccountId",
                table: "experiment_access_links",
                column: "AccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_experiment_access_links_AspNetUsers_AccountId",
                table: "experiment_access_links",
                column: "AccountId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_experiment_access_links_AspNetUsers_AccountId",
                table: "experiment_access_links");

            migrationBuilder.DropIndex(
                name: "IX_experiment_access_links_AccountId",
                table: "experiment_access_links");

            migrationBuilder.DropColumn(
                name: "AllowRepeatParticipation",
                table: "experiments");

            migrationBuilder.DropColumn(
                name: "IsPublic",
                table: "experiments");

            migrationBuilder.DropColumn(
                name: "IsSelfEnrolled",
                table: "ExperimentAssignment");

            migrationBuilder.DropColumn(
                name: "AccountId",
                table: "experiment_access_links");

            migrationBuilder.DropColumn(
                name: "IsDeleted",
                table: "AspNetUsers");
        }
    }
}
