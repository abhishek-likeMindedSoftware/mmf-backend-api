using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyMassFuture.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddImpersonation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ImpersonatorUserId",
                table: "RefreshTokens",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ActorUserId",
                table: "AuthTokens",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ImpersonatedUserId",
                table: "AuditLogs",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_ImpersonatorUserId",
                table: "RefreshTokens",
                column: "ImpersonatorUserId",
                filter: "[ImpersonatorUserId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AuthTokens_ActorUserId",
                table: "AuthTokens",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_ImpersonatedUserId_OccurredAt",
                table: "AuditLogs",
                columns: new[] { "ImpersonatedUserId", "OccurredAt" },
                filter: "[ImpersonatedUserId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_AuthTokens_AppUsers_ActorUserId",
                table: "AuthTokens",
                column: "ActorUserId",
                principalTable: "AppUsers",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_RefreshTokens_AppUsers_ImpersonatorUserId",
                table: "RefreshTokens",
                column: "ImpersonatorUserId",
                principalTable: "AppUsers",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AuthTokens_AppUsers_ActorUserId",
                table: "AuthTokens");

            migrationBuilder.DropForeignKey(
                name: "FK_RefreshTokens_AppUsers_ImpersonatorUserId",
                table: "RefreshTokens");

            migrationBuilder.DropIndex(
                name: "IX_RefreshTokens_ImpersonatorUserId",
                table: "RefreshTokens");

            migrationBuilder.DropIndex(
                name: "IX_AuthTokens_ActorUserId",
                table: "AuthTokens");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_ImpersonatedUserId_OccurredAt",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "ImpersonatorUserId",
                table: "RefreshTokens");

            migrationBuilder.DropColumn(
                name: "ActorUserId",
                table: "AuthTokens");

            migrationBuilder.DropColumn(
                name: "ImpersonatedUserId",
                table: "AuditLogs");
        }
    }
}
