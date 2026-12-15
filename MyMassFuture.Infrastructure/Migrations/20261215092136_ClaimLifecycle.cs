using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyMassFuture.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ClaimLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence<int>(
                name: "ClaimNumbers");

            migrationBuilder.AddColumn<bool>(
                name: "AccommodationFlag",
                table: "Claims",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "ClaimFormTemplateId",
                table: "Claims",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ClaimFormVersion",
                table: "Claims",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContactEmail",
                table: "Claims",
                type: "nvarchar(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContactMobilePhone",
                table: "Claims",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ContactSmsOptIn",
                table: "Claims",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "LlcInterest",
                table: "Claims",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ProgramUndecided",
                table: "Claims",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "TypedName",
                table: "Claims",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Claims_ClaimFormTemplateId",
                table: "Claims",
                column: "ClaimFormTemplateId");

            migrationBuilder.AddForeignKey(
                name: "FK_Claims_ProfileTemplates_ClaimFormTemplateId",
                table: "Claims",
                column: "ClaimFormTemplateId",
                principalTable: "ProfileTemplates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Claims_ProfileTemplates_ClaimFormTemplateId",
                table: "Claims");

            migrationBuilder.DropIndex(
                name: "IX_Claims_ClaimFormTemplateId",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "AccommodationFlag",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "ClaimFormTemplateId",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "ClaimFormVersion",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "ContactEmail",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "ContactMobilePhone",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "ContactSmsOptIn",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "LlcInterest",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "ProgramUndecided",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "TypedName",
                table: "Claims");

            migrationBuilder.DropSequence(
                name: "ClaimNumbers");
        }
    }
}
