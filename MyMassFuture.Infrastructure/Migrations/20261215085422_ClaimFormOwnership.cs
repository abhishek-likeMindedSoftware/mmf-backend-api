using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyMassFuture.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ClaimFormOwnership : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OwnerInstitutionId",
                table: "ProfileSections",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OwnerInstitutionId",
                table: "ProfileQuestions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProfileSections_OwnerInstitutionId",
                table: "ProfileSections",
                column: "OwnerInstitutionId");

            migrationBuilder.CreateIndex(
                name: "IX_ProfileQuestions_OwnerInstitutionId",
                table: "ProfileQuestions",
                column: "OwnerInstitutionId");

            migrationBuilder.AddForeignKey(
                name: "FK_ProfileQuestions_Institutions_OwnerInstitutionId",
                table: "ProfileQuestions",
                column: "OwnerInstitutionId",
                principalTable: "Institutions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ProfileSections_Institutions_OwnerInstitutionId",
                table: "ProfileSections",
                column: "OwnerInstitutionId",
                principalTable: "Institutions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ProfileQuestions_Institutions_OwnerInstitutionId",
                table: "ProfileQuestions");

            migrationBuilder.DropForeignKey(
                name: "FK_ProfileSections_Institutions_OwnerInstitutionId",
                table: "ProfileSections");

            migrationBuilder.DropIndex(
                name: "IX_ProfileSections_OwnerInstitutionId",
                table: "ProfileSections");

            migrationBuilder.DropIndex(
                name: "IX_ProfileQuestions_OwnerInstitutionId",
                table: "ProfileQuestions");

            migrationBuilder.DropColumn(
                name: "OwnerInstitutionId",
                table: "ProfileSections");

            migrationBuilder.DropColumn(
                name: "OwnerInstitutionId",
                table: "ProfileQuestions");
        }
    }
}
