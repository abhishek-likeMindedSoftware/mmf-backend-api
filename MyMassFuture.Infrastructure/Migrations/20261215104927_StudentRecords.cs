using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyMassFuture.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class StudentRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_StudentTasks_DocumentRequestId",
                table: "StudentTasks");

            migrationBuilder.DropIndex(
                name: "IX_StudentTasks_StudentId",
                table: "StudentTasks");

            migrationBuilder.AddColumn<string>(
                name: "RegionsCsv",
                table: "StudentPreferences",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_StudentTasks_DocumentRequestId",
                table: "StudentTasks",
                column: "DocumentRequestId",
                unique: true,
                filter: "([DocumentRequestId] IS NOT NULL AND [IsDeleted] = 0) AND [IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_StudentTasks_StudentId_TaskTemplateId",
                table: "StudentTasks",
                columns: new[] { "StudentId", "TaskTemplateId" },
                unique: true,
                filter: "([DocumentRequestId] IS NULL AND [IsDeleted] = 0) AND [IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_StudentTasks_DocumentRequestId",
                table: "StudentTasks");

            migrationBuilder.DropIndex(
                name: "IX_StudentTasks_StudentId_TaskTemplateId",
                table: "StudentTasks");

            migrationBuilder.DropColumn(
                name: "RegionsCsv",
                table: "StudentPreferences");

            migrationBuilder.CreateIndex(
                name: "IX_StudentTasks_DocumentRequestId",
                table: "StudentTasks",
                column: "DocumentRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentTasks_StudentId",
                table: "StudentTasks",
                column: "StudentId");
        }
    }
}
